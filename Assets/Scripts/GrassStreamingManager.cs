using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

/// <summary>
/// Quebra detalhada do tempo total gasto em um frame de streaming (ms).
/// </summary>
public struct GrassStreamingTimingStats
{
    public float TotalMs;
    public float EvictionMs;
    public float SpatialQueryMs;
    public float SamplingMs;
    public float PackingMs;
    public float GpuUploadMs;
    public float OverBudgetMs;
}

/// <summary>
/// Gerenciador de streaming por proximidade para o caminho indireto (Etapa 5 + Campo Exuberante).
/// Suporta:
/// - Amostragem progressiva direta V2 (sem sobre-amostragem nem segundo corte de densidade)
/// - Chunks base estáveis de 32 m (armazenam até 100% uma única vez; pré-carga na faixa mais leve)
/// - Subcélulas esparsas próximas de 8 m (até ~40 m) e 4 m (até ~15 m) sem criar grade completa para o terreno inteiro
/// - Camadas incrementais sem sobreposição via limites semiabertos [minMult, maxMult)
/// - Priorização por frustum + antecipação por velocidade + cobertura traseira para giros de 180°
/// - Recuperação rápida pós-teleporte/saturação (base leve -> densidade próxima -> pré-carga)
/// - Telemetria completa de candidatos, subcélulas, tempos de cobertura e excedentes por lote.
/// </summary>
public class GrassStreamingManager
{
    public const int NearSubcellSize4m = 4;
    public const int NearSubcellSize8m = 8;

    public enum ChunkResidencyState : byte
    {
        Unloaded = 0,
        Resident = 1,
        ConfirmedEmpty = 2
    }

    private enum IncrementalBuildPhase : byte
    {
        Idle = 0,
        Sampling = 1,
        Uploading = 2
    }

    private enum RequestKind : byte
    {
        BaseChunk = 0,
        NearSubcell8m = 1,
        NearSubcell4m = 2
    }

    private struct NearSubcellKey : IEquatable<NearSubcellKey>
    {
        public byte Tier; // 1 = 8m, 2 = 4m
        public int SubX;
        public int SubZ;

        public bool Equals(NearSubcellKey other) => Tier == other.Tier && SubX == other.SubX && SubZ == other.SubZ;
        public override bool Equals(object obj) => obj is NearSubcellKey other && Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                int h = Tier;
                h = (h * 397) ^ SubX;
                h = (h * 397) ^ SubZ;
                return h;
            }
        }
    }

    private struct NearSubcellSlot
    {
        public NearSubcellKey Key;
        public int CellXStart;
        public int CellXEnd;
        public int CellZStart;
        public int CellZEnd;
        public Bounds PermanentBounds;
        public Bounds RenderBounds;
        public ChunkResidencyState State;
        public GrassIndirectRenderer.ChunkAllocationHandle Handle;
        public int ResidentLodBand;
        public float ResidentMinMultiplier;
        public float ResidentMaxMultiplier;
        public float LastSqrDistance;
        public bool NeedsRefresh;
        public long FirstDiscoveredTimestamp;
    }

    private struct StreamChunkSlot
    {
        public int ChunkX;
        public int ChunkZ;
        /// <summary>Área permanente da célula na grade (nunca encolhida por amostras parciais).</summary>
        public Bounds PermanentCellBounds;
        /// <summary>Limites da vegetação realmente renderizada (incluindo altura e deformação).</summary>
        public Bounds RenderBounds;
        public ChunkResidencyState State;
        public GrassIndirectRenderer.ChunkAllocationHandle Handle;
        public int ResidentLodBand;
        public float ResidentMaxMultiplier;
        public int GenerationToken;
        public float LastSqrDistance;
        public bool NeedsRefresh;
        public long FirstDiscoveredTimestamp;
    }

    private struct PendingRequest
    {
        public RequestKind Kind;
        public int SlotIndex;
        public NearSubcellKey SubcellKey;
        public int PriorityTier; // 0=base visível, 1=8m visível, 2=4m visível, 3=base atrás/pré-carga
        public float PrioritySqrDistance;
        public float RealSqrDistance;
        public int TargetLodBand;
        public float MinMultiplier;
        public float MaxMultiplier;
        public int GenerationToken;
    }

    private struct IncrementalChunkBuildState
    {
        public IncrementalBuildPhase Phase;
        public RequestKind Kind;
        public int SlotIndex;
        public NearSubcellKey SubcellKey;
        public int TargetLodBand;
        public float MinMultiplier;
        public float MaxMultiplier;
        public int GenerationToken;
        public float SqrDistanceAtStart;
        public int CurrentX;
        public int EndX;
        public int StartZ;
        public int EndZ;
        public bool HasAnySample;
        public Vector3 MinPos;
        public Vector3 MaxPos;
        public GrassIndirectRenderer.ChunkAllocationHandle ReservedHandle;
        public Bounds FinalizedBounds;
        public int TargetUploadCount;
        public int UploadedCount;
        public bool IsProgressiveDirect;
        public bool AlreadySortedBySpeciesAndLod;
        public long FirstDiscoveredTimestamp;
        public long AdoptedTimestamp;

        public bool IsActive => Phase != IncrementalBuildPhase.Idle;
    }

    private struct AsyncInFlightJob
    {
        public PendingRequest Request;
        public GrassAsyncSampleRequest JobHandle;
        public int AgeFrames;
        public long EstimatedTempBytes;
        public long FirstDiscoveredTimestamp;
        public long ScheduledTimestamp;
        public bool IsProgressiveDirect;
    }

    private static readonly Comparison<PendingRequest> _priorityComparison = CompareRequests;

    private static int CompareRequests(PendingRequest a, PendingRequest b)
    {
        int tierCmp = a.PriorityTier.CompareTo(b.PriorityTier);
        if (tierCmp != 0) return tierCmp;
        return a.PrioritySqrDistance.CompareTo(b.PrioritySqrDistance);
    }

    private GrassDistributionSampler _sampler;
    private GrassIndirectRenderer _renderer;

    private StreamChunkSlot[] _gridSlots;
    private int _gridCountX;
    private int _gridCountZ;
    private int _chunkSize;
    private float _chunkWorldSizeX;
    private float _chunkWorldSizeZ;
    private float _cellWorldSizeX;
    private float _cellWorldSizeZ;
    private Vector3 _terrainWorldOrigin;
    private float _maxBladeHeight;
    private float _deformationMargin;
    private int _generationToken;
    private bool _isInitialized;

    // Lista compacta contendo apenas slots base Resident ou ConfirmedEmpty (evita varrer a grade inteira)
    private readonly List<int> _activeSlotIndices = new List<int>(256);

    // Armazenamento esparso das subcélulas próximas de 4 m e 8 m (nunca aloca grade para o terreno inteiro)
    private readonly Dictionary<NearSubcellKey, NearSubcellSlot> _nearSubcells = new Dictionary<NearSubcellKey, NearSubcellSlot>(128);
    private readonly List<NearSubcellKey> _activeSubcellKeys = new List<NearSubcellKey>(128);

    private readonly List<PendingRequest> _pendingRequests = new List<PendingRequest>(256);
    private readonly List<GrassBladeSample> _reusableSampleBatch = new List<GrassBladeSample>(4096);
    private readonly Stopwatch _frameBudgetTimer = new Stopwatch();
    private readonly Stopwatch _recoveryTimer = new Stopwatch();
    private IncrementalChunkBuildState _inProgressBuild;

    // Pipeline assíncrono Jobs + Burst com buffers persistentes reutilizáveis (Sprint 10.1)
    private TerrainNativeSnapshot _nativeSnapshot;
    private GrassParallelSampler _parallelSampler;
    private bool _useAsyncBurst;
    private int _maxConcurrentAsyncJobs = 4;
    private long _maxTempNativeBudgetBytes = 8L * 1024L * 1024L;
    private readonly List<AsyncInFlightJob> _asyncJobs = new List<AsyncInFlightJob>(8);
    private const int LatencyRingCapacity = 4096;
    private readonly float[] _queueLatencyRing = new float[LatencyRingCapacity];
    private readonly float[] _samplingLatencyRing = new float[LatencyRingCapacity];
    private readonly float[] _uploadLatencyRing = new float[LatencyRingCapacity];
    private readonly float[] _endToEndLatencyRing = new float[LatencyRingCapacity];
    private int _queueLatencyCount;
    private int _queueLatencyWriteIdx;
    private int _samplingLatencyCount;
    private int _samplingLatencyWriteIdx;
    private int _uploadLatencyCount;
    private int _uploadLatencyWriteIdx;
    private int _endToEndLatencyCount;
    private int _endToEndLatencyWriteIdx;
    private long _currentTempNativeBytes;

    private Vector3 _lastCameraPosition;
    private bool _hasLastCameraPosition;
    private bool _isRecoveringFastCoverage;
    private bool _firstCoverageRecorded;
    private int _remainingPendingRequests;

    public bool IsInitialized => _isInitialized;
    public int TotalGridChunks => _gridSlots != null ? _gridSlots.Length : 0;
    public int ResidentChunkCount { get; private set; }
    public int ActiveNearSubcell4mCount { get; private set; }
    public int ActiveNearSubcell8mCount { get; private set; }
    public int ActiveNearSubcellCount => ActiveNearSubcell4mCount + ActiveNearSubcell8mCount;
    public int PendingRequestCount => _remainingPendingRequests + _asyncJobs.Count + (_inProgressBuild.IsActive ? 1 : 0);
    public bool HasInProgressUpload => _inProgressBuild.Phase == IncrementalBuildPhase.Uploading;
    public bool IsAsyncBurstEnabled => _useAsyncBurst && _parallelSampler != null && _nativeSnapshot != null && _nativeSnapshot.IsCreated;
    public int InFlightAsyncJobCount => _asyncJobs.Count;
    public int AsyncJobsScheduledTotal { get; private set; }
    public int AsyncJobsCompletedTotal { get; private set; }
    public int DiscardedStaleJobCount { get; private set; }
    public long PeakTempNativeBytes { get; private set; }
    public int PooledNativeBufferCount => _parallelSampler != null ? _parallelSampler.PooledNativeBufferCount : 0;
    public long PooledNativeCapacityBytes => _parallelSampler != null ? _parallelSampler.PooledNativeCapacityBytes : 0L;
    public long ActiveNativeCapacityBytes => _parallelSampler != null ? _parallelSampler.ActiveNativeCapacityBytes : 0L;
    public long PeakTotalNativeBytes => _parallelSampler != null ? _parallelSampler.PeakTotalNativeBytes : 0L;
    public int GenerationToken => _generationToken;
    public uint CurrentSnapshotVersion => _nativeSnapshot != null ? _nativeSnapshot.DataVersion : 0u;
    public uint CurrentHeightmapVersion => _nativeSnapshot != null ? _nativeSnapshot.HeightVersion : 0u;
    public int LastInvalidatedKeptVisibleCount { get; private set; }
    public int EndToEndLatencySampleCount => _endToEndLatencyCount;
    public int LatencyRingBufferCapacity => LatencyRingCapacity;

    public void ResetEndToEndLatencyStats()
    {
        _queueLatencyCount = 0; _queueLatencyWriteIdx = 0;
        _samplingLatencyCount = 0; _samplingLatencyWriteIdx = 0;
        _uploadLatencyCount = 0; _uploadLatencyWriteIdx = 0;
        _endToEndLatencyCount = 0; _endToEndLatencyWriteIdx = 0;
    }

    private static void PushRingSample(float[] ring, ref int writeIdx, ref int count, float valueMs)
    {
        ring[writeIdx] = Mathf.Max(0f, valueMs);
        writeIdx = (writeIdx + 1) % LatencyRingCapacity;
        if (count < LatencyRingCapacity) count++;
    }

    private static void ComputeRingPercentiles(float[] ring, int count, out float p50Ms, out float p95Ms)
    {
        if (count <= 0) { p50Ms = 0f; p95Ms = 0f; return; }
        float[] copy = new float[count];
        Array.Copy(ring, 0, copy, 0, count);
        Array.Sort(copy);
        p50Ms = copy[Mathf.Clamp((int)Math.Ceiling(0.50 * count) - 1, 0, count - 1)];
        p95Ms = copy[Mathf.Clamp((int)Math.Ceiling(0.95 * count) - 1, 0, count - 1)];
    }

    public void GetEndToEndLatencyPercentiles(out float p50Ms, out float p95Ms) =>
        ComputeRingPercentiles(_endToEndLatencyRing, _endToEndLatencyCount, out p50Ms, out p95Ms);

    public void GetDetailedLatencyPercentiles(
        out float queueP50, out float queueP95,
        out float samplingP50, out float samplingP95,
        out float uploadP50, out float uploadP95,
        out float visibilityP50, out float visibilityP95)
    {
        ComputeRingPercentiles(_queueLatencyRing, _queueLatencyCount, out queueP50, out queueP95);
        ComputeRingPercentiles(_samplingLatencyRing, _samplingLatencyCount, out samplingP50, out samplingP95);
        ComputeRingPercentiles(_uploadLatencyRing, _uploadLatencyCount, out uploadP50, out uploadP95);
        ComputeRingPercentiles(_endToEndLatencyRing, _endToEndLatencyCount, out visibilityP50, out visibilityP95);
    }

    /// <summary>
    /// Ativa a integração assíncrona com TerrainNativeSnapshot + GrassParallelSampler (Jobs + Burst).
    /// Se desabilitado ou indisponível, preserva integralmente o caminho incremental síncrono.
    /// </summary>
    public void ConfigureAsyncBurst(
        List<BladeType> bladeTypes,
        bool enableAsyncBurst = true,
        int maxConcurrentJobs = 4,
        long maxTempNativeBudgetBytes = 8L * 1024L * 1024L)
    {
        DisposeAsyncBurstResources();
        _useAsyncBurst = enableAsyncBurst;
        _maxConcurrentAsyncJobs = Mathf.Clamp(maxConcurrentJobs, 1, 16);
        _maxTempNativeBudgetBytes = Math.Max(512L * 1024L, maxTempNativeBudgetBytes);

        if (!_useAsyncBurst || !_isInitialized || _sampler == null || _sampler.TerrainProcessor == null || bladeTypes == null || bladeTypes.Count == 0)
            return;

        TerrainDataProcessor proc = _sampler.TerrainProcessor;
        _nativeSnapshot = proc.BuildOrUpdateNativeSnapshot(
            null,
            _sampler.DensityMapR,
            _sampler.DensityMapWidth,
            _sampler.DensityMapHeight,
            _sampler.Settings);
        _parallelSampler = new GrassParallelSampler(_sampler, bladeTypes, proc.AlphamapLayers);
        _parallelSampler.UseBurstParallel = true;
    }

    private void DisposeAsyncBurstResources()
    {
        CancelAllAsyncJobs(countAsStale: false);
        _parallelSampler?.Dispose();
        _parallelSampler = null;
        _nativeSnapshot?.Dispose();
        _nativeSnapshot = null;
        _currentTempNativeBytes = 0L;
    }

    private void CancelAllAsyncJobs(bool countAsStale)
    {
        if (_asyncJobs.Count == 0) return;
        for (int i = _asyncJobs.Count - 1; i >= 0; i--)
        {
            AsyncInFlightJob job = _asyncJobs[i];
            if (_parallelSampler != null)
                _parallelSampler.CancelRequestSafely(job.JobHandle);
            else
                job.JobHandle.CompleteAndDispose();

            if (job.Request.Kind == RequestKind.BaseChunk)
            {
                if (_gridSlots != null && job.Request.SlotIndex >= 0 && job.Request.SlotIndex < _gridSlots.Length)
                    _gridSlots[job.Request.SlotIndex].FirstDiscoveredTimestamp = 0L;
            }
            else if (_nearSubcells.TryGetValue(job.Request.SubcellKey, out NearSubcellSlot sub))
            {
                sub.FirstDiscoveredTimestamp = 0L;
                _nearSubcells[job.Request.SubcellKey] = sub;
            }

            if (countAsStale) DiscardedStaleJobCount++;
        }
        _asyncJobs.Clear();
        _currentTempNativeBytes = 0L;
    }

    private bool HasInFlightAsyncJobFor(RequestKind kind, int slotIndex, NearSubcellKey subcellKey)
    {
        for (int i = 0; i < _asyncJobs.Count; i++)
        {
            PendingRequest r = _asyncJobs[i].Request;
            if (r.Kind != kind) continue;
            if (kind == RequestKind.BaseChunk)
            {
                if (r.SlotIndex == slotIndex) return true;
            }
            else if (r.SubcellKey.Equals(subcellKey))
            {
                return true;
            }
        }
        return false;
    }
    public float EffectivePreloadRadius { get; private set; }
    public bool VisibleAreaExceedsBudget { get; private set; }
    public bool DensityReducedByBudget { get; private set; }
    public int LastFrameLoadedChunks { get; private set; }
    public int LastFrameUnloadedChunks { get; private set; }
    public long LastFrameUploadedBytes { get; private set; }
    public long LastFrameCandidatesEvaluated { get; private set; }
    public int DeferredLodUpgrades { get; private set; }
    public int BatchOverrunCount { get; private set; }
    public float TimeToFirstCoverageMs { get; private set; }
    public float TimeToFullQualityMs { get; private set; }
    public float LastFrameBuildMs => _lastFrameTimings.TotalMs;
    public GrassStreamingTimingStats LastFrameTimings => _lastFrameTimings;

    private GrassStreamingTimingStats _lastFrameTimings;
    private double _accumPackingMs;
    private double _accumGpuUploadMs;
    private readonly Action<double, double> _timingCallback;

    public GrassStreamingManager()
    {
        _timingCallback = OnUploadTimingAccumulated;
    }

    private void OnUploadTimingAccumulated(double packMs, double uploadMs)
    {
        _accumPackingMs += packMs;
        _accumGpuUploadMs += uploadMs;
    }

    /// <summary>
    /// Memória estimada das estruturas auxiliares de streaming na CPU (incluída no orçamento global).
    /// Subcélulas próximas crescem apenas com a área ativa ao redor da câmera (armazenamento esparso).
    /// </summary>
    public long EstimatedStreamingOverheadBytes =>
        (_gridSlots != null ? (long)_gridSlots.Length * 104L : 0L) +
        (long)_activeSlotIndices.Capacity * 4L +
        (long)_activeSubcellKeys.Capacity * 12L +
        (long)_nearSubcells.Count * 160L +
        (long)_pendingRequests.Capacity * 48L +
        (long)_reusableSampleBatch.Capacity * 64L;

    /// <summary>
    /// Inicializa a grade espacial de streaming usando o amostrador determinístico e o renderizador indireto.
    /// </summary>
    public void Initialize(
        GrassDistributionSampler sampler,
        GrassIndirectRenderer renderer,
        int chunkSize,
        float maxBladeHeight,
        float deformationMargin)
    {
        Reset();

        if (sampler == null || renderer == null)
            return;

        _sampler = sampler;
        _renderer = renderer;
        _chunkSize = Mathf.Max(1, chunkSize);
        _maxBladeHeight = Mathf.Max(0.5f, maxBladeHeight);
        _deformationMargin = Mathf.Max(0.25f, deformationMargin);
        _generationToken++;

        TerrainDataProcessor proc = _sampler.TerrainProcessor;
        _terrainWorldOrigin = proc.TerrainPosition;
        _cellWorldSizeX = proc.TerrainWidth > 0 ? (proc.TerrainSize.x / proc.TerrainWidth) : 1f;
        _cellWorldSizeZ = proc.TerrainHeight > 0 ? (proc.TerrainSize.z / proc.TerrainHeight) : 1f;
        _chunkWorldSizeX = _chunkSize * _cellWorldSizeX;
        _chunkWorldSizeZ = _chunkSize * _cellWorldSizeZ;

        _sampler.GetChunkGridDimensions(_chunkSize, out _gridCountX, out _gridCountZ);
        int totalSlots = _gridCountX * _gridCountZ;
        _gridSlots = new StreamChunkSlot[totalSlots];

        Vector3 terrainSize = proc.TerrainSize;
        int idx = 0;
        for (int cx = 0; cx < _gridCountX; cx++)
        {
            float cellMinX = _terrainWorldOrigin.x + cx * _chunkWorldSizeX;
            float cellMaxX = Mathf.Min(_terrainWorldOrigin.x + terrainSize.x, cellMinX + _chunkWorldSizeX);

            for (int cz = 0; cz < _gridCountZ; cz++)
            {
                float cellMinZ = _terrainWorldOrigin.z + cz * _chunkWorldSizeZ;
                float cellMaxZ = Mathf.Min(_terrainWorldOrigin.z + terrainSize.z, cellMinZ + _chunkWorldSizeZ);

                Bounds paddedRenderBounds = _sampler.EstimateChunkWorldBounds(cx, cz, _chunkSize, _maxBladeHeight, _deformationMargin);

                Bounds permanentBounds = new Bounds();
                permanentBounds.SetMinMax(
                    new Vector3(cellMinX, paddedRenderBounds.min.y, cellMinZ),
                    new Vector3(cellMaxX, paddedRenderBounds.max.y, cellMaxZ)
                );

                _gridSlots[idx++] = new StreamChunkSlot
                {
                    ChunkX = cx,
                    ChunkZ = cz,
                    PermanentCellBounds = permanentBounds,
                    RenderBounds = paddedRenderBounds,
                    State = ChunkResidencyState.Unloaded,
                    Handle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 },
                    GenerationToken = _generationToken
                };
            }
        }

        _renderer.ExternalOverheadBytes = EstimatedStreamingOverheadBytes;
        _hasLastCameraPosition = false;
        _isRecoveringFastCoverage = false;
        _firstCoverageRecorded = false;
        _remainingPendingRequests = 0;
        _recoveryTimer.Reset();
        _isInitialized = true;
    }

    /// <summary>
    /// Atualiza residência em O(chunks ativos + janela local + subcélulas próximas esparsas),
    /// com amostragem direta V2, camadas sem sobreposição e respeito estrito ao orçamento de CPU e upload.
    /// </summary>
    public void UpdateStreaming(
        Vector3 cameraPosition,
        float drawDistance,
        float preloadRadius,
        float unloadRadius,
        float maxBuildMsPerFrame,
        long maxUploadBytesPerFrame,
        float terrainNormalBlend,
        bool hasBakedTerrainColor,
        GrassLodSettings lodSettings = null,
        GrassDistanceMetric distanceMetric = GrassDistanceMetric.Distance3D,
        bool enableNearSubcells = true,
        float nearSubcell4mRadius = 15f,
        float nearSubcell8mRadius = 40f,
        Vector3 cameraForward = default,
        Vector3 cameraVelocity = default,
        float lookAheadSeconds = 0.6f,
        float rearCoverageRadius = 16f,
        Plane[] frustumPlanes = null)
    {
        LastFrameLoadedChunks = 0;
        LastFrameUnloadedChunks = 0;
        LastFrameUploadedBytes = 0L;
        LastFrameCandidatesEvaluated = 0L;
        DeferredLodUpgrades = 0;
        _lastFrameTimings = default;
        _accumPackingMs = 0d;
        _accumGpuUploadMs = 0d;

        if (!_isInitialized || _gridSlots == null || _renderer == null || _sampler == null)
            return;

        int activeStride = Mathf.Max(16, _renderer.ActiveLayout.StrideBytes);
        bool useResidentLod = lodSettings != null && lodSettings.Enabled;
        bool isProgressiveV2 = _sampler.Settings.DistributionVersion == GrassDistributionVersion.ProgressiveV2;
        bool useSparseNearSubcells = enableNearSubcells && isProgressiveV2 && useResidentLod && lodSettings.GetMaxResidentMultiplier() > 1.001f;
        int lightestBandIdx = useResidentLod ? Mathf.Max(0, lodSettings.ActiveBandCount - 1) : 0;

        _frameBudgetTimer.Restart();

        float safeDraw = Mathf.Max(1f, drawDistance);
        float safePreload = Mathf.Max(safeDraw, preloadRadius);
        float safeUnload = Mathf.Max(safePreload + 4f, unloadRadius);

        // Teleporte (> min(preloadRadius, 75% do alcance)): cancela fila/upload pendente e ativa recuperação rápida (base leve -> detalhe próximo -> pré-carga)
        float teleportThreshold = Mathf.Min(safePreload, safeDraw * 0.75f);
        bool teleportedThisFrame = false;
        if (_hasLastCameraPosition && (cameraPosition - _lastCameraPosition).sqrMagnitude > teleportThreshold * teleportThreshold)
        {
            _pendingRequests.Clear();
            CancelInProgressBuild();
            CancelAllAsyncJobs(countAsStale: true);
            _generationToken++;
            _isRecoveringFastCoverage = isProgressiveV2 && useResidentLod;
            _firstCoverageRecorded = false;
            TimeToFirstCoverageMs = 0f;
            TimeToFullQualityMs = 0f;
            _recoveryTimer.Restart();
            teleportedThisFrame = true;
        }
        _lastCameraPosition = cameraPosition;
        _hasLastCameraPosition = true;

        Vector3 predictedCamPos = cameraPosition + cameraVelocity * Mathf.Clamp(lookAheadSeconds, 0f, 2f);
        float rearCovSqr = Mathf.Max(0f, rearCoverageRadius) * Mathf.Max(0f, rearCoverageRadius);
        bool hasFrustum = frustumPlanes != null && frustumPlanes.Length >= 6;
        bool hasForward = cameraForward.sqrMagnitude > 0.001f;
        Vector3 normForward = hasForward ? cameraForward.normalized : Vector3.forward;

        float drawSqr = safeDraw * safeDraw;
        float unloadSqr = safeUnload * safeUnload;
        float safe4mRadius = Mathf.Clamp(nearSubcell4mRadius, 4f, Mathf.Min(60f, safeDraw));
        float safe8mRadius = Mathf.Clamp(Mathf.Max(nearSubcell8mRadius, safe4mRadius), safe4mRadius, Mathf.Min(120f, safeDraw));
        float unload4mSqr = (safe4mRadius + 4f) * (safe4mRadius + 4f);
        float unload8mSqr = (safe8mRadius + 6f) * (safe8mRadius + 6f);

        // Calcula o teto de multiplicador da camada 8 m (faixa na fronteira dos 15 m), garantindo 0 sobreposição com 4 m
        float tier8Cap = 1.0f;
        if (useSparseNearSubcells)
        {
            int bandAt4mEdge = lodSettings.EvaluateBandIndex(safe4mRadius);
            tier8Cap = Mathf.Max(1.0f, lodSettings.GetBand(bandAt4mEdge).ResidentDensityMultiplier);
        }

        double tEvictStart = _frameBudgetTimer.Elapsed.TotalMilliseconds;

        // 1a. Descarrega subcélulas esparsas próximas fora do raio (ou se recurso foi desativado)
        for (int i = _activeSubcellKeys.Count - 1; i >= 0; i--)
        {
            NearSubcellKey key = _activeSubcellKeys[i];
            if (!_nearSubcells.TryGetValue(key, out NearSubcellSlot sub))
            {
                RemoveActiveSubcellKeyAt(i);
                continue;
            }

            float sqrDist = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in sub.PermanentBounds, cameraPosition, distanceMetric);
            sub.LastSqrDistance = sqrDist;
            float limitSqr = key.Tier == 2 ? unload4mSqr : unload8mSqr;

            bool shouldUnload = !useSparseNearSubcells || sqrDist > limitSqr;
            if (!shouldUnload && useSparseNearSubcells)
            {
                // Se o multiplicador da faixa nesta distância já não exige esta camada de enriquecimento, devolve apenas a reserva dela
                int bandIdx = lodSettings.EvaluateBandIndex(Mathf.Sqrt(sqrDist), sub.State == ChunkResidencyState.Resident ? sub.ResidentLodBand : -1);
                float bandMult = lodSettings.GetBand(bandIdx).ResidentDensityMultiplier;
                float minM = key.Tier == 2 ? tier8Cap : 1.0f;
                float maxM = key.Tier == 2 ? bandMult : Mathf.Min(tier8Cap, bandMult);
                if (maxM <= minM + 0.001f)
                    shouldUnload = true;
            }

            if (shouldUnload)
            {
                if (sub.State == ChunkResidencyState.Resident)
                {
                    GrassIndirectRenderer.ChunkAllocationHandle h = sub.Handle;
                    _renderer.ReleaseChunk(ref h);
                    DecrementSubcellCounter(key.Tier);
                    LastFrameUnloadedChunks++;
                }
                _nearSubcells.Remove(key);
                RemoveActiveSubcellKeyAt(i);
            }
            else
            {
                _nearSubcells[key] = sub;
            }
        }

        // 1b. Descarrega SOMENTE slots base ativos além do raio de unload (O(ativos))
        for (int i = _activeSlotIndices.Count - 1; i >= 0; i--)
        {
            int slotIdx = _activeSlotIndices[i];
            float sqrDist = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in _gridSlots[slotIdx].PermanentCellBounds, cameraPosition, distanceMetric);
            _gridSlots[slotIdx].LastSqrDistance = sqrDist;

            if (sqrDist > unloadSqr)
            {
                if (_gridSlots[slotIdx].State == ChunkResidencyState.Resident)
                {
                    UnloadSlot(slotIdx);
                    LastFrameUnloadedChunks++;
                }
                else
                {
                    _gridSlots[slotIdx].State = ChunkResidencyState.Unloaded;
                    _gridSlots[slotIdx].NeedsRefresh = false;
                    _gridSlots[slotIdx].FirstDiscoveredTimestamp = 0L;
                }

                int last = _activeSlotIndices.Count - 1;
                _activeSlotIndices[i] = _activeSlotIndices[last];
                _activeSlotIndices.RemoveAt(last);
            }
        }

        // 2. Cancela build/upload em curso se saiu da área válida ou perdeu o token
        if (_inProgressBuild.IsActive)
        {
            bool cancel = _inProgressBuild.GenerationToken != _generationToken;
            if (!cancel)
            {
                if (_inProgressBuild.Kind == RequestKind.BaseChunk)
                {
                    float dSqr = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in _gridSlots[_inProgressBuild.SlotIndex].PermanentCellBounds, cameraPosition, distanceMetric);
                    if (dSqr > unloadSqr) cancel = true;
                }
                else
                {
                    if (!useSparseNearSubcells || !_nearSubcells.TryGetValue(_inProgressBuild.SubcellKey, out NearSubcellSlot sub))
                    {
                        cancel = true;
                    }
                    else
                    {
                        float dSqr = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in sub.PermanentBounds, cameraPosition, distanceMetric);
                        float lim = _inProgressBuild.SubcellKey.Tier == 2 ? unload4mSqr : unload8mSqr;
                        if (dSqr > lim) cancel = true;
                    }
                }
            }

            if (cancel)
            {
                CancelInProgressBuild();
            }
        }

        double tSpatialStart = _frameBudgetTimer.Elapsed.TotalMilliseconds;
        _lastFrameTimings.EvictionMs = (float)(tSpatialStart - tEvictStart);

        // 3. Consulta espacial local O(preload) para base 32 m + janelas locais para subcélulas esparsas de 8 m e 4 m
        EffectivePreloadRadius = VisibleAreaExceedsBudget ? safeDraw : safePreload;
        float effectivePreloadSqr = EffectivePreloadRadius * EffectivePreloadRadius;
        float searchPad = EffectivePreloadRadius + _deformationMargin + _sampler.Settings.LeafDispersion;

        float localCamX = cameraPosition.x - _terrainWorldOrigin.x;
        float localCamZ = cameraPosition.z - _terrainWorldOrigin.z;

        int minCX = Mathf.Clamp(Mathf.FloorToInt((localCamX - searchPad) / Mathf.Max(0.01f, _chunkWorldSizeX)), 0, _gridCountX - 1);
        int maxCX = Mathf.Clamp(Mathf.FloorToInt((localCamX + searchPad) / Mathf.Max(0.01f, _chunkWorldSizeX)), 0, _gridCountX - 1);
        int minCZ = Mathf.Clamp(Mathf.FloorToInt((localCamZ - searchPad) / Mathf.Max(0.01f, _chunkWorldSizeZ)), 0, _gridCountZ - 1);
        int maxCZ = Mathf.Clamp(Mathf.FloorToInt((localCamZ + searchPad) / Mathf.Max(0.01f, _chunkWorldSizeZ)), 0, _gridCountZ - 1);

        _pendingRequests.Clear();
        int currentToken = _generationToken;
        bool anyVisibleBaseUnloaded = false;
        int visibleResidentBaseCount = 0;

        for (int cx = minCX; cx <= maxCX; cx++)
        {
            int rowBase = cx * _gridCountZ;
            for (int cz = minCZ; cz <= maxCZ; cz++)
            {
                int slotIdx = rowBase + cz;
                ChunkResidencyState state = _gridSlots[slotIdx].State;

                if (_inProgressBuild.IsActive && _inProgressBuild.Kind == RequestKind.BaseChunk && _inProgressBuild.SlotIndex == slotIdx)
                    continue;
                if (HasInFlightAsyncJobFor(RequestKind.BaseChunk, slotIdx, default))
                    continue;

                float sqrDist = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in _gridSlots[slotIdx].PermanentCellBounds, cameraPosition, distanceMetric);
                _gridSlots[slotIdx].LastSqrDistance = sqrDist;

                if (sqrDist > effectivePreloadSqr)
                    continue;

                bool isPreloadZone = sqrDist > drawSqr;
                if (!isPreloadZone && state == ChunkResidencyState.Resident &&
                    (!hasFrustum || GeometryUtility.TestPlanesAABB(frustumPlanes, _gridSlots[slotIdx].PermanentCellBounds)))
                {
                    visibleResidentBaseCount++;
                }
                int targetLod;
                if (!useResidentLod)
                {
                    targetLod = 0;
                }
                else if (isPreloadZone || (_isRecoveringFastCoverage && state == ChunkResidencyState.Unloaded))
                {
                    // Pré-carga e primeira cobertura pós-teleporte usam a faixa mais leve
                    targetLod = lightestBandIdx;
                }
                else
                {
                    targetLod = lodSettings.EvaluateBandIndexConservative(
                        Mathf.Sqrt(sqrDist),
                        state == ChunkResidencyState.Resident ? _gridSlots[slotIdx].ResidentLodBand : -1);
                }

                // A camada base de 32 m nunca armazena > 100% quando subcélulas próximas estão ativas
                float rawMult = useResidentLod ? lodSettings.GetBand(targetLod).ResidentDensityMultiplier : 1.0f;
                float baseMaxMult = useSparseNearSubcells ? Mathf.Min(1.0f, rawMult) : (isProgressiveV2 ? rawMult : Mathf.Min(1.0f, rawMult));

                bool needsRefresh = _gridSlots[slotIdx].NeedsRefresh;
                // Empty only proves the sampled prefix contains no roots (unless invalidated).
                if (!needsRefresh && state == ChunkResidencyState.ConfirmedEmpty &&
                    (!isProgressiveV2 || baseMaxMult <= _gridSlots[slotIdx].ResidentMaxMultiplier))
                    continue;

                bool sameMultiplier = Mathf.Abs(_gridSlots[slotIdx].ResidentMaxMultiplier - baseMaxMult) <= 0.005f;
                bool alreadySatisfied = !needsRefresh && state == ChunkResidencyState.Resident &&
                    (!useResidentLod || (isProgressiveV2 ? sameMultiplier : (_gridSlots[slotIdx].ResidentLodBand == targetLod && sameMultiplier)));
                if (alreadySatisfied)
                {
                    // Em ProgressiveV2, o LOD geométrico é trocado dinamicamente pelo renderer sem reamostrar quando o multiplicador não mudou
                    if (isProgressiveV2 && _gridSlots[slotIdx].ResidentLodBand != targetLod)
                    {
                        _gridSlots[slotIdx].ResidentLodBand = targetLod;
                    }
                    _gridSlots[slotIdx].FirstDiscoveredTimestamp = 0L;
                    continue;
                }

                if (!isPreloadZone && state == ChunkResidencyState.Unloaded)
                    anyVisibleBaseUnloaded = true;

                bool inView = IsBoundsPrioritizedInView(in _gridSlots[slotIdx].PermanentCellBounds, cameraPosition, normForward, hasForward, frustumPlanes, hasFrustum, sqrDist, rearCovSqr);
                int priorityTier = needsRefresh ? 0 : (isPreloadZone ? 4 : (inView ? 0 : 3));
                float prioSqr = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in _gridSlots[slotIdx].PermanentCellBounds, predictedCamPos, distanceMetric);
                if (_gridSlots[slotIdx].FirstDiscoveredTimestamp == 0L)
                    _gridSlots[slotIdx].FirstDiscoveredTimestamp = Stopwatch.GetTimestamp();

                _pendingRequests.Add(new PendingRequest
                {
                    Kind = RequestKind.BaseChunk,
                    SlotIndex = slotIdx,
                    PriorityTier = priorityTier,
                    PrioritySqrDistance = prioSqr,
                    RealSqrDistance = sqrDist,
                    TargetLodBand = targetLod,
                    MinMultiplier = 0f,
                    MaxMultiplier = baseMaxMult,
                    GenerationToken = currentToken
                });
            }
        }

        // Atualiza marcos de recuperação pós-teleporte
        if (_isRecoveringFastCoverage && !anyVisibleBaseUnloaded)
        {
            if (!_firstCoverageRecorded)
            {
                TimeToFirstCoverageMs = (float)_recoveryTimer.Elapsed.TotalMilliseconds;
                _firstCoverageRecorded = true;
            }
            _isRecoveringFastCoverage = false;
        }

        // 3b. Descobre subcélulas esparsas próximas de 8 m (até 40 m) e 4 m (até 15 m) apenas quando não estamos em primeira cobertura emergencial
        if (useSparseNearSubcells && !_isRecoveringFastCoverage && !VisibleAreaExceedsBudget)
        {
            if (tier8Cap > 1.001f)
            {
                EnqueueNearSubcellTier(
                    tier: 1,
                    subcellCells: NearSubcellSize8m,
                    radiusMeters: safe8mRadius,
                    minMult: 1.0f,
                    maxMultCap: tier8Cap,
                    priorityTierVisible: 1,
                    priorityTierBehind: 3,
                    cameraPosition: cameraPosition,
                    predictedCamPos: predictedCamPos,
                    normForward: normForward,
                    hasForward: hasForward,
                    frustumPlanes: frustumPlanes,
                    hasFrustum: hasFrustum,
                    rearCovSqr: rearCovSqr,
                    lodSettings: lodSettings,
                    distanceMetric: distanceMetric,
                    currentToken: currentToken);
            }

            EnqueueNearSubcellTier(
                tier: 2,
                subcellCells: NearSubcellSize4m,
                radiusMeters: safe4mRadius,
                minMult: tier8Cap,
                maxMultCap: GrassLodBand.MaxResidentMultiplier,
                priorityTierVisible: 2,
                priorityTierBehind: 3,
                cameraPosition: cameraPosition,
                predictedCamPos: predictedCamPos,
                normForward: normForward,
                hasForward: hasForward,
                frustumPlanes: frustumPlanes,
                hasFrustum: hasFrustum,
                rearCovSqr: rearCovSqr,
                lodSettings: lodSettings,
                distanceMetric: distanceMetric,
                currentToken: currentToken);
        }

        if (_pendingRequests.Count > 1)
        {
            _pendingRequests.Sort(_priorityComparison);
        }

        double tWorkStart = _frameBudgetTimer.Elapsed.TotalMilliseconds;
        _lastFrameTimings.SpatialQueryMs = (float)(tWorkStart - tSpatialStart);

        // 4. Processa amostragem incremental e upload GPU respeitando orçamento total de ms e bytes/frame
        float maxMs = Mathf.Max(0.25f, maxBuildMsPerFrame);
        long maxBytes = Math.Max((long)activeStride, maxUploadBytesPerFrame);
        VisibleAreaExceedsBudget = false;
        DensityReducedByBudget = false;

        double samplingMsAccum = 0d;
        int rowsPerSlice = ComputeAdaptiveRowsPerSlice();
        int nextPendingIndex = 0;

        // No frame exato de teleporte sem nenhum chunk residente visível no frustum/alcance atual
        // (inclusive quando há chunks antigos residentes fora da visão), garante 1 chunk base leve imediato
        // sem jamais desligar o pipeline Async Burst nos quadros seguintes de recuperação!
        bool guaranteeImmediateFirstChunk = teleportedThisFrame && visibleResidentBaseCount == 0 && LastFrameLoadedChunks == 0;
        bool asyncBurstActive = IsAsyncBurstEnabled && isProgressiveV2;

        // 4a. Gerencia jobs assíncronos em voo: descarta apenas por token global, ProfileVersion global ou saída de alcance
        //     (edições regionais já cancelam espacialmente apenas os jobs afetados em InvalidateRegion, preservando jobs distantes!)
        if (asyncBurstActive && _asyncJobs.Count > 0)
        {
            uint currentProfileVer = _nativeSnapshot.ProfileVersion;
            for (int i = _asyncJobs.Count - 1; i >= 0; i--)
            {
                AsyncInFlightJob job = _asyncJobs[i];
                job.AgeFrames++;
                _asyncJobs[i] = job;

                bool staleToken = job.Request.GenerationToken != _generationToken;
                bool staleProfile = job.JobHandle.ProfileVersion != currentProfileVer;
                bool outOfRange = false;
                if (!staleToken && !staleProfile)
                {
                    if (job.Request.Kind == RequestKind.BaseChunk)
                    {
                        float dSqr = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(
                            in _gridSlots[job.Request.SlotIndex].PermanentCellBounds, cameraPosition, distanceMetric);
                        outOfRange = dSqr > unloadSqr;
                    }
                    else if (!_nearSubcells.TryGetValue(job.Request.SubcellKey, out NearSubcellSlot sSlot))
                    {
                        outOfRange = true;
                    }
                    else
                    {
                        float dSqr = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in sSlot.PermanentBounds, cameraPosition, distanceMetric);
                        float limitSqr = job.Request.SubcellKey.Tier == 2 ? unload4mSqr : unload8mSqr;
                        outOfRange = dSqr > limitSqr;
                    }
                }

                if (staleToken || staleProfile || outOfRange)
                {
                    _parallelSampler.CancelRequestSafely(job.JobHandle);
                    _currentTempNativeBytes = Math.Max(0L, _currentTempNativeBytes - job.EstimatedTempBytes);
                    _asyncJobs.RemoveAt(i);
                    DiscardedStaleJobCount++;
                }
            }
        }

        // 4b. Adota no máximo 1 job concluído por quadro respeitando estritamente o orçamento de CPU (buffers Persistent não expiram!)
        if (asyncBurstActive && !_inProgressBuild.IsActive)
        {
            for (int i = 0; i < _asyncJobs.Count; i++)
            {
                AsyncInFlightJob job = _asyncJobs[i];
                if (!job.JobHandle.IsCompleted)
                    continue;

                if (_frameBudgetTimer.Elapsed.TotalMilliseconds >= maxMs || (maxBytes - LastFrameUploadedBytes) < activeStride)
                    break;

                _asyncJobs.RemoveAt(i);
                _currentTempNativeBytes = Math.Max(0L, _currentTempNativeBytes - job.EstimatedTempBytes);

                long adoptTs = Stopwatch.GetTimestamp();
                float sampMs = (float)((adoptTs - job.ScheduledTimestamp) * 1000.0 / Stopwatch.Frequency);
                PushRingSample(_samplingLatencyRing, ref _samplingLatencyWriteIdx, ref _samplingLatencyCount, sampMs);

                double tAdopt0 = _frameBudgetTimer.Elapsed.TotalMilliseconds;
                _reusableSampleBatch.Clear();
                bool hasAny = false;
                Vector3 minP = Vector3.zero, maxP = Vector3.zero;
                _parallelSampler.CompleteAndCopyToBatch(job.JobHandle, _reusableSampleBatch, ref hasAny, ref minP, ref maxP);
                AsyncJobsCompletedTotal++;
                samplingMsAccum += _frameBudgetTimer.Elapsed.TotalMilliseconds - tAdopt0;

                _inProgressBuild = new IncrementalChunkBuildState
                {
                    Phase = IncrementalBuildPhase.Sampling,
                    Kind = job.Request.Kind,
                    SlotIndex = job.Request.SlotIndex,
                    SubcellKey = job.Request.SubcellKey,
                    TargetLodBand = job.Request.TargetLodBand,
                    MinMultiplier = job.Request.MinMultiplier,
                    MaxMultiplier = job.Request.MaxMultiplier,
                    GenerationToken = job.Request.GenerationToken,
                    SqrDistanceAtStart = job.Request.RealSqrDistance,
                    HasAnySample = hasAny,
                    MinPos = minP,
                    MaxPos = maxP,
                    ReservedHandle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 },
                    IsProgressiveDirect = job.IsProgressiveDirect,
                    AlreadySortedBySpeciesAndLod = job.JobHandle.SortedBySpeciesAndLod,
                    FirstDiscoveredTimestamp = job.FirstDiscoveredTimestamp,
                    AdoptedTimestamp = adoptTs
                };

                float legacyDensityFraction = useResidentLod ? lodSettings.GetBand(_inProgressBuild.TargetLodBand).SafeDrawDensityFraction : 1f;
                bool reserved = TransitionToUploadingPhase(drawSqr, safeDraw, legacyDensityFraction, useResidentLod, out bool budgetStopped);
                if (budgetStopped)
                    break;
                if (reserved)
                {
                    StepIncrementalUpload(maxMs, maxBytes, activeStride, terrainNormalBlend, hasBakedTerrainColor);
                }
                // Limita a adoção a 1 chunk concluído por quadro para eliminar picos de CPU P95 > 16,67 ms
                break;
            }
        }

        // 4c. Agenda novos jobs Burst assíncronos em paralelo até MaxConcurrentAsyncJobs e orçamento nativo temporário
        if (asyncBurstActive && !guaranteeImmediateFirstChunk)
        {
            TerrainDataProcessor proc = _sampler.TerrainProcessor;
            int sampleStructBytes = UnsafeUtility.SizeOf<NativeGrassBladeSample>();
            bool sortInBurst = _renderer.SpeciesCount > 1;
            while (nextPendingIndex < _pendingRequests.Count &&
                   _asyncJobs.Count < _maxConcurrentAsyncJobs &&
                   _currentTempNativeBytes < _maxTempNativeBudgetBytes)
            {
                PendingRequest req = _pendingRequests[nextPendingIndex];
                if (req.GenerationToken != _generationToken)
                {
                    nextPendingIndex++;
                    continue;
                }
                if (HasInFlightAsyncJobFor(req.Kind, req.SlotIndex, req.SubcellKey))
                {
                    nextPendingIndex++;
                    continue;
                }

                int xStart, xEnd, zStart, zEnd;
                long firstDiscoveredTs;
                if (req.Kind == RequestKind.BaseChunk)
                {
                    int cx = _gridSlots[req.SlotIndex].ChunkX;
                    int cz = _gridSlots[req.SlotIndex].ChunkZ;
                    xStart = cx * _chunkSize;
                    xEnd = Mathf.Min(xStart + _chunkSize, proc.TerrainWidth);
                    zStart = cz * _chunkSize;
                    zEnd = Mathf.Min(zStart + _chunkSize, proc.TerrainHeight);
                    firstDiscoveredTs = _gridSlots[req.SlotIndex].FirstDiscoveredTimestamp;
                }
                else
                {
                    if (!_nearSubcells.TryGetValue(req.SubcellKey, out NearSubcellSlot sub))
                    {
                        nextPendingIndex++;
                        continue;
                    }
                    xStart = sub.CellXStart;
                    xEnd = sub.CellXEnd;
                    zStart = sub.CellZStart;
                    zEnd = sub.CellZEnd;
                    firstDiscoveredTs = sub.FirstDiscoveredTimestamp;
                }

                int cells = Mathf.Max(1, (xEnd - xStart) * (zEnd - zStart));
                int maxPerCell = Mathf.CeilToInt(_sampler.BaseClumpsPerSquareMeter * Mathf.Max(0.1f, req.MaxMultiplier)) + 2;
                long estBytes = (long)Mathf.Max(64, cells * maxPerCell) * sampleStructBytes;
                if (_asyncJobs.Count > 0 && _currentTempNativeBytes + estBytes > _maxTempNativeBudgetBytes)
                    break;

                GrassAsyncSampleRequest handle = _parallelSampler.ScheduleRegionSamplingAsync(
                    _nativeSnapshot, xStart, xEnd, zStart, zEnd,
                    req.MinMultiplier, req.MaxMultiplier,
                    computeFullRotation: false,
                    generationToken: _generationToken,
                    sortBySpeciesAndLod: sortInBurst);

                nextPendingIndex++;
                if (handle.IsDisposed)
                    continue;

                long schedTs = Stopwatch.GetTimestamp();
                if (firstDiscoveredTs <= 0L) firstDiscoveredTs = schedTs;
                float qMs = (float)((schedTs - firstDiscoveredTs) * 1000.0 / Stopwatch.Frequency);
                PushRingSample(_queueLatencyRing, ref _queueLatencyWriteIdx, ref _queueLatencyCount, qMs);

                _asyncJobs.Add(new AsyncInFlightJob
                {
                    Request = req,
                    JobHandle = handle,
                    AgeFrames = 0,
                    EstimatedTempBytes = estBytes,
                    FirstDiscoveredTimestamp = firstDiscoveredTs,
                    ScheduledTimestamp = schedTs,
                    IsProgressiveDirect = isProgressiveV2
                });
                _currentTempNativeBytes += estBytes;
                if (_currentTempNativeBytes > PeakTempNativeBytes)
                    PeakTempNativeBytes = _currentTempNativeBytes;
                AsyncJobsScheduledTotal++;
            }
        }

        while (_inProgressBuild.IsActive || (!asyncBurstActive && nextPendingIndex < _pendingRequests.Count) || (guaranteeImmediateFirstChunk && LastFrameLoadedChunks == 0 && nextPendingIndex < _pendingRequests.Count))
        {
            bool allowImmediateBurst = guaranteeImmediateFirstChunk && LastFrameLoadedChunks == 0;
            if (!_inProgressBuild.IsActive)
            {
                if (!allowImmediateBurst && (_frameBudgetTimer.Elapsed.TotalMilliseconds >= maxMs || (maxBytes - LastFrameUploadedBytes) < activeStride))
                    break;

                PendingRequest req = _pendingRequests[nextPendingIndex++];
                if (req.GenerationToken != _generationToken)
                    continue;

                if (req.Kind == RequestKind.BaseChunk)
                {
                    ChunkResidencyState curState = _gridSlots[req.SlotIndex].State;
                    if (curState == ChunkResidencyState.ConfirmedEmpty && req.MaxMultiplier <= _gridSlots[req.SlotIndex].ResidentMaxMultiplier)
                        continue;
                    if (curState == ChunkResidencyState.Resident &&
                        (!useResidentLod || (isProgressiveV2
                            ? Mathf.Abs(_gridSlots[req.SlotIndex].ResidentMaxMultiplier - req.MaxMultiplier) <= 0.005f
                            : (_gridSlots[req.SlotIndex].ResidentLodBand == req.TargetLodBand &&
                               Mathf.Abs(_gridSlots[req.SlotIndex].ResidentMaxMultiplier - req.MaxMultiplier) <= 0.005f))))
                        continue;

                    BeginIncrementalBaseBuild(req, isProgressiveV2);
                }
                else
                {
                    if (!_nearSubcells.TryGetValue(req.SubcellKey, out NearSubcellSlot sub))
                        continue;
                    if (sub.State == ChunkResidencyState.ConfirmedEmpty && req.MinMultiplier >= sub.ResidentMinMultiplier && req.MaxMultiplier <= sub.ResidentMaxMultiplier)
                        continue;
                    if (sub.State == ChunkResidencyState.Resident &&
                        Mathf.Abs(sub.ResidentMinMultiplier - req.MinMultiplier) <= 0.005f &&
                        Mathf.Abs(sub.ResidentMaxMultiplier - req.MaxMultiplier) <= 0.005f)
                        continue;

                    BeginIncrementalSubcellBuild(req, in sub);
                }
            }

            if (_inProgressBuild.Phase == IncrementalBuildPhase.Sampling)
            {
                double tSamp0 = _frameBudgetTimer.Elapsed.TotalMilliseconds;
                float effectiveSampMs = allowImmediateBurst ? Mathf.Max(maxMs, 8f) : maxMs;
                bool finishedSampling = StepIncrementalSampling(effectiveSampMs, rowsPerSlice);
                samplingMsAccum += _frameBudgetTimer.Elapsed.TotalMilliseconds - tSamp0;

                if (!finishedSampling)
                    break;

                float legacyDensityFraction = useResidentLod ? lodSettings.GetBand(_inProgressBuild.TargetLodBand).SafeDrawDensityFraction : 1f;
                bool reservedForUpload = TransitionToUploadingPhase(drawSqr, safeDraw, legacyDensityFraction, useResidentLod, out bool budgetStopped);
                if (budgetStopped)
                    break;

                if (!reservedForUpload)
                {
                    if (!allowImmediateBurst && _frameBudgetTimer.Elapsed.TotalMilliseconds >= maxMs)
                        break;
                    continue;
                }
            }

            if (_inProgressBuild.Phase == IncrementalBuildPhase.Uploading)
            {
                float effectiveUpMs = allowImmediateBurst ? Mathf.Max(maxMs, 8f) : maxMs;
                bool finishedUpload = StepIncrementalUpload(effectiveUpMs, maxBytes, activeStride, terrainNormalBlend, hasBakedTerrainColor);
                if (!finishedUpload)
                {
                    break;
                }

                if (_frameBudgetTimer.Elapsed.TotalMilliseconds >= maxMs || (maxBytes - LastFrameUploadedBytes) < activeStride)
                    break;
            }
        }

        _remainingPendingRequests = Mathf.Max(0, _pendingRequests.Count - nextPendingIndex);

        // Marca tempo até qualidade máxima após teleporte quando a fila visível + próxima zera
        if (_firstCoverageRecorded && TimeToFullQualityMs <= 0f && !_inProgressBuild.IsActive && _remainingPendingRequests == 0)
        {
            TimeToFullQualityMs = (float)_recoveryTimer.Elapsed.TotalMilliseconds;
            _recoveryTimer.Stop();
        }

        if (LastFrameUnloadedChunks > 0)
        {
            _renderer.TrimTrailingEmptyBlocks(maxRetainedEmptyBlocks: 1);
        }

        _renderer.ExternalOverheadBytes = EstimatedStreamingOverheadBytes;
        _frameBudgetTimer.Stop();

        double totalMs = _frameBudgetTimer.Elapsed.TotalMilliseconds;
        _lastFrameTimings.SamplingMs = (float)samplingMsAccum;
        _lastFrameTimings.PackingMs = (float)_accumPackingMs;
        _lastFrameTimings.GpuUploadMs = (float)_accumGpuUploadMs;
        _lastFrameTimings.TotalMs = (float)totalMs;
        if (totalMs > maxMs)
        {
            _lastFrameTimings.OverBudgetMs = (float)(totalMs - maxMs);
            BatchOverrunCount++;
        }
    }

    /// <summary>
    /// Atualiza o cache regional de alphamaps e invalida chunks base e subcélulas esparsas afetadas.
    /// Para HeightSculpt, expande effectiveBounds com o halo de normais do terreno para invalidar vizinhos afetados.
    /// </summary>
    public int InvalidateRegion(Bounds worldBounds, TerrainInvalidationKind kind = TerrainInvalidationKind.AlphamapPaint)
    {
        if (!_isInitialized || _gridSlots == null)
            return 0;

        Bounds effectiveBounds = worldBounds;
        Bounds snapshotBounds = worldBounds;
        if (_sampler != null && _sampler.TerrainProcessor != null)
        {
            TerrainDataProcessor proc = _sampler.TerrainProcessor;
            float dispersionMargin = Mathf.Max(0f, _sampler.Settings.LeafDispersion);
            snapshotBounds = proc.ComputeInvalidatedRegion(worldBounds, kind, _chunkSize, dispersionMargin).WorldBounds;
            if (kind == TerrainInvalidationKind.HeightSculpt)
            {
                effectiveBounds = snapshotBounds;
            }
            else if (dispersionMargin > 0.001f)
            {
                effectiveBounds.Expand(new Vector3(dispersionMargin * 2f, 0f, dispersionMargin * 2f));
            }
            if (kind == TerrainInvalidationKind.HeightSculpt)
                proc.RefreshHeightmapRegion(snapshotBounds);
            if (kind == TerrainInvalidationKind.AlphamapPaint)
                proc.RefreshAlphamapRegion(snapshotBounds);
            if (kind == TerrainInvalidationKind.DensityMaskEdit || kind == TerrainInvalidationKind.AlphamapPaint)
                _sampler.RefreshDensityMapRegion(snapshotBounds);

            if (_nativeSnapshot != null && _nativeSnapshot.IsCreated)
            {
                if (kind == TerrainInvalidationKind.HeightSculpt)
                {
                    proc.RefreshNativeSnapshotRegion(_nativeSnapshot, snapshotBounds, TerrainInvalidationKind.HeightSculpt, _chunkSize);
                }
                if (kind == TerrainInvalidationKind.AlphamapPaint)
                {
                    proc.RefreshNativeSnapshotRegion(_nativeSnapshot, snapshotBounds, TerrainInvalidationKind.AlphamapPaint, _chunkSize);
                }
                if (_sampler.DensityMapR != null && (kind == TerrainInvalidationKind.DensityMaskEdit || kind == TerrainInvalidationKind.AlphamapPaint))
                {
                    proc.RefreshNativeSnapshotRegion(_nativeSnapshot, snapshotBounds, TerrainInvalidationKind.DensityMaskEdit, _chunkSize,
                        _sampler.DensityMapR, _sampler.DensityMapWidth, _sampler.DensityMapHeight);
                }
            }
        }

        // Cancela espacialmente apenas jobs em voo cuja área intersecta a região expandida (preserva jobs distantes!)
        for (int i = _asyncJobs.Count - 1; i >= 0; i--)
        {
            AsyncInFlightJob job = _asyncJobs[i];
            bool intersects = job.Request.Kind == RequestKind.BaseChunk
                ? _gridSlots[job.Request.SlotIndex].PermanentCellBounds.Intersects(effectiveBounds)
                : (_nearSubcells.TryGetValue(job.Request.SubcellKey, out NearSubcellSlot sJ) && sJ.PermanentBounds.Intersects(effectiveBounds));

            if (intersects)
            {
                _parallelSampler?.CancelRequestSafely(job.JobHandle);
                _currentTempNativeBytes = Math.Max(0L, _currentTempNativeBytes - job.EstimatedTempBytes);
                _asyncJobs.RemoveAt(i);
                DiscardedStaleJobCount++;
            }
        }

        if (_inProgressBuild.IsActive)
        {
            if (_inProgressBuild.Kind == RequestKind.BaseChunk &&
                _gridSlots[_inProgressBuild.SlotIndex].PermanentCellBounds.Intersects(effectiveBounds))
            {
                CancelInProgressBuild();
            }
            else if (_inProgressBuild.Kind != RequestKind.BaseChunk &&
                     _nearSubcells.TryGetValue(_inProgressBuild.SubcellKey, out NearSubcellSlot subInProg) &&
                     subInProg.PermanentBounds.Intersects(effectiveBounds))
            {
                CancelInProgressBuild();
            }
        }

        int invalidated = 0;
        int keptVisible = 0;

        // Invalida subcélulas esparsas na região (mantém residente anterior visível até substituto pronto quando em modo assíncrono)
        for (int i = _activeSubcellKeys.Count - 1; i >= 0; i--)
        {
            NearSubcellKey key = _activeSubcellKeys[i];
            if (!_nearSubcells.TryGetValue(key, out NearSubcellSlot sub))
            {
                RemoveActiveSubcellKeyAt(i);
                continue;
            }
            if (!sub.PermanentBounds.Intersects(effectiveBounds))
                continue;

            if (sub.State == ChunkResidencyState.Resident)
            {
                if (IsAsyncBurstEnabled)
                {
                    sub.NeedsRefresh = true;
                    sub.FirstDiscoveredTimestamp = Stopwatch.GetTimestamp();
                    _nearSubcells[key] = sub;
                    keptVisible++;
                    invalidated++;
                    continue;
                }
                GrassIndirectRenderer.ChunkAllocationHandle h = sub.Handle;
                _renderer.ReleaseChunk(ref h);
                DecrementSubcellCounter(key.Tier);
                invalidated++;
            }
            _nearSubcells.Remove(key);
            RemoveActiveSubcellKeyAt(i);
        }

        // Invalida chunks base na região (em modo assíncrono, mantém o chunk anterior visível até o substituto commitar atomicamente)
        for (int i = _activeSlotIndices.Count - 1; i >= 0; i--)
        {
            int slotIdx = _activeSlotIndices[i];
            if (!_gridSlots[slotIdx].PermanentCellBounds.Intersects(effectiveBounds))
                continue;

            if (_gridSlots[slotIdx].State == ChunkResidencyState.Resident)
            {
                if (IsAsyncBurstEnabled)
                {
                    _gridSlots[slotIdx].NeedsRefresh = true;
                    _gridSlots[slotIdx].FirstDiscoveredTimestamp = Stopwatch.GetTimestamp();
                    keptVisible++;
                    invalidated++;
                    continue;
                }
                UnloadSlot(slotIdx);
                invalidated++;
            }
            else if (_gridSlots[slotIdx].State == ChunkResidencyState.ConfirmedEmpty)
            {
                _gridSlots[slotIdx].State = ChunkResidencyState.Unloaded;
                _gridSlots[slotIdx].NeedsRefresh = false;
                invalidated++;
            }

            int last = _activeSlotIndices.Count - 1;
            _activeSlotIndices[i] = _activeSlotIndices[last];
            _activeSlotIndices.RemoveAt(last);
        }

        LastInvalidatedKeptVisibleCount = keptVisible;
        return invalidated;
    }

    /// <summary>
    /// Descarrega todos os chunks base e subcélulas esparsas residentes e reinicia o estado interno.
    /// </summary>
    public void Reset()
    {
        CancelInProgressBuild();
        DisposeAsyncBurstResources();

        if (_renderer != null)
        {
            for (int i = 0; i < _activeSubcellKeys.Count; i++)
            {
                if (_nearSubcells.TryGetValue(_activeSubcellKeys[i], out NearSubcellSlot sub) &&
                    sub.State == ChunkResidencyState.Resident)
                {
                    GrassIndirectRenderer.ChunkAllocationHandle h = sub.Handle;
                    _renderer.ReleaseChunk(ref h);
                }
            }

            if (_gridSlots != null)
            {
                for (int i = 0; i < _activeSlotIndices.Count; i++)
                {
                    int slotIdx = _activeSlotIndices[i];
                    if (_gridSlots[slotIdx].State == ChunkResidencyState.Resident)
                    {
                        UnloadSlot(slotIdx);
                    }
                }
            }
        }

        _nearSubcells.Clear();
        _activeSubcellKeys.Clear();
        _activeSlotIndices.Clear();
        _gridSlots = null;
        _pendingRequests.Clear();
        _reusableSampleBatch.Clear();
        ResidentChunkCount = 0;
        ActiveNearSubcell4mCount = 0;
        ActiveNearSubcell8mCount = 0;
        VisibleAreaExceedsBudget = false;
        DensityReducedByBudget = false;
        EffectivePreloadRadius = 0f;
        LastFrameLoadedChunks = 0;
        LastFrameUnloadedChunks = 0;
        LastFrameUploadedBytes = 0L;
        LastFrameCandidatesEvaluated = 0L;
        DeferredLodUpgrades = 0;
        BatchOverrunCount = 0;
        TimeToFirstCoverageMs = 0f;
        TimeToFullQualityMs = 0f;
        _lastFrameTimings = default;
        _isRecoveringFastCoverage = false;
        _firstCoverageRecorded = false;
        _remainingPendingRequests = 0;
        _recoveryTimer.Reset();
        _isInitialized = false;
        _generationToken++;

        if (_renderer != null)
        {
            _renderer.ExternalOverheadBytes = 0L;
        }
    }

    private void EnqueueNearSubcellTier(
        byte tier,
        int subcellCells,
        float radiusMeters,
        float minMult,
        float maxMultCap,
        int priorityTierVisible,
        int priorityTierBehind,
        Vector3 cameraPosition,
        Vector3 predictedCamPos,
        Vector3 normForward,
        bool hasForward,
        Plane[] frustumPlanes,
        bool hasFrustum,
        float rearCovSqr,
        GrassLodSettings lodSettings,
        GrassDistanceMetric distanceMetric,
        int currentToken)
    {
        TerrainDataProcessor proc = _sampler.TerrainProcessor;
        int tW = proc.TerrainWidth;
        int tH = proc.TerrainHeight;
        if (tW <= 0 || tH <= 0)
            return;

        float subWorldX = subcellCells * _cellWorldSizeX;
        float subWorldZ = subcellCells * _cellWorldSizeZ;
        int subCountX = Mathf.CeilToInt((float)tW / subcellCells);
        int subCountZ = Mathf.CeilToInt((float)tH / subcellCells);

        float pad = radiusMeters + _deformationMargin + _sampler.Settings.LeafDispersion;
        float localCamX = cameraPosition.x - _terrainWorldOrigin.x;
        float localCamZ = cameraPosition.z - _terrainWorldOrigin.z;

        int minSX = Mathf.Clamp(Mathf.FloorToInt((localCamX - pad) / Mathf.Max(0.01f, subWorldX)), 0, subCountX - 1);
        int maxSX = Mathf.Clamp(Mathf.FloorToInt((localCamX + pad) / Mathf.Max(0.01f, subWorldX)), 0, subCountX - 1);
        int minSZ = Mathf.Clamp(Mathf.FloorToInt((localCamZ - pad) / Mathf.Max(0.01f, subWorldZ)), 0, subCountZ - 1);
        int maxSZ = Mathf.Clamp(Mathf.FloorToInt((localCamZ + pad) / Mathf.Max(0.01f, subWorldZ)), 0, subCountZ - 1);

        float radiusSqr = radiusMeters * radiusMeters;
        RequestKind reqKind = tier == 2 ? RequestKind.NearSubcell4m : RequestKind.NearSubcell8m;

        for (int sx = minSX; sx <= maxSX; sx++)
        {
            int x0 = sx * subcellCells;
            int x1 = Mathf.Min(x0 + subcellCells, tW);
            for (int sz = minSZ; sz <= maxSZ; sz++)
            {
                int z0 = sz * subcellCells;
                int z1 = Mathf.Min(z0 + subcellCells, tH);

                NearSubcellKey key = new NearSubcellKey { Tier = tier, SubX = sx, SubZ = sz };
                if (_inProgressBuild.IsActive && _inProgressBuild.Kind == reqKind && _inProgressBuild.SubcellKey.Equals(key))
                    continue;
                if (HasInFlightAsyncJobFor(reqKind, -1, key))
                    continue;

                bool exists = _nearSubcells.TryGetValue(key, out NearSubcellSlot slot);
                if (!exists)
                {
                    Bounds permBounds = ComputeSubcellPermanentBounds(x0, x1, z0, z1);
                    float sqrDCheck = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in permBounds, cameraPosition, distanceMetric);
                    if (sqrDCheck > radiusSqr)
                        continue;

                    int bandIdxNew = lodSettings.EvaluateBandIndex(Mathf.Sqrt(sqrDCheck), -1);
                    float bandMultNew = lodSettings.GetBand(bandIdxNew).ResidentDensityMultiplier;
                    float targetMaxNew = Mathf.Min(maxMultCap, bandMultNew);
                    if (targetMaxNew <= minMult + 0.001f)
                        continue;

                    slot = new NearSubcellSlot
                    {
                        Key = key,
                        CellXStart = x0,
                        CellXEnd = x1,
                        CellZStart = z0,
                        CellZEnd = z1,
                        PermanentBounds = permBounds,
                        RenderBounds = permBounds,
                        State = ChunkResidencyState.Unloaded,
                        Handle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 },
                        LastSqrDistance = sqrDCheck
                    };
                    _nearSubcells[key] = slot;
                    _activeSubcellKeys.Add(key);
                }



                float sqrDist = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in slot.PermanentBounds, cameraPosition, distanceMetric);
                slot.LastSqrDistance = sqrDist;
                _nearSubcells[key] = slot;

                if (sqrDist > radiusSqr)
                    continue;

                int targetBand = lodSettings.EvaluateBandIndex(
                    Mathf.Sqrt(sqrDist),
                    slot.State == ChunkResidencyState.Resident ? slot.ResidentLodBand : -1);
                float bandMult = lodSettings.GetBand(targetBand).ResidentDensityMultiplier;
                float targetMax = Mathf.Min(maxMultCap, bandMult);

                if (targetMax <= minMult + 0.001f || (!slot.NeedsRefresh && slot.State == ChunkResidencyState.ConfirmedEmpty &&
                    minMult >= slot.ResidentMinMultiplier && targetMax <= slot.ResidentMaxMultiplier))
                {
                    if (slot.FirstDiscoveredTimestamp != 0L)
                    {
                        slot.FirstDiscoveredTimestamp = 0L;
                        _nearSubcells[key] = slot;
                    }
                    continue;
                }

                if (!slot.NeedsRefresh && slot.State == ChunkResidencyState.Resident &&
                    Mathf.Abs(slot.ResidentMinMultiplier - minMult) <= 0.005f &&
                    Mathf.Abs(slot.ResidentMaxMultiplier - targetMax) <= 0.005f)
                {
                    if (slot.ResidentLodBand != targetBand || slot.FirstDiscoveredTimestamp != 0L)
                    {
                        slot.ResidentLodBand = targetBand;
                        slot.FirstDiscoveredTimestamp = 0L;
                        _nearSubcells[key] = slot;
                    }
                    continue;
                }

                if (slot.FirstDiscoveredTimestamp == 0L)
                {
                    slot.FirstDiscoveredTimestamp = Stopwatch.GetTimestamp();
                    _nearSubcells[key] = slot;
                }

                bool inView = IsBoundsPrioritizedInView(in slot.PermanentBounds, cameraPosition, normForward, hasForward, frustumPlanes, hasFrustum, sqrDist, rearCovSqr);
                float prioSqr = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in slot.PermanentBounds, predictedCamPos, distanceMetric);

                _pendingRequests.Add(new PendingRequest
                {
                    Kind = reqKind,
                    SlotIndex = -1,
                    SubcellKey = key,
                    PriorityTier = inView ? priorityTierVisible : priorityTierBehind,
                    PrioritySqrDistance = prioSqr,
                    RealSqrDistance = sqrDist,
                    TargetLodBand = targetBand,
                    MinMultiplier = minMult,
                    MaxMultiplier = targetMax,
                    GenerationToken = currentToken
                });
            }
        }
    }

    private Bounds ComputeSubcellPermanentBounds(int x0, int x1, int z0, int z1)
    {
        TerrainDataProcessor proc = _sampler.TerrainProcessor;
        float minX = _terrainWorldOrigin.x + x0 * _cellWorldSizeX;
        float maxX = _terrainWorldOrigin.x + x1 * _cellWorldSizeX;
        float minZ = _terrainWorldOrigin.z + z0 * _cellWorldSizeZ;
        float maxZ = _terrainWorldOrigin.z + z1 * _cellWorldSizeZ;

        float h0 = proc.GetSampledHeight(new Vector3(minX, 0f, minZ));
        float h1 = proc.GetSampledHeight(new Vector3(maxX, 0f, minZ));
        float h2 = proc.GetSampledHeight(new Vector3(minX, 0f, maxZ));
        float h3 = proc.GetSampledHeight(new Vector3(maxX, 0f, maxZ));
        float minY = Mathf.Min(Mathf.Min(h0, h1), Mathf.Min(h2, h3)) - _deformationMargin;
        float maxY = Mathf.Max(Mathf.Max(h0, h1), Mathf.Max(h2, h3)) + _maxBladeHeight + _deformationMargin;

        Bounds b = new Bounds();
        b.SetMinMax(new Vector3(minX, minY, minZ), new Vector3(maxX, maxY, maxZ));
        return b;
    }

    private static bool IsBoundsPrioritizedInView(
        in Bounds bounds,
        Vector3 cameraPos,
        Vector3 normForward,
        bool hasForward,
        Plane[] frustumPlanes,
        bool hasFrustum,
        float realSqrDist,
        float rearCovSqr)
    {
        // Cobertura traseira próxima sempre priorizada para giros rápidos de 180°
        if (realSqrDist <= rearCovSqr)
            return true;

        if (hasFrustum)
            return GeometryUtility.TestPlanesAABB(frustumPlanes, bounds);

        if (hasForward)
        {
            Vector3 toCenter = bounds.center - cameraPos;
            toCenter.y = 0f;
            if (toCenter.sqrMagnitude < 1f) return true;
            return Vector3.Dot(toCenter.normalized, new Vector3(normForward.x, 0f, normForward.z).normalized) >= -0.15f;
        }

        return true;
    }

    private int ComputeAdaptiveRowsPerSlice()
    {
        if (_sampler.Settings.DistributionMode == GrassDistributionMode.Clumps)
        {
            float baseRate = _sampler.BaseClumpsPerSquareMeter;
            if (baseRate >= 16f) return 1;
            if (baseRate >= 6f) return 2;
            return 4;
        }

        int density = Mathf.Max(1, _sampler.Settings.GrassDensity);
        if (density >= 12) return 1;
        if (density >= 6) return 2;
        return 4;
    }

    private void BeginIncrementalBaseBuild(PendingRequest req, bool isProgressiveV2)
    {
        int cx = _gridSlots[req.SlotIndex].ChunkX;
        int cz = _gridSlots[req.SlotIndex].ChunkZ;
        TerrainDataProcessor proc = _sampler.TerrainProcessor;

        int xStart = cx * _chunkSize;
        int xEnd = Mathf.Min(xStart + _chunkSize, proc.TerrainWidth);
        int zStart = cz * _chunkSize;
        int zEnd = Mathf.Min(zStart + _chunkSize, proc.TerrainHeight);

        _reusableSampleBatch.Clear();
        _inProgressBuild = new IncrementalChunkBuildState
        {
            Phase = IncrementalBuildPhase.Sampling,
            Kind = RequestKind.BaseChunk,
            SlotIndex = req.SlotIndex,
            TargetLodBand = req.TargetLodBand,
            MinMultiplier = req.MinMultiplier,
            MaxMultiplier = req.MaxMultiplier,
            GenerationToken = req.GenerationToken,
            SqrDistanceAtStart = req.RealSqrDistance,
            CurrentX = xStart,
            EndX = xEnd,
            StartZ = zStart,
            EndZ = zEnd,
            HasAnySample = false,
            MinPos = Vector3.zero,
            MaxPos = Vector3.zero,
            ReservedHandle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 },
            TargetUploadCount = 0,
            UploadedCount = 0,
            IsProgressiveDirect = isProgressiveV2
        };
    }

    private void BeginIncrementalSubcellBuild(PendingRequest req, in NearSubcellSlot slot)
    {
        _reusableSampleBatch.Clear();
        _inProgressBuild = new IncrementalChunkBuildState
        {
            Phase = IncrementalBuildPhase.Sampling,
            Kind = req.Kind,
            SlotIndex = -1,
            SubcellKey = req.SubcellKey,
            TargetLodBand = req.TargetLodBand,
            MinMultiplier = req.MinMultiplier,
            MaxMultiplier = req.MaxMultiplier,
            GenerationToken = req.GenerationToken,
            SqrDistanceAtStart = req.RealSqrDistance,
            CurrentX = slot.CellXStart,
            EndX = slot.CellXEnd,
            StartZ = slot.CellZStart,
            EndZ = slot.CellZEnd,
            HasAnySample = false,
            MinPos = Vector3.zero,
            MaxPos = Vector3.zero,
            ReservedHandle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 },
            TargetUploadCount = 0,
            UploadedCount = 0,
            IsProgressiveDirect = true
        };
    }

    private bool StepIncrementalSampling(float maxMs, int rowsPerSlice)
    {
        while (_inProgressBuild.CurrentX < _inProgressBuild.EndX)
        {
            int sliceEndX = Mathf.Min(_inProgressBuild.CurrentX + rowsPerSlice, _inProgressBuild.EndX);
            if (_inProgressBuild.IsProgressiveDirect)
            {
                long sliceCandidates = 0L;
                _sampler.AppendCellRangeProgressive(
                    _inProgressBuild.CurrentX,
                    sliceEndX,
                    _inProgressBuild.StartZ,
                    _inProgressBuild.EndZ,
                    _inProgressBuild.MinMultiplier,
                    _inProgressBuild.MaxMultiplier,
                    _reusableSampleBatch,
                    ref _inProgressBuild.HasAnySample,
                    ref _inProgressBuild.MinPos,
                    ref _inProgressBuild.MaxPos,
                    ref sliceCandidates,
                    computeFullRotation: false
                );
                LastFrameCandidatesEvaluated += sliceCandidates;
            }
            else
            {
                long beforeCand = _sampler.TotalCandidatesEvaluated;
                _sampler.AppendCellRange(
                    _inProgressBuild.CurrentX,
                    sliceEndX,
                    _inProgressBuild.StartZ,
                    _inProgressBuild.EndZ,
                    _reusableSampleBatch,
                    ref _inProgressBuild.HasAnySample,
                    ref _inProgressBuild.MinPos,
                    ref _inProgressBuild.MaxPos
                );
                LastFrameCandidatesEvaluated += Math.Max(0L, _sampler.TotalCandidatesEvaluated - beforeCand);
            }

            _inProgressBuild.CurrentX = sliceEndX;

            if (_inProgressBuild.CurrentX < _inProgressBuild.EndX &&
                _frameBudgetTimer.Elapsed.TotalMilliseconds >= maxMs)
            {
                return false;
            }
        }

        return true;
    }

    private bool TransitionToUploadingPhase(float drawSqr, float safeDraw, float legacyDensityFraction, bool useResidentLod, out bool budgetStopped)
    {
        budgetStopped = false;
        bool isEnrichment = _inProgressBuild.Kind != RequestKind.BaseChunk;
        int fullCount = _reusableSampleBatch.Count;

        if (!_inProgressBuild.HasAnySample || fullCount == 0)
        {
            if (isEnrichment)
            {
                if (_nearSubcells.TryGetValue(_inProgressBuild.SubcellKey, out NearSubcellSlot sub))
                {
                    if (sub.State == ChunkResidencyState.Resident)
                    {
                        GrassIndirectRenderer.ChunkAllocationHandle h = sub.Handle;
                        _renderer.ReleaseChunk(ref h);
                        DecrementSubcellCounter(_inProgressBuild.SubcellKey.Tier);
                    }
                    sub.Handle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 };
                    sub.State = ChunkResidencyState.ConfirmedEmpty;
                    sub.ResidentMinMultiplier = _inProgressBuild.MinMultiplier;
                    sub.ResidentMaxMultiplier = _inProgressBuild.MaxMultiplier;
                    sub.NeedsRefresh = false;
                    sub.FirstDiscoveredTimestamp = 0L;
                    _nearSubcells[_inProgressBuild.SubcellKey] = sub;
                }
            }
            else
            {
                int slotIdx = _inProgressBuild.SlotIndex;
                if (_gridSlots[slotIdx].State == ChunkResidencyState.Resident)
                {
                    UnloadSlot(slotIdx);
                }
                else if (_gridSlots[slotIdx].State == ChunkResidencyState.Unloaded)
                {
                    _activeSlotIndices.Add(slotIdx);
                }
                _gridSlots[slotIdx].State = ChunkResidencyState.ConfirmedEmpty;
                _gridSlots[slotIdx].ResidentMaxMultiplier = _inProgressBuild.MaxMultiplier;
                _gridSlots[slotIdx].NeedsRefresh = false;
                _gridSlots[slotIdx].FirstDiscoveredTimestamp = 0L;
            }

            _inProgressBuild.Phase = IncrementalBuildPhase.Idle;
            return false;
        }

        // Agrupa por espécie para o renderer; no caminho progressivo V2 com Burst já vem ordenado da worker thread!
        int targetCount = fullCount;
        if (_inProgressBuild.IsProgressiveDirect)
        {
            if (!_inProgressBuild.AlreadySortedBySpeciesAndLod && _renderer.SpeciesCount > 1)
            {
                GrassDistributionSampler.SortSamplesBySpeciesAndLodPriority(_reusableSampleBatch);
            }
        }
        else
        {
            if (_renderer.SpeciesCount > 1 || (useResidentLod && legacyDensityFraction < 0.999f))
            {
                GrassDistributionSampler.SortSamplesBySpeciesAndLodPriority(_reusableSampleBatch);
            }
            if (useResidentLod && legacyDensityFraction < 0.999f)
            {
                targetCount = GrassDistributionSampler.CompactSortedSpeciesByLodDensityInPlace(_reusableSampleBatch, legacyDensityFraction);
            }
        }

        GrassIndirectRenderer.SpeciesChunkSlice[] slices = _renderer.BuildSpeciesSlicesFromSortedBatch(
            _reusableSampleBatch, targetCount, out int totalBlades);
        int requiredCmds = slices != null && slices.Length > 0 ? slices.Length : 1;

        bool isLodTransition;
        if (isEnrichment)
        {
            isLodTransition = _nearSubcells.TryGetValue(_inProgressBuild.SubcellKey, out NearSubcellSlot subCheck) &&
                              subCheck.State == ChunkResidencyState.Resident;
        }
        else
        {
            isLodTransition = _gridSlots[_inProgressBuild.SlotIndex].State == ChunkResidencyState.Resident;
        }

        _renderer.ExternalOverheadBytes = EstimatedStreamingOverheadBytes;

        // Sob pressão de memória:
        // 1. Primeiro libera blocos vazios intermediários/finais
        // 2. Se for base visível, descarrega pré-carga distante e depois enriquecimento mais distante ANTES de recusar base visível
        // 3. Se for enriquecimento ou pré-carga, adia sem jamais remover a base visível
        if (!_renderer.CanFitInstances(targetCount, requiredCmds, allowLodTransitionHeadroom: isLodTransition))
        {
            _renderer.TryReclaimEmptyBlocksUnderPressure();
        }

        while (!_renderer.CanFitInstances(targetCount, requiredCmds, allowLodTransitionHeadroom: isLodTransition))
        {
            if (TryEvictFarthestResidentBeyond(drawSqr))
            {
                LastFrameUnloadedChunks++;
                EffectivePreloadRadius = safeDraw;
                continue;
            }

            if (!isEnrichment && _inProgressBuild.SqrDistanceAtStart <= drawSqr && TryEvictFarthestEnrichmentSubcell())
            {
                LastFrameUnloadedChunks++;
                DensityReducedByBudget = true;
                continue;
            }

            break;
        }

        Bounds sampleBounds = new Bounds();
        sampleBounds.SetMinMax(_inProgressBuild.MinPos, _inProgressBuild.MaxPos);
        sampleBounds.Expand(new Vector3(_deformationMargin * 2f, (_maxBladeHeight + _deformationMargin) * 2f, _deformationMargin * 2f));

        if (!_renderer.TryReserveChunkSlot(
            targetCount,
            sampleBounds,
            _terrainWorldOrigin,
            out GrassIndirectRenderer.ChunkAllocationHandle reserved,
            _inProgressBuild.TargetLodBand,
            speciesSlices: slices,
            totalBladesOverride: totalBlades,
            allowLodTransitionHeadroom: isLodTransition,
            isEnrichmentLayer: isEnrichment))
        {
            if (isEnrichment)
            {
                // Sob pressão, adia enriquecimento preservando integralmente a base visível
                DeferredLodUpgrades++;
                DensityReducedByBudget = true;
                _inProgressBuild.Phase = IncrementalBuildPhase.Idle;
                return false;
            }

            if (isLodTransition)
            {
                DeferredLodUpgrades++;
                DensityReducedByBudget = true;
                _inProgressBuild.Phase = IncrementalBuildPhase.Idle;
                return false;
            }

            if (_inProgressBuild.SqrDistanceAtStart <= drawSqr)
            {
                VisibleAreaExceedsBudget = true;
                DensityReducedByBudget = true;
            }
            _inProgressBuild.Phase = IncrementalBuildPhase.Idle;
            budgetStopped = true;
            return false;
        }

        _inProgressBuild.ReservedHandle = reserved;
        _inProgressBuild.FinalizedBounds = sampleBounds;
        _inProgressBuild.TargetUploadCount = targetCount;
        _inProgressBuild.UploadedCount = 0;
        _inProgressBuild.Phase = IncrementalBuildPhase.Uploading;
        return true;
    }

    private bool StepIncrementalUpload(float maxMs, long maxBytesPerFrame, int activeStride, float terrainNormalBlend, bool hasBakedTerrainColor)
    {
        int totalCount = _inProgressBuild.TargetUploadCount;
        long remainingBytes = maxBytesPerFrame - LastFrameUploadedBytes;
        int maxInstancesAllowed = (int)(Math.Max(0L, remainingBytes) / activeStride);

        if (maxInstancesAllowed <= 0)
            return false;

        int remainingInstances = totalCount - _inProgressBuild.UploadedCount;
        int sliceCount = Mathf.Min(maxInstancesAllowed, remainingInstances);

        if (sliceCount > 0)
        {
            int actuallyUploaded = _renderer.UploadChunkSlice(
                in _inProgressBuild.ReservedHandle,
                _reusableSampleBatch,
                _inProgressBuild.UploadedCount,
                sliceCount,
                _terrainWorldOrigin,
                terrainNormalBlend,
                hasBakedTerrainColor,
                _frameBudgetTimer,
                maxMs,
                _timingCallback
            );

            _inProgressBuild.UploadedCount += actuallyUploaded;
            LastFrameUploadedBytes += (long)actuallyUploaded * activeStride;
        }

        if (_inProgressBuild.UploadedCount < totalCount)
        {
            return false;
        }

        // Upload 100% concluído -> publicação atômica sem lacuna visual
        if (_inProgressBuild.Kind != RequestKind.BaseChunk)
        {
            if (_nearSubcells.TryGetValue(_inProgressBuild.SubcellKey, out NearSubcellSlot sub))
            {
                bool wasRes = sub.State == ChunkResidencyState.Resident;
                if (wasRes)
                {
                    GrassIndirectRenderer.ChunkAllocationHandle oldH = sub.Handle;
                    _renderer.ReleaseChunk(ref oldH);
                }

                _renderer.CommitReservedChunk(in _inProgressBuild.ReservedHandle);

                sub.Handle = _inProgressBuild.ReservedHandle;
                sub.RenderBounds = _inProgressBuild.FinalizedBounds;
                sub.State = ChunkResidencyState.Resident;
                sub.ResidentLodBand = _inProgressBuild.TargetLodBand;
                sub.ResidentMinMultiplier = _inProgressBuild.MinMultiplier;
                sub.ResidentMaxMultiplier = _inProgressBuild.MaxMultiplier;
                sub.NeedsRefresh = false;
                sub.FirstDiscoveredTimestamp = 0L;
                _nearSubcells[_inProgressBuild.SubcellKey] = sub;

                if (!wasRes)
                {
                    IncrementSubcellCounter(_inProgressBuild.SubcellKey.Tier);
                }
                LastFrameLoadedChunks++;
            }
            else
            {
                _renderer.CancelReservedChunk(ref _inProgressBuild.ReservedHandle);
            }
        }
        else
        {
            int slotIdx = _inProgressBuild.SlotIndex;
            bool wasAlreadyResident = _gridSlots[slotIdx].State == ChunkResidencyState.Resident;
            bool wasUnloaded = _gridSlots[slotIdx].State == ChunkResidencyState.Unloaded;
            if (wasAlreadyResident)
            {
                GrassIndirectRenderer.ChunkAllocationHandle oldHandle = _gridSlots[slotIdx].Handle;
                _renderer.ReleaseChunk(ref oldHandle);
            }

            _renderer.CommitReservedChunk(in _inProgressBuild.ReservedHandle);

            _gridSlots[slotIdx].Handle = _inProgressBuild.ReservedHandle;
            _gridSlots[slotIdx].RenderBounds = _inProgressBuild.FinalizedBounds;
            _gridSlots[slotIdx].State = ChunkResidencyState.Resident;
            _gridSlots[slotIdx].ResidentLodBand = _inProgressBuild.TargetLodBand;
            _gridSlots[slotIdx].ResidentMaxMultiplier = _inProgressBuild.MaxMultiplier;
            _gridSlots[slotIdx].GenerationToken = _generationToken;
            _gridSlots[slotIdx].NeedsRefresh = false;
            _gridSlots[slotIdx].FirstDiscoveredTimestamp = 0L;
            if (!wasAlreadyResident)
            {
                if (wasUnloaded) _activeSlotIndices.Add(slotIdx);
                ResidentChunkCount++;
            }
            LastFrameLoadedChunks++;
        }

        _inProgressBuild.Phase = IncrementalBuildPhase.Idle;
        _inProgressBuild.ReservedHandle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 };
        long commitTs = Stopwatch.GetTimestamp();
        if (_inProgressBuild.AdoptedTimestamp > 0L)
        {
            float upMs = (float)((commitTs - _inProgressBuild.AdoptedTimestamp) * 1000.0 / Stopwatch.Frequency);
            PushRingSample(_uploadLatencyRing, ref _uploadLatencyWriteIdx, ref _uploadLatencyCount, upMs);
        }
        if (_inProgressBuild.FirstDiscoveredTimestamp > 0L)
        {
            float e2eMs = (float)((commitTs - _inProgressBuild.FirstDiscoveredTimestamp) * 1000.0 / Stopwatch.Frequency);
            PushRingSample(_endToEndLatencyRing, ref _endToEndLatencyWriteIdx, ref _endToEndLatencyCount, e2eMs);
        }
        return true;
    }

    private void CancelInProgressBuild()
    {
        if (_inProgressBuild.Phase == IncrementalBuildPhase.Uploading && _renderer != null)
        {
            _renderer.CancelReservedChunk(ref _inProgressBuild.ReservedHandle);
        }

        _inProgressBuild.Phase = IncrementalBuildPhase.Idle;
        _inProgressBuild.UploadedCount = 0;
        _reusableSampleBatch.Clear();
    }

    private bool TryEvictFarthestEnrichmentSubcell()
    {
        int farthestIdx = -1;
        float maxSqr = -1f;
        NearSubcellKey farthestKey = default;

        for (int i = 0; i < _activeSubcellKeys.Count; i++)
        {
            NearSubcellKey k = _activeSubcellKeys[i];
            if (!_nearSubcells.TryGetValue(k, out NearSubcellSlot sub) || sub.State != ChunkResidencyState.Resident)
                continue;

            // Prioriza descarregar 4 m mais distante primeiro e depois 8 m mais distante
            float score = sub.LastSqrDistance + (k.Tier == 2 ? 100000f : 0f);
            if (score > maxSqr)
            {
                maxSqr = score;
                farthestIdx = i;
                farthestKey = k;
            }
        }

        if (farthestIdx < 0)
            return false;

        NearSubcellSlot evictSub = _nearSubcells[farthestKey];
        GrassIndirectRenderer.ChunkAllocationHandle h = evictSub.Handle;
        _renderer.ReleaseChunk(ref h);
        DecrementSubcellCounter(farthestKey.Tier);
        _nearSubcells.Remove(farthestKey);
        RemoveActiveSubcellKeyAt(farthestIdx);
        return true;
    }

    private bool TryEvictFarthestResidentBeyond(float drawDistanceSqr)
    {
        int farthestActiveListIdx = -1;
        int farthestSlotIdx = -1;
        float maxSqrDist = drawDistanceSqr;

        for (int i = 0; i < _activeSlotIndices.Count; i++)
        {
            int slotIdx = _activeSlotIndices[i];
            if (_gridSlots[slotIdx].State != ChunkResidencyState.Resident)
                continue;

            if (_gridSlots[slotIdx].LastSqrDistance > maxSqrDist)
            {
                maxSqrDist = _gridSlots[slotIdx].LastSqrDistance;
                farthestSlotIdx = slotIdx;
                farthestActiveListIdx = i;
            }
        }

        if (farthestSlotIdx < 0)
            return false;

        UnloadSlot(farthestSlotIdx);

        int last = _activeSlotIndices.Count - 1;
        _activeSlotIndices[farthestActiveListIdx] = _activeSlotIndices[last];
        _activeSlotIndices.RemoveAt(last);
        return true;
    }

    private void UnloadSlot(int slotIndex)
    {
        GrassIndirectRenderer.ChunkAllocationHandle handle = _gridSlots[slotIndex].Handle;
        if (handle.IsValid && _renderer != null)
        {
            _renderer.ReleaseChunk(ref handle);
        }

        _gridSlots[slotIndex].Handle = new GrassIndirectRenderer.ChunkAllocationHandle { BlockIndex = -1 };
        _gridSlots[slotIndex].State = ChunkResidencyState.Unloaded;
        _gridSlots[slotIndex].ResidentMaxMultiplier = 0f;
        _gridSlots[slotIndex].NeedsRefresh = false;
        _gridSlots[slotIndex].FirstDiscoveredTimestamp = 0L;
        ResidentChunkCount = Mathf.Max(0, ResidentChunkCount - 1);
    }

    private void RemoveActiveSubcellKeyAt(int index)
    {
        int last = _activeSubcellKeys.Count - 1;
        _activeSubcellKeys[index] = _activeSubcellKeys[last];
        _activeSubcellKeys.RemoveAt(last);
    }

    private void IncrementSubcellCounter(byte tier)
    {
        if (tier == 2) ActiveNearSubcell4mCount++;
        else ActiveNearSubcell8mCount++;
    }

    private void DecrementSubcellCounter(byte tier)
    {
        if (tier == 2) ActiveNearSubcell4mCount = Mathf.Max(0, ActiveNearSubcell4mCount - 1);
        else ActiveNearSubcell8mCount = Mathf.Max(0, ActiveNearSubcell8mCount - 1);
    }
}
