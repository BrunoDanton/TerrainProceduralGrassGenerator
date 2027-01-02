using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renderizador indireto baseado em Graphics.RenderMeshIndirect com suporte dinâmico a layouts
/// de 16 bytes (compacto com quantização por chunk) e 32 bytes (completo), geometria independente
/// por espécie e faixa de LOD (folhas principais + preenchimento de raiz + 5/3/1 triângulos com
/// deduplicação de meshes idênticas) e renderização com zero alocações recorrentes por frame.
/// </summary>
public class GrassIndirectRenderer : IDisposable
{
    public const string IndirectShaderName = "Grass/IndirectURP";
    public const int DefaultBlockInstanceCapacity = 262144;
    public const int DefaultMaxRetainedStagingInstances = 65536;
    public const int GeometryTierCount = 3; // 0 = 5 tri, 1 = 3 tri, 2 = 1 tri

    /// <summary>
    /// Sub-faixa contígua de instâncias de uma espécie específica dentro da alocação de um chunk.
    /// </summary>
    public struct SpeciesChunkSlice
    {
        public int SpeciesIndex;
        public int LocalStartOffset;
        public int InstanceCount;
        public int BladesPerInstance;
    }

    public struct ChunkAllocationHandle
    {
        public int BlockIndex;
        public int StartIndex;
        public int InstanceCount;
        public int ReservedCapacity;
        public int BladesPerInstance;
        public int TotalBladesInChunk;
        public int ReservedCommands;
        public int ResidentLodBand;
        public bool IsEnrichmentLayer;
        public Bounds WorldBounds;
        public GrassChunkQuantizationTransform QuantizationTransform;
        public SpeciesChunkSlice[] SpeciesSlices;
        public bool IsValid => BlockIndex >= 0 && InstanceCount > 0;
        public int SpeciesSliceCount => SpeciesSlices != null && SpeciesSlices.Length > 0 ? SpeciesSlices.Length : 1;
    }

    private struct FreeRange
    {
        public int Start;
        public int Length;
    }

    private struct PendingSliceDraw
    {
        public int HandleIndex;
        public int SliceIndex;
        public uint ChunkInteractorMask;
    }

    private struct RefMeshDedupeKey : IEquatable<RefMeshDedupeKey>
    {
        public int SpeciesIndex;
        public int GeometryTier;
        public int PrimaryBlades;
        public int FillBlades;
        public int NextPrimaryBlades;
        public int NextFillBlades;
        public int ShrinkStartDecimeters;
        public int ShrinkEndDecimeters;

        public bool Equals(RefMeshDedupeKey other)
        {
            return SpeciesIndex == other.SpeciesIndex &&
                   GeometryTier == other.GeometryTier &&
                   PrimaryBlades == other.PrimaryBlades &&
                   FillBlades == other.FillBlades &&
                   NextPrimaryBlades == other.NextPrimaryBlades &&
                   NextFillBlades == other.NextFillBlades &&
                   ShrinkStartDecimeters == other.ShrinkStartDecimeters &&
                   ShrinkEndDecimeters == other.ShrinkEndDecimeters;
        }

        public override bool Equals(object obj) => obj is RefMeshDedupeKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = SpeciesIndex;
                h = (h * 397) ^ GeometryTier;
                h = (h * 397) ^ PrimaryBlades;
                h = (h * 397) ^ FillBlades;
                h = (h * 397) ^ NextPrimaryBlades;
                h = (h * 397) ^ NextFillBlades;
                h = (h * 397) ^ ShrinkStartDecimeters;
                h = (h * 397) ^ ShrinkEndDecimeters;
                return h;
            }
        }
    }

    private sealed class GpuInstanceBlock
    {
        public GraphicsBuffer InstanceBuffer;
        public GraphicsBuffer CommandBuffer;
        public GraphicsBuffer ChunkTransformBuffer;
        public GraphicsBuffer ChunkInteractorMaskBuffer;
        public GraphicsBuffer.IndirectDrawIndexedArgs[] CommandStaging;
        public GrassChunkQuantizationTransform[] TransformStaging;
        public uint[] ChunkMaskStaging;

        // Buckets pré-alocados indexados por [(isEnrichment ? 1 : 0) * speciesCount * bandCount + speciesIndex * bandCount + lodBand] -> 0 alocações por frame
        public readonly List<PendingSliceDraw>[] BucketDraws;
        public readonly int[] BucketStartCmd;
        public readonly int[] BucketCmdCounts;
        public readonly uint[] BucketInteractorMasks;
        public readonly bool[] BucketHasTrail;
        public readonly MaterialPropertyBlock[] LodPropertyBlocks;
        public readonly MaterialPropertyBlock[] EnrichmentLodPropertyBlocks;
        public readonly MaterialPropertyBlock[] BucketPropertyBlocks;
        public readonly int BandCount;
        public readonly int SpeciesCount;

        public int Capacity;
        public int UsedInstances;
        public int ReservedChunkCount;
        public int ReservedCommandCount;
        public int CommandCount;
        public readonly List<FreeRange> FreeRanges = new List<FreeRange>(16);

        public bool IsReleased => InstanceBuffer == null;

        public GpuInstanceBlock(int speciesCount, int bandCount)
        {
            SpeciesCount = Mathf.Max(1, speciesCount);
            BandCount = Mathf.Clamp(bandCount, 1, GrassLodSettings.MaxSupportedBands);
            int bucketCount = SpeciesCount * BandCount * 2;
            BucketDraws = new List<PendingSliceDraw>[bucketCount];
            BucketStartCmd = new int[bucketCount];
            BucketCmdCounts = new int[bucketCount];
            BucketInteractorMasks = new uint[bucketCount];
            BucketHasTrail = new bool[bucketCount];
            LodPropertyBlocks = new MaterialPropertyBlock[BandCount];
            EnrichmentLodPropertyBlocks = new MaterialPropertyBlock[BandCount];
            BucketPropertyBlocks = new MaterialPropertyBlock[bucketCount];
            for (int i = 0; i < bucketCount; i++)
            {
                BucketDraws[i] = new List<PendingSliceDraw>(32);
                BucketPropertyBlocks[i] = new MaterialPropertyBlock();
            }
        }

        public void ReleaseGpuBuffersInPlace()
        {
            InstanceBuffer?.Release();
            InstanceBuffer = null;
            CommandBuffer?.Release();
            CommandBuffer = null;
            ChunkTransformBuffer?.Release();
            ChunkTransformBuffer = null;
            ChunkInteractorMaskBuffer?.Release();
            ChunkInteractorMaskBuffer = null;
            CommandStaging = null;
            TransformStaging = null;
            ChunkMaskStaging = null;
            Capacity = 0;
            UsedInstances = 0;
            ReservedChunkCount = 0;
            ReservedCommandCount = 0;
            CommandCount = 0;
            FreeRanges.Clear();
        }

        public long InstanceBufferBytes(int stride) => InstanceBuffer != null ? (long)Capacity * stride : 0L;
        public long CommandBufferBytes => CommandBuffer != null ? (long)CommandBuffer.count * GraphicsBuffer.IndirectDrawIndexedArgs.size : 0L;
        public long TransformBufferBytes => ChunkTransformBuffer != null ? (long)ChunkTransformBuffer.count * GrassChunkQuantizationTransform.StrideBytes : 0L;
    }

    private static readonly int _grassInstancesId = Shader.PropertyToID("_GrassInstances");
    private static readonly int _grassCompactInstancesId = Shader.PropertyToID("_GrassCompactInstances");
    private static readonly int _grassChunkTransformsId = Shader.PropertyToID("_GrassChunkTransforms");
    private static readonly int _grassChunkInteractorMasksId = Shader.PropertyToID("_GrassChunkInteractorMasks");
    private static readonly int _hasPerChunkInteractorMasksId = Shader.PropertyToID("_HasPerChunkInteractorMasks");
    private static readonly int _useCompactInstancesId = Shader.PropertyToID("_UseCompactInstances");
    private static readonly int _currentLodBandId = Shader.PropertyToID("_CurrentLodBand");
    private static readonly int _lodBandCountId = Shader.PropertyToID("_LodBandCount");
    private static readonly int _layerFadeRangeId = Shader.PropertyToID("_LayerFadeRange");
    private static readonly int _commandStartOffsetId = Shader.PropertyToID("_CommandStartOffset");
    private static readonly int _chunkInteractorMaskId = Shader.PropertyToID("_ChunkInteractorMask");

    private readonly List<GpuInstanceBlock> _blocks = new List<GpuInstanceBlock>(16);
    private readonly List<ChunkAllocationHandle> _residentHandles = new List<ChunkAllocationHandle>(256);
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private readonly List<SpeciesChunkSlice> _sliceScratch = new List<SpeciesChunkSlice>(GrassPaletteLutBuilder.MaxSupportedSpecies);
    private readonly List<Mesh> _uniqueOwnedRefMeshes = new List<Mesh>(32);

    // Meshes de referência por espécie × faixa de LOD (deduplicadas entre faixas idênticas)
    // e tabela auxiliar por espécie × nível geométrico (5/3/1 tri) para compatibilidade
    private Mesh[,] _speciesBandMeshes;
    private Mesh[,] _speciesTierMeshes;
    private int[] _speciesBladesPerClump;
    private int _speciesCount;
    private int _activeBandCount = GrassLodSettings.LegacyBandCount;
    private Material _indirectMaterial;
    private Material _indirectMaterialInteraction;
    private bool _ownsIndirectMaterial;

    private int _activeInteractorCount;
    private Vector4[] _activeInteractorPosRadius;
    private Vector4[] _activeInteractorShapeParams;
    private bool _hasActiveTrails;
    private Bounds _activeTrailWorldBounds;
    private GrassTrailMapSystem _trailMapSystem;
    private float _interactionLodMaxDistance = 110f;
    private const uint TrailOnlyChunkMaskFlag = 1u << 20;
    private const uint NoInteractionChunkMaskFlag = 1u << 21;
    public int LastInteractionAffectedChunkCount { get; private set; }
    public bool LastInteractionAffectedChunkCountValid { get; private set; }
    public int LastInteractionAffectedSliceCount { get; private set; }
    public int LastInteractionBucketCount { get; private set; }
    public int LastTotalActiveBucketCount { get; private set; }
    public float LastInteractionVegetationPercent { get; private set; }
    public float LastAverageInteractorsPerActiveBucket { get; private set; }

    private static int CountMaskBits(uint mask)
    {
        int c = 0;
        while (mask != 0u) { mask &= mask - 1u; c++; }
        return c;
    }

    public Material IndirectInteractionMaterial => _indirectMaterialInteraction;

    public void SetActiveInteractors(int count, Vector4[] posRadius, Vector4[] shapeParams)
    {
        _activeInteractorCount = Mathf.Clamp(count, 0, GrassInteractionManager.MaxGpuInteractors);
        _activeInteractorPosRadius = posRadius;
        _activeInteractorShapeParams = shapeParams;
    }

    public void SetTrailMapState(bool hasActiveTrails, Bounds activeTrailWorldBounds, GrassTrailMapSystem trailSystem = null, float interactionLodMaxDistance = 110f)
    {
        _hasActiveTrails = hasActiveTrails;
        _activeTrailWorldBounds = activeTrailWorldBounds;
        _trailMapSystem = trailSystem;
        _interactionLodMaxDistance = Mathf.Max(10f, interactionLodMaxDistance);
    }

    private GrassInstanceData[] _staging32;
    private GrassCompactInstanceData[] _staging16;

    private GrassInstanceLayoutInfo _layout;
    private int _blockCapacityInstances;
    private int _clumpBladeCount = 1;
    private float _scaleMin = 0.8f;
    private float _scaleMax = 1.3f;
    private long _maxPoolBudgetBytes;
    private long _operationalHeadroomBytes;
    private long _lodTransitionReserveBytes;
    private long _externalOverheadBytes;
    private bool _isDisposed;

    private GrassGpuCullingSystem _gpuCulling;
    public GrassGpuCullingSystem GpuCullingSystem => _gpuCulling;
    public bool LastFrameUsedGpuCulling { get; private set; }
    public bool LastFrameGpuCullingFallback { get; private set; }
    public int LastVisibleSliceCount { get; private set; }
    public int LastGpuTelemetryAgeFrames { get; private set; }

    public GrassInstanceLayoutInfo ActiveLayout => _layout;
    public Material IndirectMaterial => _indirectMaterial;
    public int SpeciesCount => _speciesCount;
    public int ActiveBandCount => _activeBandCount;
    public int UniqueReferenceMeshCount => _uniqueOwnedRefMeshes.Count;
    public Mesh ReferenceMesh => GetBandReferenceMesh(0, 0);
    public Mesh GetLodReferenceMesh(int geometryTier) => GetLodReferenceMesh(0, geometryTier);

    public Mesh GetLodReferenceMesh(int speciesIndex, int geometryTier)
    {
        if (_speciesTierMeshes == null || _speciesCount <= 0)
            return null;
        int s = Mathf.Clamp(speciesIndex, 0, _speciesCount - 1);
        int t = Mathf.Clamp(geometryTier, 0, GeometryTierCount - 1);
        return _speciesTierMeshes[s, t];
    }

    public Mesh GetBandReferenceMesh(int speciesIndex, int bandIndex)
    {
        if (_speciesBandMeshes == null || _speciesCount <= 0 || _activeBandCount <= 0)
            return null;
        int s = Mathf.Clamp(speciesIndex, 0, _speciesCount - 1);
        int b = Mathf.Clamp(bandIndex, 0, _activeBandCount - 1);
        return _speciesBandMeshes[s, b];
    }

    public int GetSpeciesBladesPerClump(int speciesIndex)
    {
        if (_speciesBladesPerClump == null || _speciesCount <= 0)
            return _clumpBladeCount;
        return _speciesBladesPerClump[Mathf.Clamp(speciesIndex, 0, _speciesCount - 1)];
    }

    public int BlockCount
    {
        get
        {
            int count = 0;
            for (int b = 0; b < _blocks.Count; b++)
            {
                if (_blocks[b] != null && !_blocks[b].IsReleased)
                    count++;
            }
            return count;
        }
    }

    public int MiddleEmptyBlockCount
    {
        get
        {
            int lastNonEmpty = -1;
            for (int b = _blocks.Count - 1; b >= 0; b--)
            {
                if (_blocks[b] != null && !_blocks[b].IsReleased && (_blocks[b].ReservedChunkCount > 0 || _blocks[b].UsedInstances > 0))
                {
                    lastNonEmpty = b;
                    break;
                }
            }
            int middleEmpty = 0;
            for (int b = 0; b < lastNonEmpty; b++)
            {
                if (_blocks[b] != null && !_blocks[b].IsReleased && _blocks[b].ReservedChunkCount == 0 && _blocks[b].UsedInstances == 0)
                    middleEmpty++;
            }
            return middleEmpty;
        }
    }

    public float PoolFragmentationRatio
    {
        get
        {
            long totalFree = 0L;
            long largestFreeSum = 0L;
            for (int b = 0; b < _blocks.Count; b++)
            {
                GpuInstanceBlock blk = _blocks[b];
                if (blk == null || blk.IsReleased || blk.FreeRanges.Count == 0)
                    continue;
                int blkLargest = 0;
                for (int r = 0; r < blk.FreeRanges.Count; r++)
                {
                    int len = blk.FreeRanges[r].Length;
                    totalFree += len;
                    if (len > blkLargest) blkLargest = len;
                }
                largestFreeSum += blkLargest;
            }
            if (totalFree <= 0L)
                return 0f;
            return Mathf.Clamp01(1f - (float)largestFreeSum / totalFree);
        }
    }

    public int ResidentChunkCount => _residentHandles.Count;
    public int LastSubmittedCommandCount { get; private set; }
    public int ClumpBladeCount => _clumpBladeCount;
    public long LodTransitionReserveBytes => _lodTransitionReserveBytes;
    public long TotalAllocatedInstanceBufferBytes { get; private set; }
    public long TotalUsedInstanceBufferBytes { get; private set; }
    public long TotalIndirectCommandBufferBytes { get; private set; }
    public long TotalChunkTransformTableBytes { get; private set; }
    public long CpuStagingBufferBytes =>
        (_staging32 != null ? (long)_staging32.Length * GrassInstanceData.StrideBytes : 0L) +
        (_staging16 != null ? (long)_staging16.Length * GrassCompactInstanceData.StrideBytes : 0L);
    public long ReferenceMeshBytes { get; private set; }
    public long ExternalOverheadBytes
    {
        get => _externalOverheadBytes;
        set => _externalOverheadBytes = Math.Max(0L, value);
    }

    public long EstimatedMetadataBytes
    {
        get
        {
            long bytes = (long)_residentHandles.Capacity * 96L;
            for (int b = 0; b < _blocks.Count; b++)
            {
                if (_blocks[b] == null) continue;
                if (_blocks[b].CommandStaging != null)
                    bytes += (long)_blocks[b].CommandStaging.Length * GraphicsBuffer.IndirectDrawIndexedArgs.size;
                if (_blocks[b].TransformStaging != null)
                    bytes += (long)_blocks[b].TransformStaging.Length * GrassChunkQuantizationTransform.StrideBytes;
            }
            return bytes;
        }
    }

    public long TotalTrackedBudgetBytes =>
        TotalAllocatedInstanceBufferBytes +
        TotalIndirectCommandBufferBytes +
        TotalChunkTransformTableBytes +
        CpuStagingBufferBytes +
        ReferenceMeshBytes +
        EstimatedMetadataBytes +
        _externalOverheadBytes;

    public int ResidentInstanceCount { get; private set; }
    public int ResidentBladesCount { get; private set; }
    public int LastDrawnInstanceCount { get; private set; }
    public int LastDrawnBladesCount { get; private set; }
    public long LastEstimatedDrawnTriangles { get; private set; }
    public int LastVisibleChunkCount { get; private set; }
    public int LastDrawCallCount { get; private set; }
    public bool BudgetExceeded { get; private set; }

    public static bool IsPlatformSupported()
    {
        return SystemInfo.supportsInstancing &&
               SystemInfo.supportsComputeShaders &&
               SystemInfo.graphicsShaderLevel >= 45;
    }

    /// <summary>
    /// Inicializa o renderizador indireto com geometria independente por espécie e por faixa de LOD,
    /// deduplicando meshes idênticas entre faixas e contabilizando seu custo exato.
    /// </summary>
    public bool Initialize(
        IReadOnlyList<BladeType> bladeTypes,
        Material customIndirectMaterial,
        long maxPoolBudgetBytes,
        int blockCapacityInstances = DefaultBlockInstanceCapacity,
        GrassInstanceFormat requestedFormat = GrassInstanceFormat.Full32Bytes,
        bool requiresPerInstanceBakedColor = false,
        GrassDistributionMode distributionMode = GrassDistributionMode.LegacyIndividual,
        float minScale = 0.8f,
        float maxScale = 1.3f,
        int variantSeed = 0,
        GrassLodSettings lodSettings = null)
    {
        ReleaseAllResources();

        if (!IsPlatformSupported() || bladeTypes == null || bladeTypes.Count == 0)
            return false;

        List<BladeType> validSpecies = new List<BladeType>(Mathf.Min(bladeTypes.Count, GrassPaletteLutBuilder.MaxSupportedSpecies));
        for (int i = 0; i < bladeTypes.Count && validSpecies.Count < GrassPaletteLutBuilder.MaxSupportedSpecies; i++)
        {
            if (bladeTypes[i] != null)
                validSpecies.Add(bladeTypes[i]);
        }

        if (validSpecies.Count == 0)
            return false;

        GrassLodSettings effectiveLod = lodSettings ?? new GrassLodSettings();
        _speciesCount = validSpecies.Count;
        _activeBandCount = Mathf.Clamp(effectiveLod.ActiveBandCount, 1, GrassLodSettings.MaxSupportedBands);
        _speciesBandMeshes = new Mesh[_speciesCount, _activeBandCount];
        _speciesTierMeshes = new Mesh[_speciesCount, GeometryTierCount];
        _speciesBladesPerClump = new int[_speciesCount];

        _layout = GrassInstanceLayoutInfo.Create(requestedFormat, requiresPerInstanceBakedColor);
        _scaleMin = Mathf.Max(0.05f, minScale);
        _scaleMax = Mathf.Max(_scaleMin + 0.01f, maxScale);

        _maxPoolBudgetBytes = Math.Max(1024L * 1024L, maxPoolBudgetBytes);
        _lodTransitionReserveBytes = Math.Min(4L * 1024L * 1024L, _maxPoolBudgetBytes / 16L);
        _operationalHeadroomBytes = Math.Max(Math.Min(256L * 1024L, _maxPoolBudgetBytes / 32L), _lodTransitionReserveBytes);

        int maxBlockByBudget = (int)Math.Max(4096L, (_maxPoolBudgetBytes - _operationalHeadroomBytes) / _layout.StrideBytes);
        _blockCapacityInstances = Mathf.Clamp(blockCapacityInstances, 4096, maxBlockByBudget);

        Dictionary<RefMeshDedupeKey, Mesh> meshCache = new Dictionary<RefMeshDedupeKey, Mesh>(32);
        long refBytes = 0L;

        for (int s = 0; s < _speciesCount; s++)
        {
            BladeType sp = validSpecies[s];
            int basePrimaryBlades = distributionMode == GrassDistributionMode.Clumps
                ? Mathf.Clamp(sp.ClumpSettings.BladesPerClump, 1, 16)
                : 1;
            bool fillEnabled = distributionMode == GrassDistributionMode.Clumps && sp.ClumpSettings.RootFill.Enabled;
            int maxFillBlades = fillEnabled ? sp.ClumpSettings.RootFill.MaxFillBlades : 0;

            _speciesBladesPerClump[s] = basePrimaryBlades;

            // 1. Constrói e deduplica meshes por faixa de LOD (principais + preenchimento + encolhimento na fronteira)
            for (int b = 0; b < _activeBandCount; b++)
            {
                GrassLodBand band = effectiveLod.GetBand(b);
                int primaryCount = distributionMode == GrassDistributionMode.Clumps
                    ? band.ResolvePrimaryBladeCount(basePrimaryBlades)
                    : 1;
                int fillCount = band.ResolveFillBladeCount(maxFillBlades, fillEnabled);
                int geomTier = band.GeometryTier;

                int nextPrimary = primaryCount;
                int nextFill = fillCount;
                float shrinkStart = 99999f;
                float shrinkEnd = 99999f;

                if (b + 1 < _activeBandCount)
                {
                    GrassLodBand nextBand = effectiveLod.GetBand(b + 1);
                    nextPrimary = distributionMode == GrassDistributionMode.Clumps
                        ? nextBand.ResolvePrimaryBladeCount(basePrimaryBlades)
                        : 1;
                    nextFill = nextBand.ResolveFillBladeCount(maxFillBlades, fillEnabled);

                    if (nextPrimary < primaryCount || nextFill < fillCount)
                    {
                        effectiveLod.GetOutgoingTransitionWindow(b, out shrinkStart, out shrinkEnd);
                    }
                }

                RefMeshDedupeKey key = new RefMeshDedupeKey
                {
                    SpeciesIndex = s,
                    GeometryTier = geomTier,
                    PrimaryBlades = primaryCount,
                    FillBlades = fillCount,
                    NextPrimaryBlades = nextPrimary < primaryCount ? nextPrimary : -1,
                    NextFillBlades = nextFill < fillCount ? nextFill : -1,
                    ShrinkStartDecimeters = shrinkStart < 90000f ? Mathf.RoundToInt(shrinkStart * 10f) : 0,
                    ShrinkEndDecimeters = shrinkEnd < 90000f ? Mathf.RoundToInt(shrinkEnd * 10f) : 0
                };

                if (!meshCache.TryGetValue(key, out Mesh m))
                {
                    m = GrassMeshBuilder.BuildSharedLodReferenceMesh(
                        sp,
                        geometryTier: geomTier,
                        clumpBladeCount: primaryCount,
                        variantSeed: variantSeed + s * 31,
                        meshName: $"GrassRefMesh_S{s}_{sp.Name}_P{primaryCount}_F{fillCount}_T{geomTier}",
                        fillBladeCount: fillCount,
                        nextBandPrimaryCount: key.NextPrimaryBlades,
                        nextBandFillCount: key.NextFillBlades,
                        shrinkStartDist: shrinkStart,
                        shrinkEndDist: shrinkEnd
                    );
                    meshCache[key] = m;
                    _uniqueOwnedRefMeshes.Add(m);
                    refBytes += (long)m.vertexCount * 80L + (long)m.GetIndexCount(0) * 2L;
                }

                _speciesBandMeshes[s, b] = m;
                if (_speciesTierMeshes[s, geomTier] == null)
                    _speciesTierMeshes[s, geomTier] = m;
            }

            // Garante preenchimento da tabela auxiliar de 3 tiers para testes/acessores legados
            for (int tier = 0; tier < GeometryTierCount; tier++)
            {
                if (_speciesTierMeshes[s, tier] != null)
                    continue;

                RefMeshDedupeKey fallbackKey = new RefMeshDedupeKey
                {
                    SpeciesIndex = s,
                    GeometryTier = tier,
                    PrimaryBlades = basePrimaryBlades,
                    FillBlades = 0,
                    NextPrimaryBlades = -1,
                    NextFillBlades = -1,
                    ShrinkStartDecimeters = 0,
                    ShrinkEndDecimeters = 0
                };

                if (!meshCache.TryGetValue(fallbackKey, out Mesh m))
                {
                    m = GrassMeshBuilder.BuildSharedLodReferenceMesh(
                        sp,
                        geometryTier: tier,
                        clumpBladeCount: basePrimaryBlades,
                        variantSeed: variantSeed + s * 31,
                        meshName: $"GrassRefMesh_S{s}_{sp.Name}_P{basePrimaryBlades}_T{tier}"
                    );
                    meshCache[fallbackKey] = m;
                    _uniqueOwnedRefMeshes.Add(m);
                    refBytes += (long)m.vertexCount * 80L + (long)m.GetIndexCount(0) * 2L;
                }

                _speciesTierMeshes[s, tier] = m;
            }
        }

        _clumpBladeCount = _speciesBladesPerClump[0];
        ReferenceMeshBytes = refBytes;

        if (!SetupMaterial(customIndirectMaterial))
            return false;

        int initStaging = Mathf.Min(16384, _blockCapacityInstances);
        if (_layout.IsCompact16)
            _staging16 = new GrassCompactInstanceData[initStaging];
        else
            _staging32 = new GrassInstanceData[initStaging];

        _isDisposed = false;
        BudgetExceeded = false;
        return true;
    }

    /// <summary>
    /// Sobrecarga de compatibilidade para inicialização com uma única espécie primária.
    /// </summary>
    public bool Initialize(
        BladeType primaryBladeType,
        Material customIndirectMaterial,
        long maxPoolBudgetBytes,
        int blockCapacityInstances = DefaultBlockInstanceCapacity,
        GrassInstanceFormat requestedFormat = GrassInstanceFormat.Full32Bytes,
        bool requiresPerInstanceBakedColor = false,
        int clumpBladeCount = 1,
        float minScale = 0.8f,
        float maxScale = 1.3f,
        int variantSeed = 0)
    {
        if (primaryBladeType == null)
            return false;

        int savedBlades = primaryBladeType.ClumpSettings.BladesPerClump;
        GrassDistributionMode mode = clumpBladeCount > 1 ? GrassDistributionMode.Clumps : GrassDistributionMode.LegacyIndividual;
        if (clumpBladeCount > 1)
            primaryBladeType.ClumpSettings.BladesPerClump = Mathf.Clamp(clumpBladeCount, 1, 16);

        try
        {
            return Initialize(
                new[] { primaryBladeType },
                customIndirectMaterial,
                maxPoolBudgetBytes,
                blockCapacityInstances,
                requestedFormat,
                requiresPerInstanceBakedColor,
                mode,
                minScale,
                maxScale,
                variantSeed,
                lodSettings: null
            );
        }
        finally
        {
            primaryBladeType.ClumpSettings.BladesPerClump = savedBlades;
        }
    }

    private bool SetupMaterial(Material customIndirectMaterial)
    {
        if (customIndirectMaterial != null)
        {
            _indirectMaterial = new Material(customIndirectMaterial) { hideFlags = HideFlags.HideAndDontSave };
            _ownsIndirectMaterial = true;
        }
        else
        {
            Shader shader = Shader.Find(IndirectShaderName);
            if (shader == null)
            {
                Debug.LogError($"GrassIndirectRenderer: Shader '{IndirectShaderName}' não encontrado.");
                ReleaseAllResources();
                return false;
            }

            _indirectMaterial = new Material(shader)
            {
                name = "M_GrassIndirect_Runtime",
                hideFlags = HideFlags.HideAndDontSave
            };
            _ownsIndirectMaterial = true;
        }

        _indirectMaterial.SetFloat(_useCompactInstancesId, _layout.IsCompact16 ? 1f : 0f);
        _indirectMaterial.SetFloat(_lodBandCountId, _activeBandCount);
        if (_layout.IsCompact16)
            _indirectMaterial.EnableKeyword("_GRASS_COMPACT_INSTANCES");
        else
            _indirectMaterial.DisableKeyword("_GRASS_COMPACT_INSTANCES");
        _indirectMaterial.DisableKeyword("_GRASS_INTERACTION_ON");

        _indirectMaterialInteraction = new Material(_indirectMaterial) { hideFlags = HideFlags.HideAndDontSave };
        _indirectMaterialInteraction.EnableKeyword("_GRASS_INTERACTION_ON");
        return true;
    }

    /// <summary>
    /// Calcula as fatias contíguas por espécie a partir de um lote já ordenado por (BladeTypeIndex, LodPriority01).
    /// </summary>
    public SpeciesChunkSlice[] BuildSpeciesSlicesFromSortedBatch(List<GrassBladeSample> sortedSamples, int count, out int totalBlades)
    {
        totalBlades = 0;
        if (sortedSamples == null || count <= 0)
            return null;

        int safeCount = Mathf.Min(count, sortedSamples.Count);
        _sliceScratch.Clear();

        int idx = 0;
        while (idx < safeCount)
        {
            int sp = Mathf.Clamp(sortedSamples[idx].BladeTypeIndex, 0, Mathf.Max(0, _speciesCount - 1));
            int start = idx;
            while (idx < safeCount && Mathf.Clamp(sortedSamples[idx].BladeTypeIndex, 0, Mathf.Max(0, _speciesCount - 1)) == sp)
            {
                idx++;
            }

            int sliceCount = idx - start;
            int bpi = GetSpeciesBladesPerClump(sp);
            totalBlades += sliceCount * bpi;

            _sliceScratch.Add(new SpeciesChunkSlice
            {
                SpeciesIndex = sp,
                LocalStartOffset = start,
                InstanceCount = sliceCount,
                BladesPerInstance = bpi
            });
        }

        SpeciesChunkSlice[] result = new SpeciesChunkSlice[_sliceScratch.Count];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = _sliceScratch[i];
        }
        return result;
    }

    public bool CanFitInstances(int instanceCount, int requiredCommands = 1, bool allowLodTransitionHeadroom = false)
    {
        if (instanceCount <= 0)
            return true;

        int safeCmds = Mathf.Max(1, requiredCommands);
        long effectiveCap = allowLodTransitionHeadroom
            ? _maxPoolBudgetBytes
            : Math.Max(0L, _maxPoolBudgetBytes - _operationalHeadroomBytes);
        long extraStagingBytes = ComputeAdditionalStagingBytes(Mathf.Min(instanceCount, DefaultMaxRetainedStagingInstances));

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock blk = _blocks[b];
            if (blk == null || blk.IsReleased)
                continue;
            if (FindFreeRangeIndex(blk, instanceCount) >= 0)
            {
                long extraCmdBytes = ComputeAdditionalCommandBytes(blk, blk.ReservedCommandCount + safeCmds);
                if (TotalTrackedBudgetBytes + extraStagingBytes + extraCmdBytes <= effectiveCap)
                    return true;
            }
        }

        long initialBlockAuxBytes = 64L * (GraphicsBuffer.IndirectDrawIndexedArgs.size + _layout.ChunkTransformStrideBytes) * 2L;
        long remainingGlobal = effectiveCap - (TotalTrackedBudgetBytes + extraStagingBytes + initialBlockAuxBytes);
        long minNeededBytes = (long)instanceCount * _layout.StrideBytes;
        return remainingGlobal >= minNeededBytes;
    }

    public bool TryReserveChunkSlot(
        int totalInstanceCount,
        Bounds worldBounds,
        Vector3 terrainWorldOrigin,
        out ChunkAllocationHandle handle,
        int residentLodBand = 0,
        SpeciesChunkSlice[] speciesSlices = null,
        int totalBladesOverride = 0,
        bool allowLodTransitionHeadroom = false,
        bool isEnrichmentLayer = false)
    {
        handle = new ChunkAllocationHandle { BlockIndex = -1 };

        if (_speciesBandMeshes == null || _speciesCount <= 0 || _indirectMaterial == null || totalInstanceCount <= 0)
            return false;

        int requiredCmds = speciesSlices != null && speciesSlices.Length > 0 ? speciesSlices.Length : 1;

        if (!TryAcquireSlot(totalInstanceCount, requiredCmds, allowLodTransitionHeadroom, out int blockIndex, out int startIndex))
        {
            BudgetExceeded = true;
            return false;
        }

        GrassChunkQuantizationTransform xf = GrassChunkQuantizationTransform.FromWorldBounds(
            worldBounds, terrainWorldOrigin, _scaleMin, _scaleMax);

        int totalBlades = totalBladesOverride > 0
            ? totalBladesOverride
            : totalInstanceCount * _clumpBladeCount;

        handle = new ChunkAllocationHandle
        {
            BlockIndex = blockIndex,
            StartIndex = startIndex,
            InstanceCount = totalInstanceCount,
            ReservedCapacity = totalInstanceCount,
            BladesPerInstance = _clumpBladeCount,
            TotalBladesInChunk = totalBlades,
            ReservedCommands = requiredCmds,
            ResidentLodBand = Mathf.Clamp(residentLodBand, 0, Mathf.Max(0, _activeBandCount - 1)),
            IsEnrichmentLayer = isEnrichmentLayer,
            WorldBounds = worldBounds,
            QuantizationTransform = xf,
            SpeciesSlices = speciesSlices
        };
        return true;
    }

    public bool TryReserveChunkSlot(int totalInstanceCount, Bounds worldBounds, out ChunkAllocationHandle handle)
    {
        return TryReserveChunkSlot(totalInstanceCount, worldBounds, Vector3.zero, out handle, 0);
    }

    public int UploadChunkSlice(
        in ChunkAllocationHandle handle,
        List<GrassBladeSample> samples,
        int sourceOffset,
        int count,
        Vector3 terrainWorldOrigin,
        float terrainNormalBlend,
        bool hasBakedTerrainColor,
        System.Diagnostics.Stopwatch budgetTimer = null,
        double maxTotalMs = 0d,
        Action<double, double> onTimingAccumulated = null)
    {
        if (!handle.IsValid || samples == null || count <= 0)
            return 0;

        EnsureStagingCapacity(count);
        int stagingLen = _layout.IsCompact16 ? _staging16.Length : _staging32.Length;
        int maxCopy = Mathf.Min(count, stagingLen);
        int batchLimit = budgetTimer != null && maxTotalMs > 0d ? Mathf.Min(maxCopy, 2048) : maxCopy;
        GpuInstanceBlock block = _blocks[handle.BlockIndex];

        int uploaded = 0;
        while (uploaded < count)
        {
            if (uploaded > 0 && budgetTimer != null && maxTotalMs > 0d && budgetTimer.Elapsed.TotalMilliseconds >= maxTotalMs)
                break;

            int slice = Mathf.Min(batchLimit, count - uploaded);
            double t0 = budgetTimer != null ? budgetTimer.Elapsed.TotalMilliseconds : 0d;

            if (_layout.IsCompact16)
            {
                for (int i = 0; i < slice; i++)
                {
                    GrassBladeSample s = samples[sourceOffset + uploaded + i];
                    _staging16[i] = GrassCompactInstanceData.Pack(s, terrainWorldOrigin, in handle.QuantizationTransform, terrainNormalBlend);
                }
                double t1 = budgetTimer != null ? budgetTimer.Elapsed.TotalMilliseconds : 0d;
                block.InstanceBuffer.SetData(_staging16, 0, handle.StartIndex + sourceOffset + uploaded, slice);
                double t2 = budgetTimer != null ? budgetTimer.Elapsed.TotalMilliseconds : 0d;
                onTimingAccumulated?.Invoke(t1 - t0, t2 - t1);
            }
            else
            {
                for (int i = 0; i < slice; i++)
                {
                    GrassBladeSample s = samples[sourceOffset + uploaded + i];
                    _staging32[i] = GrassInstanceData.Pack(s, terrainWorldOrigin, terrainNormalBlend, hasBakedTerrainColor);
                }
                double t1 = budgetTimer != null ? budgetTimer.Elapsed.TotalMilliseconds : 0d;
                block.InstanceBuffer.SetData(_staging32, 0, handle.StartIndex + sourceOffset + uploaded, slice);
                double t2 = budgetTimer != null ? budgetTimer.Elapsed.TotalMilliseconds : 0d;
                onTimingAccumulated?.Invoke(t1 - t0, t2 - t1);
            }

            uploaded += slice;
        }

        return uploaded;
    }

    public void CommitReservedChunk(in ChunkAllocationHandle handle)
    {
        if (!handle.IsValid || handle.BlockIndex < 0 || handle.BlockIndex >= _blocks.Count)
            return;

        GpuInstanceBlock block = _blocks[handle.BlockIndex];
        block.UsedInstances += handle.InstanceCount;
        _residentHandles.Add(handle);
        _gpuCulling?.MarkAllBlocksDirty();
        ResidentInstanceCount += handle.InstanceCount;
        int chunkBlades = handle.TotalBladesInChunk > 0
            ? handle.TotalBladesInChunk
            : handle.InstanceCount * Mathf.Max(1, handle.BladesPerInstance);
        ResidentBladesCount += chunkBlades;
        TotalUsedInstanceBufferBytes = (long)ResidentInstanceCount * _layout.StrideBytes;
    }

    public void CancelReservedChunk(ref ChunkAllocationHandle handle)
    {
        if (!handle.IsValid || handle.BlockIndex < 0 || handle.BlockIndex >= _blocks.Count)
            return;

        GpuInstanceBlock block = _blocks[handle.BlockIndex];
        ReturnRangeToBlock(block, handle.StartIndex, handle.ReservedCapacity);
        block.ReservedChunkCount = Mathf.Max(0, block.ReservedChunkCount - 1);
        block.ReservedCommandCount = Mathf.Max(0, block.ReservedCommandCount - Mathf.Max(1, handle.ReservedCommands));
        handle = new ChunkAllocationHandle { BlockIndex = -1 };
    }

    public bool TryAllocateAndUploadChunk(
        List<GrassBladeSample> samples,
        Bounds worldBounds,
        Vector3 terrainWorldOrigin,
        float terrainNormalBlend,
        bool hasBakedTerrainColor,
        out ChunkAllocationHandle handle,
        int residentLodBand = 0)
    {
        handle = new ChunkAllocationHandle { BlockIndex = -1 };
        if (samples == null || samples.Count == 0)
            return false;

        if (_speciesCount > 1)
        {
            GrassDistributionSampler.SortSamplesBySpeciesAndLodPriority(samples);
        }

        SpeciesChunkSlice[] slices = BuildSpeciesSlicesFromSortedBatch(samples, samples.Count, out int totalBlades);

        if (!TryReserveChunkSlot(
            samples.Count,
            worldBounds,
            terrainWorldOrigin,
            out handle,
            residentLodBand,
            speciesSlices: slices,
            totalBladesOverride: totalBlades))
        {
            return false;
        }

        UploadChunkSlice(in handle, samples, 0, samples.Count, terrainWorldOrigin, terrainNormalBlend, hasBakedTerrainColor);
        CommitReservedChunk(in handle);
        return true;
    }

    public void ReleaseChunk(ref ChunkAllocationHandle handle)
    {
        if (!handle.IsValid || handle.BlockIndex < 0 || handle.BlockIndex >= _blocks.Count)
            return;

        GpuInstanceBlock block = _blocks[handle.BlockIndex];
        ReturnRangeToBlock(block, handle.StartIndex, handle.ReservedCapacity);
        block.UsedInstances = Mathf.Max(0, block.UsedInstances - handle.InstanceCount);
        block.ReservedChunkCount = Mathf.Max(0, block.ReservedChunkCount - 1);
        block.ReservedCommandCount = Mathf.Max(0, block.ReservedCommandCount - Mathf.Max(1, handle.ReservedCommands));

        ResidentInstanceCount = Mathf.Max(0, ResidentInstanceCount - handle.InstanceCount);
        int chunkBlades = handle.TotalBladesInChunk > 0
            ? handle.TotalBladesInChunk
            : handle.InstanceCount * Mathf.Max(1, handle.BladesPerInstance);
        ResidentBladesCount = Mathf.Max(0, ResidentBladesCount - chunkBlades);
        TotalUsedInstanceBufferBytes = (long)ResidentInstanceCount * _layout.StrideBytes;

        for (int i = _residentHandles.Count - 1; i >= 0; i--)
        {
            ChunkAllocationHandle h = _residentHandles[i];
            if (h.BlockIndex == handle.BlockIndex && h.StartIndex == handle.StartIndex && h.InstanceCount == handle.InstanceCount)
            {
                int lastIdx = _residentHandles.Count - 1;
                _residentHandles[i] = _residentHandles[lastIdx];
                _residentHandles.RemoveAt(lastIdx);
                _gpuCulling?.MarkAllBlocksDirty();
                break;
            }
        }

        handle = new ChunkAllocationHandle { BlockIndex = -1 };
    }

    /// <summary>
    /// Libera blocos vazios excedentes (incluindo blocos vazios intermediários sem invalidar índices de blocos ativos).
    /// Mantém até maxRetainedEmptyBlocks blocos vazios prontos para reutilização rápida.
    /// </summary>
    public int TrimTrailingEmptyBlocks(int maxRetainedEmptyBlocks = 1)
    {
        int emptyAllocated = 0;
        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock blk = _blocks[b];
            if (blk != null && !blk.IsReleased && blk.ReservedChunkCount == 0 && blk.UsedInstances == 0)
                emptyAllocated++;
        }

        int released = 0;
        // 1. Libera primeiro blocos vazios intermediários ou finais excedentes sem mover BlockIndex dos demais
        for (int b = _blocks.Count - 1; b >= 0 && emptyAllocated > maxRetainedEmptyBlocks; b--)
        {
            GpuInstanceBlock blk = _blocks[b];
            if (blk == null || blk.IsReleased || blk.ReservedChunkCount > 0 || blk.UsedInstances > 0)
                continue;

            TotalAllocatedInstanceBufferBytes -= blk.InstanceBufferBytes(_layout.StrideBytes);
            blk.ReleaseGpuBuffersInPlace();
            emptyAllocated--;
            released++;
        }

        // 2. Encolhe slots já liberados apenas na cauda da lista (nenhum handle aponta para eles)
        while (_blocks.Count > 0 && (_blocks[_blocks.Count - 1] == null || _blocks[_blocks.Count - 1].IsReleased))
        {
            _blocks.RemoveAt(_blocks.Count - 1);
        }

        if (released > 0)
        {
            RecalculateAuxBufferBytes();
        }
        return released;
    }

    /// <summary>
    /// Compactação defensiva sob pressão de memória: libera todos os blocos vazios intermediários/finais
    /// sem tocar dados em uso por comandos ativos.
    /// </summary>
    public int TryReclaimEmptyBlocksUnderPressure()
    {
        return TrimTrailingEmptyBlocks(maxRetainedEmptyBlocks: 0);
    }

    public void TrimCpuStagingBuffer(int maxRetainedInstances = DefaultMaxRetainedStagingInstances)
    {
        if (_staging32 != null && _staging32.Length > maxRetainedInstances)
            _staging32 = new GrassInstanceData[maxRetainedInstances];
        if (_staging16 != null && _staging16.Length > maxRetainedInstances)
            _staging16 = new GrassCompactInstanceData[maxRetainedInstances];
    }

    public void RenderVisibleChunks(
        Camera targetCamera,
        bool useDistanceCulling,
        float maxRenderDistance,
        bool useFrustumCulling,
        float frustumPadding,
        Bounds worldRenderBounds,
        ref GrassCullingStats cullingStats,
        GrassLodSettings lodSettings = null,
        bool useDynamicDensityPrefixLod = false,
        GrassDistanceMetric distanceMetric = GrassDistanceMetric.Distance3D,
        bool useGpuComputeCulling = false,
        bool useGpuTerrainOcclusion = false,
        Terrain occlusionTerrain = null)
    {
        LastDrawnInstanceCount = 0;
        LastDrawnBladesCount = 0;
        LastEstimatedDrawnTriangles = 0L;
        LastVisibleChunkCount = 0;
        LastInteractionAffectedChunkCount = 0;
        LastInteractionAffectedChunkCountValid = true;
        LastInteractionAffectedSliceCount = 0;
        LastInteractionBucketCount = 0;
        LastTotalActiveBucketCount = 0;
        LastInteractionVegetationPercent = 0f;
        LastAverageInteractorsPerActiveBucket = 0f;
        LastVisibleSliceCount = 0;
        LastDrawCallCount = 0;
        LastSubmittedCommandCount = 0;
        LastFrameUsedGpuCulling = false;
        LastFrameGpuCullingFallback = false;
        LastGpuTelemetryAgeFrames = 0;

        if (_speciesBandMeshes == null || _speciesCount <= 0 || _indirectMaterial == null || _residentHandles.Count == 0 || _blocks.Count == 0)
            return;

        if (useGpuComputeCulling)
        {
            if (_gpuCulling == null)
                _gpuCulling = new GrassGpuCullingSystem();
            if (!_gpuCulling.IsReady)
                _gpuCulling.TryInitialize();

            if (_gpuCulling.IsReady)
            {
                if (useGpuTerrainOcclusion && occlusionTerrain != null)
                    _gpuCulling.UpdateTerrainOcclusionHeightmap(occlusionTerrain);

                RenderVisibleChunksGpuCompute(
                    targetCamera, useDistanceCulling, maxRenderDistance, useFrustumCulling, frustumPadding,
                    worldRenderBounds, ref cullingStats, lodSettings, useDynamicDensityPrefixLod,
                    distanceMetric, useGpuTerrainOcclusion);
                return;
            }

            _gpuCulling.BeginFrame(fallbackActive: true);
            LastFrameGpuCullingFallback = true;
        }

        int bandCount = _activeBandCount;
        int layerStride = _speciesCount * bandCount;
        int bucketCount = layerStride * 2;

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock blk = _blocks[b];
            if (blk == null || blk.IsReleased)
                continue;
            blk.CommandCount = 0;
            int lim = Mathf.Min(bucketCount, blk.BucketDraws.Length);
            for (int k = 0; k < lim; k++)
            {
                blk.BucketDraws[k].Clear();
                blk.BucketStartCmd[k] = 0;
                blk.BucketCmdCounts[k] = 0;
                blk.BucketInteractorMasks[k] = 0u;
                blk.BucketHasTrail[k] = false;
            }
        }

        bool applyCulling = targetCamera != null && (useDistanceCulling || useFrustumCulling);
        bool useLod = lodSettings != null && lodSettings.Enabled && targetCamera != null;
        Vector3 cameraPos = targetCamera != null ? targetCamera.transform.position : Vector3.zero;
        float maxDistSqr = Mathf.Max(0f, maxRenderDistance) * Mathf.Max(0f, maxRenderDistance);
        float padExpand = Mathf.Max(0f, frustumPadding) * 2f;

        if (applyCulling && useFrustumCulling)
        {
            GeometryUtility.CalculateFrustumPlanes(targetCamera, _frustumPlanes);
        }

        int distanceCulled = 0;
        int frustumCulled = 0;
        float nearestSqr = float.MaxValue;
        float farthestVisSqr = 0f;

        // 1. Seleciona chunks/subcélulas visíveis e agrupa em buckets [camada(base/extra) × espécie × faixa de LOD] (0 alocações)
        for (int i = 0; i < _residentHandles.Count; i++)
        {
            ChunkAllocationHandle h = _residentHandles[i];
            if (!h.IsValid || h.BlockIndex >= _blocks.Count || _blocks[h.BlockIndex] == null || _blocks[h.BlockIndex].IsReleased)
                continue;

            float sqrDist = targetCamera != null
                ? GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in h.WorldBounds, cameraPos, distanceMetric)
                : 0f;
            if (sqrDist < nearestSqr) nearestSqr = sqrDist;

            bool isVisible = true;
            if (applyCulling)
            {
                if (useDistanceCulling && sqrDist > maxDistSqr)
                {
                    isVisible = false;
                    distanceCulled++;
                }
                else if (useFrustumCulling)
                {
                    Bounds padded = h.WorldBounds;
                    if (padExpand > 0f) padded.Expand(padExpand);
                    if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, padded))
                    {
                        isVisible = false;
                        frustumCulled++;
                    }
                }
            }

            if (!isVisible)
                continue;

            int lodBand = Mathf.Clamp(h.ResidentLodBand, 0, bandCount - 1);
            if (useLod && !h.IsEnrichmentLayer)
            {
                float dist = Mathf.Sqrt(sqrDist);
                lodBand = Mathf.Clamp(lodSettings.EvaluateBandIndexConservative(dist, h.ResidentLodBand), 0, bandCount - 1);
                if (lodBand != h.ResidentLodBand)
                {
                    h.ResidentLodBand = lodBand;
                    _residentHandles[i] = h;
                }
            }

            int layerOffset = h.IsEnrichmentLayer ? layerStride : 0;
            GpuInstanceBlock blk = _blocks[h.BlockIndex];
            float interMaxDistSqr = _interactionLodMaxDistance * _interactionLodMaxDistance;
            bool withinInterLod = sqrDist <= interMaxDistSqr;
            uint chunkInterMask = (withinInterLod && _activeInteractorCount > 0)
                ? GrassInteractionManager.ComputeChunkInteractorMask(h.WorldBounds, _activeInteractorCount, _activeInteractorPosRadius, _activeInteractorShapeParams)
                : 0u;
            bool chunkHasTrail = withinInterLod && _hasActiveTrails &&
                (_trailMapSystem != null
                    ? _trailMapSystem.IntersectsAnyActiveTile(in h.WorldBounds)
                    : h.WorldBounds.Intersects(_activeTrailWorldBounds));
            uint resolvedChunkMask = chunkInterMask != 0u
                ? chunkInterMask
                : (chunkHasTrail ? TrailOnlyChunkMaskFlag : NoInteractionChunkMaskFlag);
            if (chunkInterMask != 0u || chunkHasTrail)
                LastInteractionAffectedChunkCount++;

            if (h.SpeciesSlices != null && h.SpeciesSlices.Length > 0)
            {
                for (int s = 0; s < h.SpeciesSlices.Length; s++)
                {
                    int spIdx = Mathf.Clamp(h.SpeciesSlices[s].SpeciesIndex, 0, _speciesCount - 1);
                    int bIdx = layerOffset + spIdx * bandCount + lodBand;
                    blk.BucketDraws[bIdx].Add(new PendingSliceDraw
                    {
                        HandleIndex = i,
                        SliceIndex = s,
                        ChunkInteractorMask = resolvedChunkMask
                    });
                    blk.BucketInteractorMasks[bIdx] |= chunkInterMask;
                    if (chunkHasTrail) blk.BucketHasTrail[bIdx] = true;
                    if (chunkInterMask != 0u || chunkHasTrail)
                        LastInteractionAffectedSliceCount++;
                }
            }
            else
            {
                int bIdx = layerOffset + lodBand;
                blk.BucketDraws[bIdx].Add(new PendingSliceDraw
                {
                    HandleIndex = i,
                    SliceIndex = -1,
                    ChunkInteractorMask = resolvedChunkMask
                });
                blk.BucketInteractorMasks[bIdx] |= chunkInterMask;
                if (chunkHasTrail) blk.BucketHasTrail[bIdx] = true;
                if (chunkInterMask != 0u || chunkHasTrail)
                    LastInteractionAffectedSliceCount++;
            }

            LastVisibleChunkCount++;
            if (sqrDist > farthestVisSqr) farthestVisSqr = sqrDist;
        }

        int interactionDrawnInstances = 0;
        int interactionBuckets = 0;
        int totalActiveBuckets = 0;
        int sumMaskBits = 0;

        // 2. Empacota comandos por bloco agrupados por (camada, espécie, faixa de LOD) sem alocações GC e submete RenderMeshIndirect
        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock block = _blocks[b];
            if (block == null || block.IsReleased)
                continue;

            int totalCommandsInBlock = 0;
            int lim = Mathf.Min(bucketCount, block.BucketDraws.Length);
            for (int k = 0; k < lim; k++)
                totalCommandsInBlock += block.BucketDraws[k].Count;

            if (totalCommandsInBlock == 0)
                continue;

            if (!TryEnsureCommandCapacity(block, totalCommandsInBlock, enforceOperationalHeadroom: false))
                continue;

            // Atualiza janelas de transição por tufo nas camadas de enriquecimento (sem alocações)
            if (lodSettings != null)
            {
                for (int l = 0; l < block.BandCount; l++)
                {
                    if (block.EnrichmentLodPropertyBlocks[l] == null)
                        continue;
                    lodSettings.GetOutgoingTransitionWindow(l, out float fStart, out float fEnd);
                    float jitter = Mathf.Clamp((fEnd - fStart) * 0.45f, 0.5f, 2.5f);
                    Vector4 fadeVec = new Vector4(fStart, fEnd, jitter, 1f);
                    block.EnrichmentLodPropertyBlocks[l].SetVector(_layerFadeRangeId, fadeVec);
                    for (int sp = 0; sp < _speciesCount; sp++)
                    {
                        int bIdx = layerStride + sp * bandCount + l;
                        if (bIdx < block.BucketPropertyBlocks.Length && block.BucketPropertyBlocks[bIdx] != null)
                            block.BucketPropertyBlocks[bIdx].SetVector(_layerFadeRangeId, fadeVec);
                    }
                }
            }

            int writeCursor = 0;

            for (int layer = 0; layer < 2; layer++)
            {
                int layerOffset = layer * layerStride;
                for (int sp = 0; sp < _speciesCount; sp++)
                {
                    int spBase = layerOffset + sp * bandCount;
                    for (int l = 0; l < bandCount; l++)
                    {
                        int bucketIdx = spBase + l;
                        List<PendingSliceDraw> draws = block.BucketDraws[bucketIdx];
                        block.BucketStartCmd[bucketIdx] = writeCursor;
                        block.BucketCmdCounts[bucketIdx] = 0;
                        if (draws.Count == 0)
                            continue;

                        GrassLodBand bandSpec = lodSettings != null ? lodSettings.GetBand(l) : new GrassLodBand(90f, 1f, 0);
                        Mesh lodMesh = _speciesBandMeshes[sp, l];
                        uint indexCountPerInstance = lodMesh.GetIndexCount(0);
                        uint startIndexLocation = lodMesh.GetIndexStart(0);
                        uint baseVertexLocation = lodMesh.GetBaseVertex(0);
                        int trisPerInstance = (int)(indexCountPerInstance / 3);
                        int bladesPerInst = _speciesBladesPerClump[sp];
                        int emittedForBucket = 0;
                        int bucketInstances = 0;

                        for (int k = 0; k < draws.Count; k++)
                        {
                            PendingSliceDraw entry = draws[k];
                            ChunkAllocationHandle h = _residentHandles[entry.HandleIndex];

                            int sliceStartOffset;
                            int sliceInstanceCount;
                            if (entry.SliceIndex >= 0 && h.SpeciesSlices != null)
                            {
                                SpeciesChunkSlice sl = h.SpeciesSlices[entry.SliceIndex];
                                sliceStartOffset = sl.LocalStartOffset;
                                sliceInstanceCount = sl.InstanceCount;
                            }
                            else
                            {
                                sliceStartOffset = 0;
                                sliceInstanceCount = h.InstanceCount;
                            }

                            // Proteção estrita: nunca permite fração > 1 nem leitura além da reserva alocada no bloco GPU
                            int drawInstanceCount = sliceInstanceCount;
                            if (useLod && useDynamicDensityPrefixLod && !h.IsEnrichmentLayer)
                            {
                                float safeFrac = bandSpec.SafeDrawDensityFraction;
                                if (safeFrac < 0.999f)
                                {
                                    drawInstanceCount = Mathf.Max(1, Mathf.CeilToInt(sliceInstanceCount * safeFrac));
                                }
                            }

                            int absStart = h.StartIndex + sliceStartOffset;
                            int maxSafeByHandle = Mathf.Max(0, h.ReservedCapacity - sliceStartOffset);
                            int maxSafeByBlock = Mathf.Max(0, block.Capacity - absStart);
                            drawInstanceCount = Mathf.Clamp(drawInstanceCount, 0, Mathf.Min(sliceInstanceCount, Mathf.Min(maxSafeByHandle, maxSafeByBlock)));
                            if (drawInstanceCount <= 0)
                                continue;

                            block.CommandStaging[writeCursor] = new GraphicsBuffer.IndirectDrawIndexedArgs
                            {
                                indexCountPerInstance = indexCountPerInstance,
                                instanceCount = (uint)drawInstanceCount,
                                startIndex = startIndexLocation,
                                baseVertexIndex = baseVertexLocation,
                                startInstance = (uint)absStart
                            };

                            if (_layout.IsCompact16 && block.TransformStaging != null)
                            {
                                block.TransformStaging[writeCursor] = h.QuantizationTransform;
                            }
                            if (block.ChunkMaskStaging != null)
                            {
                                block.ChunkMaskStaging[writeCursor] = entry.ChunkInteractorMask;
                            }

                            writeCursor++;
                            emittedForBucket++;
                            bucketInstances += drawInstanceCount;
                            LastDrawnInstanceCount += drawInstanceCount;
                            LastDrawnBladesCount += drawInstanceCount * Mathf.Max(1, bladesPerInst);
                            LastEstimatedDrawnTriangles += (long)drawInstanceCount * trisPerInstance;
                        }

                        block.BucketCmdCounts[bucketIdx] = emittedForBucket;
                        if (emittedForBucket > 0)
                        {
                            totalActiveBuckets++;
                            uint bMask = block.BucketInteractorMasks[bucketIdx];
                            bool bTrail = block.BucketHasTrail[bucketIdx];
                            if (bMask != 0u || bTrail)
                            {
                                interactionBuckets++;
                                interactionDrawnInstances += bucketInstances;
                                sumMaskBits += CountMaskBits(bMask);
                            }
                        }
                    }
                }
            }

            block.CommandCount = writeCursor;
            LastSubmittedCommandCount += writeCursor;
            if (writeCursor <= 0)
                continue;

            block.CommandBuffer.SetData(block.CommandStaging, 0, 0, writeCursor);
            if (_layout.IsCompact16 && block.ChunkTransformBuffer != null)
            {
                block.ChunkTransformBuffer.SetData(block.TransformStaging, 0, 0, writeCursor);
            }
            if (block.ChunkInteractorMaskBuffer != null && block.ChunkMaskStaging != null)
            {
                block.ChunkInteractorMaskBuffer.SetData(block.ChunkMaskStaging, 0, 0, writeCursor);
            }

            for (int layer = 0; layer < 2; layer++)
            {
                int layerOffset = layer * layerStride;
                MaterialPropertyBlock[] layerMpbs = layer == 1 ? block.EnrichmentLodPropertyBlocks : block.LodPropertyBlocks;

                for (int sp = 0; sp < _speciesCount; sp++)
                {
                    int spBase = layerOffset + sp * bandCount;
                    for (int l = 0; l < bandCount; l++)
                    {
                        int bucketIdx = spBase + l;
                        int cmdCount = block.BucketCmdCounts[bucketIdx];
                        if (cmdCount <= 0)
                            continue;

                        Mesh lodMesh = _speciesBandMeshes[sp, l];
                        int startCmd = block.BucketStartCmd[bucketIdx];
                        MaterialPropertyBlock bucketMpb = block.BucketPropertyBlocks[bucketIdx];
                        // Em Graphics.RenderMeshIndirect, GetCommandID(0) já inclui startCmd!
                        bucketMpb.SetFloat(_commandStartOffsetId, 0f);
                        uint bucketInterMask = block.BucketInteractorMasks[bucketIdx];
                        bool bucketTrail = _hasActiveTrails && block.BucketHasTrail[bucketIdx];
                        bool useInteractionVariant = (bucketInterMask != 0u || bucketTrail) && _indirectMaterialInteraction != null;
                        Material matToUse = useInteractionVariant
                            ? _indirectMaterialInteraction
                            : _indirectMaterial;
                        if (useInteractionVariant)
                            bucketMpb.SetFloat(_chunkInteractorMaskId, (float)(bucketInterMask != 0u ? bucketInterMask : TrailOnlyChunkMaskFlag));

                        RenderParams rp = new RenderParams(matToUse)
                        {
                            worldBounds = worldRenderBounds,
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = true,
                            matProps = bucketMpb
                        };

                        Graphics.RenderMeshIndirect(rp, lodMesh, block.CommandBuffer, cmdCount, startCmd);
                        LastDrawCallCount++;
                    }
                }
            }
        }

        LastVisibleSliceCount = LastSubmittedCommandCount;
        LastInteractionBucketCount = interactionBuckets;
        LastTotalActiveBucketCount = totalActiveBuckets;
        LastInteractionVegetationPercent = LastDrawnInstanceCount > 0
            ? (interactionDrawnInstances * 100f / LastDrawnInstanceCount)
            : 0f;
        LastAverageInteractorsPerActiveBucket = interactionBuckets > 0
            ? (sumMaskBits / (float)interactionBuckets)
            : 0f;
        cullingStats.ResidentChunks = _residentHandles.Count;
        cullingStats.VisibleChunks = LastVisibleChunkCount;
        cullingStats.DistanceCulledChunks = distanceCulled;
        cullingStats.FrustumCulledChunks = frustumCulled;
        cullingStats.NearestChunkDistance = nearestSqr < float.MaxValue ? Mathf.Sqrt(nearestSqr) : 0f;
        cullingStats.FarthestVisibleChunkDistance = Mathf.Sqrt(farthestVisSqr);
    }

    private void RenderVisibleChunksGpuCompute(
        Camera targetCamera,
        bool useDistanceCulling,
        float maxRenderDistance,
        bool useFrustumCulling,
        float frustumPadding,
        Bounds worldRenderBounds,
        ref GrassCullingStats cullingStats,
        GrassLodSettings lodSettings,
        bool useDynamicDensityPrefixLod,
        GrassDistanceMetric distanceMetric,
        bool useGpuTerrainOcclusion)
    {
        _gpuCulling.BeginFrame(fallbackActive: false);
        LastFrameUsedGpuCulling = true;

        int bandCount = _activeBandCount;
        int layerStride = _speciesCount * bandCount;

        if (targetCamera != null && useFrustumCulling)
        {
            GeometryUtility.CalculateFrustumPlanes(targetCamera, _frustumPlanes);
        }

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock block = _blocks[b];
            if (block == null || block.IsReleased || block.ReservedChunkCount <= 0)
                continue;

            _gpuCulling.SyncBlockMetadataIfDirty(b, _residentHandles, _speciesBandMeshes, _speciesBladesPerClump, _speciesCount, bandCount);
            GrassGpuCullingSystem.BlockGpuState state = _gpuCulling.GetOrCreateBlockState(b);
            if (state.CandidateCount <= 0 || state.TotalCommandSlots <= 0)
                continue;

            if (!TryEnsureCommandCapacity(block, state.TotalCommandSlots, enforceOperationalHeadroom: false))
                continue;

            if (lodSettings != null)
            {
                for (int l = 0; l < block.BandCount; l++)
                {
                    if (block.EnrichmentLodPropertyBlocks[l] == null)
                        continue;
                    lodSettings.GetOutgoingTransitionWindow(l, out float fStart, out float fEnd);
                    float jitter = Mathf.Clamp((fEnd - fStart) * 0.45f, 0.5f, 2.5f);
                    Vector4 fadeVec = new Vector4(fStart, fEnd, jitter, 1f);
                    block.EnrichmentLodPropertyBlocks[l].SetVector(_layerFadeRangeId, fadeVec);
                    for (int sp = 0; sp < _speciesCount; sp++)
                    {
                        int bIdx = layerStride + sp * bandCount + l;
                        if (bIdx < block.BucketPropertyBlocks.Length && block.BucketPropertyBlocks[bIdx] != null)
                            block.BucketPropertyBlocks[bIdx].SetVector(_layerFadeRangeId, fadeVec);
                    }
                }
            }

            _gpuCulling.DispatchCullForBlock(
                state,
                block.CommandBuffer,
                block.ChunkTransformBuffer,
                targetCamera,
                _frustumPlanes,
                useDistanceCulling,
                maxRenderDistance,
                useFrustumCulling,
                frustumPadding,
                lodSettings,
                useDynamicDensityPrefixLod,
                distanceMetric,
                _speciesCount,
                bandCount,
                useGpuTerrainOcclusion,
                outputChunkMaskBuffer: block.ChunkInteractorMaskBuffer,
                interactorCount: _activeInteractorCount,
                interactorPosRadius: _activeInteractorPosRadius,
                interactorShapeParams: _activeInteractorShapeParams,
                interactionMaxDistance: _interactionLodMaxDistance,
                hasActiveTrails: _hasActiveTrails,
                activeTrailBounds: _activeTrailWorldBounds,
                trailMapSystem: _trailMapSystem);

            block.CommandCount = state.TotalCommandSlots;
            LastSubmittedCommandCount += state.TotalCommandSlots;

            for (int layer = 0; layer < 2; layer++)
            {
                int layerOffset = layer * layerStride;
                MaterialPropertyBlock[] layerMpbs = layer == 1 ? block.EnrichmentLodPropertyBlocks : block.LodPropertyBlocks;

                for (int sp = 0; sp < _speciesCount; sp++)
                {
                    int spBase = layerOffset + sp * bandCount;
                    for (int l = 0; l < bandCount; l++)
                    {
                        int bucketIdx = spBase + l;
                        int cap = (int)state.BucketCapacities[bucketIdx];
                        if (cap <= 0)
                            continue;

                        Mesh lodMesh = _speciesBandMeshes[sp, l];
                        int startCmd = (int)state.BucketBaseOffsets[bucketIdx];
                        MaterialPropertyBlock bucketMpb = block.BucketPropertyBlocks[bucketIdx];
                        // Em Graphics.RenderMeshIndirect, GetCommandID(0) já inclui startCmd!
                        bucketMpb.SetFloat(_commandStartOffsetId, 0f);
                        bool gpuUseInteraction = (_activeInteractorCount > 0 || _hasActiveTrails) && _indirectMaterialInteraction != null;
                        Material gpuMatToUse = gpuUseInteraction
                            ? _indirectMaterialInteraction
                            : _indirectMaterial;
                        if (gpuUseInteraction)
                            bucketMpb.SetFloat(_chunkInteractorMaskId, (float)(_activeInteractorCount > 0 ? ((1u << _activeInteractorCount) - 1u) : TrailOnlyChunkMaskFlag));
                        RenderParams rp = new RenderParams(gpuMatToUse)
                        {
                            worldBounds = worldRenderBounds,
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = true,
                            matProps = bucketMpb
                        };

                        Graphics.RenderMeshIndirect(rp, lodMesh, block.CommandBuffer, cap, startCmd);
                        LastDrawCallCount++;
                        LastTotalActiveBucketCount++;
                        if (_activeInteractorCount > 0)
                            LastInteractionBucketCount++;
                    }
                }
            }
        }

        // Telemetria assíncrona via AsyncGPUReadback (mantém desenhadas estritamente separadas de residentes!)
        GrassGpuCullingTelemetry tel = _gpuCulling.GetAggregatedTelemetry();
        cullingStats.ResidentChunks = _residentHandles.Count;
        LastInteractionAffectedChunkCountValid = false; // GPU Culling contabiliza slices visíveis, não chunks únicos
        if (tel.HasValidSample)
        {
            LastVisibleSliceCount = tel.VisibleSlices;
            LastVisibleChunkCount = tel.VisibleSlices;
            LastDrawnInstanceCount = tel.DrawnInstances;
            LastDrawnBladesCount = tel.EstimatedBlades;
            LastEstimatedDrawnTriangles = tel.DrawnTriangles;
            LastGpuTelemetryAgeFrames = tel.TelemetryAgeFrames;
            cullingStats.VisibleChunks = tel.VisibleSlices;
            cullingStats.DistanceCulledChunks = tel.DistanceCulledSlices;
            cullingStats.FrustumCulledChunks = tel.FrustumCulledSlices + tel.OcclusionCulledSlices;
        }
        else
        {
            // Antes do primeiro retorno assíncrono, não confunde residentes com desenhadas
            LastVisibleSliceCount = 0;
            LastVisibleChunkCount = 0;
            LastDrawnInstanceCount = 0;
            LastDrawnBladesCount = 0;
            LastEstimatedDrawnTriangles = 0L;
            LastGpuTelemetryAgeFrames = 0;
            cullingStats.VisibleChunks = 0;
            cullingStats.DistanceCulledChunks = 0;
            cullingStats.FrustumCulledChunks = 0;
        }

        if (_activeInteractorCount > 0 && LastTotalActiveBucketCount > 0)
        {
            LastInteractionVegetationPercent = 100f;
            LastAverageInteractorsPerActiveBucket = _activeInteractorCount;
            LastInteractionAffectedSliceCount = LastVisibleSliceCount;
            LastInteractionAffectedChunkCount = -1;
        }
        else
        {
            LastInteractionAffectedSliceCount = 0;
            LastInteractionAffectedChunkCount = 0;
        }
    }

    /// <summary>
    /// Identidade única de um comando indireto emitido (para validação exata CPU vs GPU por chunk/espécie/camada/LOD).
    /// </summary>
    public struct ValidatedCommandIdentity : IEquatable<ValidatedCommandIdentity>
    {
        public int BlockIndex;
        public int Layer;
        public int SpeciesIndex;
        public int LodBand;
        public uint StartInstance;
        public uint InstanceCount;
        public uint IndexCountPerInstance;

        public bool Equals(ValidatedCommandIdentity other)
        {
            return BlockIndex == other.BlockIndex &&
                   Layer == other.Layer &&
                   SpeciesIndex == other.SpeciesIndex &&
                   LodBand == other.LodBand &&
                   StartInstance == other.StartInstance &&
                   InstanceCount == other.InstanceCount &&
                   IndexCountPerInstance == other.IndexCountPerInstance;
        }

        public override bool Equals(object obj) => obj is ValidatedCommandIdentity other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = BlockIndex;
                h = (h * 397) ^ Layer;
                h = (h * 397) ^ SpeciesIndex;
                h = (h * 397) ^ LodBand;
                h = (h * 397) ^ (int)StartInstance;
                h = (h * 397) ^ (int)InstanceCount;
                return h;
            }
        }
    }

    /// <summary>
    /// Coleta a lista exata de identidades de comandos ativos do último frame (CPU ou GPU, exclusivo para validação offline).
    /// </summary>
    public List<ValidatedCommandIdentity> CollectLastFrameCommandIdentitiesForValidation()
    {
        List<ValidatedCommandIdentity> list = new List<ValidatedCommandIdentity>(256);
        int bandCount = _activeBandCount;
        int layerStride = _speciesCount * bandCount;

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock block = _blocks[b];
            if (block == null || block.IsReleased || block.CommandCount <= 0)
                continue;

            GraphicsBuffer.IndirectDrawIndexedArgs[] cmds;
            int[] baseOffsets;
            int[] counts;

            if (LastFrameUsedGpuCulling && _gpuCulling != null)
            {
                var st = _gpuCulling.GetOrCreateBlockState(b);
                if (st == null || st.TotalCommandSlots <= 0)
                    continue;
                cmds = new GraphicsBuffer.IndirectDrawIndexedArgs[st.TotalCommandSlots];
                block.CommandBuffer.GetData(cmds, 0, 0, st.TotalCommandSlots);
                baseOffsets = new int[st.BucketCount];
                counts = new int[st.BucketCount];
                for (int k = 0; k < st.BucketCount; k++)
                {
                    baseOffsets[k] = (int)st.BucketBaseOffsets[k];
                    counts[k] = (int)st.BucketCapacities[k];
                }
            }
            else
            {
                cmds = block.CommandStaging;
                baseOffsets = block.BucketStartCmd;
                counts = block.BucketCmdCounts;
            }

            for (int layer = 0; layer < 2; layer++)
            {
                int layerOffset = layer * layerStride;
                for (int sp = 0; sp < _speciesCount; sp++)
                {
                    for (int l = 0; l < bandCount; l++)
                    {
                        int bucketIdx = layerOffset + sp * bandCount + l;
                        if (bucketIdx >= baseOffsets.Length) continue;
                        int start = baseOffsets[bucketIdx];
                        int cnt = counts[bucketIdx];
                        for (int c = 0; c < cnt; c++)
                        {
                            int idx = start + c;
                            if (idx >= cmds.Length) break;
                            var arg = cmds[idx];
                            if (arg.instanceCount == 0u) continue;
                            list.Add(new ValidatedCommandIdentity
                            {
                                BlockIndex = b,
                                Layer = layer,
                                SpeciesIndex = sp,
                                LodBand = l,
                                StartInstance = arg.startInstance,
                                InstanceCount = arg.instanceCount,
                                IndexCountPerInstance = arg.indexCountPerInstance
                            });
                        }
                    }
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Grava EXATAMENTE 1 passe de todos os comandos ativos do último frame em um CommandBuffer explícito
    /// (sem passar pela fila de Graphics.RenderMeshIndirect do Editor — garante 0 acúmulo entre capturas).
    /// </summary>
    public void RecordLastFrameToCommandBufferForValidation(CommandBuffer cb)
    {
        if (cb == null || _speciesBandMeshes == null || _indirectMaterial == null)
            return;

        int bandCount = _activeBandCount;
        int layerStride = _speciesCount * bandCount;

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock block = _blocks[b];
            if (block == null || block.IsReleased || block.CommandCount <= 0)
                continue;

            bool isGpu = LastFrameUsedGpuCulling && _gpuCulling != null;
            GrassGpuCullingSystem.BlockGpuState st = isGpu ? _gpuCulling.GetOrCreateBlockState(b) : null;

            for (int layer = 0; layer < 2; layer++)
            {
                int layerOffset = layer * layerStride;
                for (int sp = 0; sp < _speciesCount; sp++)
                {
                    for (int l = 0; l < bandCount; l++)
                    {
                        int bucketIdx = layerOffset + sp * bandCount + l;
                        int startCmd = isGpu ? (int)st.BucketBaseOffsets[bucketIdx] : block.BucketStartCmd[bucketIdx];
                        int cmdCount = isGpu ? (int)st.BucketCapacities[bucketIdx] : block.BucketCmdCounts[bucketIdx];
                        if (cmdCount <= 0)
                            continue;

                        Mesh lodMesh = _speciesBandMeshes[sp, l];
                        MaterialPropertyBlock mpb = block.BucketPropertyBlocks[bucketIdx];
                        uint bucketInterMask = isGpu
                            ? (_activeInteractorCount > 0 ? ((1u << _activeInteractorCount) - 1u) : 0u)
                            : block.BucketInteractorMasks[bucketIdx];
                        Material matToUse = (bucketInterMask != 0u && _indirectMaterialInteraction != null)
                            ? _indirectMaterialInteraction
                            : _indirectMaterial;
                        if (bucketInterMask != 0u)
                            mpb.SetFloat(_chunkInteractorMaskId, (float)bucketInterMask);

                        for (int c = 0; c < cmdCount; c++)
                        {
                            int argByteOffset = (startCmd + c) * GraphicsBuffer.IndirectDrawIndexedArgs.size;
                            mpb.SetFloat(_commandStartOffsetId, startCmd + c);
                            cb.DrawMeshInstancedIndirect(lodMesh, 0, matToUse, 0, block.CommandBuffer, argByteOffset, mpb);
                        }
                    }
                }
            }
        }
    }

    public int CopyLastBlockCommands(int blockIndex, GraphicsBuffer.IndirectDrawIndexedArgs[] destination)
    {
        if (blockIndex < 0 || blockIndex >= _blocks.Count || destination == null)
            return 0;

        GpuInstanceBlock block = _blocks[blockIndex];
        if (block == null || block.IsReleased || block.CommandStaging == null)
            return 0;

        int toCopy = Mathf.Min(block.CommandCount, destination.Length);
        if (toCopy > 0)
        {
            Array.Copy(block.CommandStaging, 0, destination, 0, toCopy);
        }
        return toCopy;
    }

    public int CopyLastBlockTransforms(int blockIndex, GrassChunkQuantizationTransform[] destination)
    {
        if (blockIndex < 0 || blockIndex >= _blocks.Count || destination == null)
            return 0;

        GpuInstanceBlock block = _blocks[blockIndex];
        if (block == null || block.IsReleased || block.TransformStaging == null)
            return 0;

        int toCopy = Mathf.Min(block.CommandCount, destination.Length);
        if (toCopy > 0)
        {
            Array.Copy(block.TransformStaging, 0, destination, 0, toCopy);
        }
        return toCopy;
    }

    /// <summary>
    /// Lê comandos ativos e suas máscaras individuais de interação diretamente da GPU (uso exclusivo em testes de paridade CPU/GPU).
    /// </summary>
    public int ReadActiveCommandsAndMasksForValidation(
        int blockIndex,
        out GraphicsBuffer.IndirectDrawIndexedArgs[] commands,
        out uint[] masks)
    {
        commands = Array.Empty<GraphicsBuffer.IndirectDrawIndexedArgs>();
        masks = Array.Empty<uint>();
        if (blockIndex < 0 || blockIndex >= _blocks.Count)
            return 0;
        GpuInstanceBlock block = _blocks[blockIndex];
        if (block == null || block.IsReleased || block.CommandCount <= 0 || block.CommandBuffer == null || block.ChunkInteractorMaskBuffer == null)
            return 0;

        int count = Mathf.Min(block.CommandCount, Mathf.Min(block.CommandBuffer.count, block.ChunkInteractorMaskBuffer.count));
        commands = new GraphicsBuffer.IndirectDrawIndexedArgs[count];
        masks = new uint[count];
        block.CommandBuffer.GetData(commands, 0, 0, count);
        block.ChunkInteractorMaskBuffer.GetData(masks, 0, 0, count);
        return count;
    }

    public int GetBlockFreeRangeCount(int blockIndex)
    {
        if (blockIndex < 0 || blockIndex >= _blocks.Count || _blocks[blockIndex] == null || _blocks[blockIndex].IsReleased)
            return 0;
        return _blocks[blockIndex].FreeRanges.Count;
    }

    public void ApplyTerrainPropertyBlock(Action<MaterialPropertyBlock> applyCallback)
    {
        if (applyCallback == null)
            return;

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock blk = _blocks[b];
            if (blk == null || blk.IsReleased)
                continue;
            for (int l = 0; l < blk.BandCount; l++)
            {
                if (blk.LodPropertyBlocks[l] == null)
                    blk.LodPropertyBlocks[l] = new MaterialPropertyBlock();
                ApplyCommonToBlockMpb(blk, blk.LodPropertyBlocks[l], l, isEnrichment: false, applyCallback);

                if (blk.EnrichmentLodPropertyBlocks[l] == null)
                    blk.EnrichmentLodPropertyBlocks[l] = new MaterialPropertyBlock();
                ApplyCommonToBlockMpb(blk, blk.EnrichmentLodPropertyBlocks[l], l, isEnrichment: true, applyCallback);

                int layerStride = blk.SpeciesCount * blk.BandCount;
                for (int sp = 0; sp < blk.SpeciesCount; sp++)
                {
                    int baseIdx = sp * blk.BandCount + l;
                    if (blk.BucketPropertyBlocks[baseIdx] == null)
                        blk.BucketPropertyBlocks[baseIdx] = new MaterialPropertyBlock();
                    ApplyCommonToBlockMpb(blk, blk.BucketPropertyBlocks[baseIdx], l, isEnrichment: false, applyCallback);

                    int enIdx = layerStride + baseIdx;
                    if (blk.BucketPropertyBlocks[enIdx] == null)
                        blk.BucketPropertyBlocks[enIdx] = new MaterialPropertyBlock();
                    ApplyCommonToBlockMpb(blk, blk.BucketPropertyBlocks[enIdx], l, isEnrichment: true, applyCallback);
                }
            }
        }
    }

    private void ApplyCommonToBlockMpb(GpuInstanceBlock blk, MaterialPropertyBlock mpb, int lodBand, bool isEnrichment, Action<MaterialPropertyBlock> applyCallback)
    {
        applyCallback(mpb);
        if (_layout.IsCompact16)
        {
            mpb.SetBuffer(_grassCompactInstancesId, blk.InstanceBuffer);
            if (blk.ChunkTransformBuffer != null)
                mpb.SetBuffer(_grassChunkTransformsId, blk.ChunkTransformBuffer);
        }
        else
        {
            mpb.SetBuffer(_grassInstancesId, blk.InstanceBuffer);
        }
        if (blk.ChunkInteractorMaskBuffer != null)
        {
            mpb.SetBuffer(_grassChunkInteractorMasksId, blk.ChunkInteractorMaskBuffer);
            mpb.SetFloat(_hasPerChunkInteractorMasksId, 1f);
        }
        mpb.SetFloat(_useCompactInstancesId, _layout.IsCompact16 ? 1f : 0f);
        mpb.SetFloat(_currentLodBandId, lodBand);
        mpb.SetFloat(_lodBandCountId, blk.BandCount);
        if (!isEnrichment)
        {
            mpb.SetVector(_layerFadeRangeId, new Vector4(99999f, 99999f, 0f, 0f));
        }
    }

    public void ReleaseAllResources()
    {
        for (int b = 0; b < _blocks.Count; b++)
        {
            _blocks[b]?.ReleaseGpuBuffersInPlace();
        }
        _blocks.Clear();
        _residentHandles.Clear();
        _gpuCulling?.Dispose();
        _gpuCulling = null;

        for (int i = 0; i < _uniqueOwnedRefMeshes.Count; i++)
        {
            Mesh m = _uniqueOwnedRefMeshes[i];
            if (m != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(m);
                else
                    UnityEngine.Object.DestroyImmediate(m);
            }
        }
        _uniqueOwnedRefMeshes.Clear();
        _speciesBandMeshes = null;
        _speciesTierMeshes = null;
        _speciesBladesPerClump = null;
        _speciesCount = 0;

        if (_indirectMaterial != null && _ownsIndirectMaterial)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(_indirectMaterial);
            else
                UnityEngine.Object.DestroyImmediate(_indirectMaterial);
        }
        if (_indirectMaterialInteraction != null)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(_indirectMaterialInteraction);
            else
                UnityEngine.Object.DestroyImmediate(_indirectMaterialInteraction);
            _indirectMaterialInteraction = null;
        }

        _indirectMaterial = null;
        _ownsIndirectMaterial = false;
        _staging32 = null;
        _staging16 = null;

        TotalAllocatedInstanceBufferBytes = 0L;
        TotalUsedInstanceBufferBytes = 0L;
        TotalIndirectCommandBufferBytes = 0L;
        TotalChunkTransformTableBytes = 0L;
        ReferenceMeshBytes = 0L;
        ResidentInstanceCount = 0;
        ResidentBladesCount = 0;
        LastDrawnInstanceCount = 0;
        LastDrawnBladesCount = 0;
        LastEstimatedDrawnTriangles = 0L;
        LastVisibleChunkCount = 0;
        LastInteractionAffectedChunkCount = 0;
        LastDrawCallCount = 0;
        BudgetExceeded = false;
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        ReleaseAllResources();
        _isDisposed = true;
    }

    private long ComputeAdditionalStagingBytes(int requiredInstances)
    {
        int currentLen = _layout.IsCompact16
            ? (_staging16 != null ? _staging16.Length : 0)
            : (_staging32 != null ? _staging32.Length : 0);
        if (requiredInstances <= currentLen)
            return 0L;

        int nextLen = Mathf.Max(requiredInstances, currentLen > 0 ? currentLen * 2 : 16384);
        return (long)(nextLen - currentLen) * _layout.StrideBytes;
    }

    private long ComputeAdditionalCommandBytes(GpuInstanceBlock block, int requiredCommands)
    {
        if (block == null || block.CommandStaging == null || block.CommandStaging.Length >= requiredCommands)
            return 0L;

        int currentLen = block.CommandStaging.Length;
        int desiredLen = Mathf.Max(requiredCommands, currentLen * 2);
        long bytesPerSlot = (GraphicsBuffer.IndirectDrawIndexedArgs.size + _layout.ChunkTransformStrideBytes) * 2L;
        return (long)(desiredLen - currentLen) * bytesPerSlot;
    }

    private bool TryAcquireSlot(int count, int requiredCommands, bool allowLodTransitionHeadroom, out int blockIndex, out int startIndex)
    {
        long effectiveCap = allowLodTransitionHeadroom
            ? _maxPoolBudgetBytes
            : Math.Max(0L, _maxPoolBudgetBytes - _operationalHeadroomBytes);
        long extraStagingBytes = ComputeAdditionalStagingBytes(Mathf.Min(count, DefaultMaxRetainedStagingInstances));
        int safeCmds = Mathf.Max(1, requiredCommands);

        for (int b = 0; b < _blocks.Count; b++)
        {
            GpuInstanceBlock block = _blocks[b];
            if (block == null || block.IsReleased)
                continue;

            int rangeIdx = FindFreeRangeIndex(block, count);
            if (rangeIdx < 0)
                continue;

            int nextCommands = block.ReservedCommandCount + safeCmds;
            if (!TryEnsureCommandCapacity(block, nextCommands, enforceOperationalHeadroom: !allowLodTransitionHeadroom))
                continue;

            if (TotalTrackedBudgetBytes + extraStagingBytes > effectiveCap)
                continue;

            FreeRange range = block.FreeRanges[rangeIdx];
            startIndex = range.Start;
            if (range.Length == count)
            {
                block.FreeRanges.RemoveAt(rangeIdx);
            }
            else
            {
                block.FreeRanges[rangeIdx] = new FreeRange
                {
                    Start = range.Start + count,
                    Length = range.Length - count
                };
            }

            block.ReservedChunkCount++;
            block.ReservedCommandCount += safeCmds;
            blockIndex = b;
            return true;
        }

        int initialCommands = Mathf.Max(64, safeCmds);
        long initialBlockAuxBytes = (long)initialCommands * (GraphicsBuffer.IndirectDrawIndexedArgs.size + _layout.ChunkTransformStrideBytes) * 2L;
        long remainingGlobalBytes = effectiveCap - (TotalTrackedBudgetBytes + extraStagingBytes + initialBlockAuxBytes);
        int maxInstancesWithinBudget = (int)(Math.Max(0L, remainingGlobalBytes) / _layout.StrideBytes);
        if (maxInstancesWithinBudget < count)
        {
            blockIndex = -1;
            startIndex = -1;
            return false;
        }

        int newCapacity = Mathf.Min(Mathf.Max(_blockCapacityInstances, count), maxInstancesWithinBudget);
        long newBlockBytes = (long)newCapacity * _layout.StrideBytes;

        GpuInstanceBlock newBlock = CreateBlock(newCapacity, initialCommands);
        int reuseIdx = -1;
        for (int b = 0; b < _blocks.Count; b++)
        {
            if (_blocks[b] == null || _blocks[b].IsReleased)
            {
                reuseIdx = b;
                break;
            }
        }

        if (reuseIdx >= 0)
        {
            _blocks[reuseIdx] = newBlock;
            blockIndex = reuseIdx;
        }
        else
        {
            _blocks.Add(newBlock);
            blockIndex = _blocks.Count - 1;
        }

        TotalAllocatedInstanceBufferBytes += newBlockBytes;
        RecalculateAuxBufferBytes();

        startIndex = 0;
        newBlock.FreeRanges.Clear();
        if (newCapacity > count)
        {
            newBlock.FreeRanges.Add(new FreeRange { Start = count, Length = newCapacity - count });
        }

        newBlock.ReservedChunkCount = 1;
        newBlock.ReservedCommandCount = safeCmds;
        return true;
    }

    private GpuInstanceBlock CreateBlock(int capacity, int initialCommands = 64)
    {
        int safeInitialCmds = Mathf.Max(64, initialCommands);
        GraphicsBuffer instanceBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, _layout.StrideBytes);
        GraphicsBuffer.Target cmdTarget = SystemInfo.supportsComputeShaders
            ? (GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Structured)
            : GraphicsBuffer.Target.IndirectArguments;
        GraphicsBuffer commandBuf = new GraphicsBuffer(cmdTarget, safeInitialCmds, GraphicsBuffer.IndirectDrawIndexedArgs.size);

        GraphicsBuffer transformBuf = null;
        GrassChunkQuantizationTransform[] transformStaging = null;
        if (_layout.IsCompact16)
        {
            transformBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, safeInitialCmds, GrassChunkQuantizationTransform.StrideBytes);
            transformStaging = new GrassChunkQuantizationTransform[safeInitialCmds];
        }

        GraphicsBuffer maskBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, safeInitialCmds, sizeof(uint));
        uint[] maskStaging = new uint[safeInitialCmds];

        GpuInstanceBlock block = new GpuInstanceBlock(_speciesCount, _activeBandCount)
        {
            InstanceBuffer = instanceBuf,
            CommandBuffer = commandBuf,
            ChunkTransformBuffer = transformBuf,
            ChunkInteractorMaskBuffer = maskBuf,
            CommandStaging = new GraphicsBuffer.IndirectDrawIndexedArgs[safeInitialCmds],
            TransformStaging = transformStaging,
            ChunkMaskStaging = maskStaging,
            Capacity = capacity,
            UsedInstances = 0,
            ReservedChunkCount = 0,
            ReservedCommandCount = 0,
            CommandCount = 0
        };

        BindBlockPropertyBlocks(block);
        block.FreeRanges.Add(new FreeRange { Start = 0, Length = capacity });
        return block;
    }

    private void BindBlockPropertyBlocks(GpuInstanceBlock block)
    {
        int layerStride = block.SpeciesCount * block.BandCount;
        for (int l = 0; l < block.BandCount; l++)
        {
            MaterialPropertyBlock mpb = block.LodPropertyBlocks[l] ?? new MaterialPropertyBlock();
            BindSingleMpb(block, mpb, l, isEnrichment: false);
            block.LodPropertyBlocks[l] = mpb;

            MaterialPropertyBlock enMpb = block.EnrichmentLodPropertyBlocks[l] ?? new MaterialPropertyBlock();
            BindSingleMpb(block, enMpb, l, isEnrichment: true);
            block.EnrichmentLodPropertyBlocks[l] = enMpb;

            for (int sp = 0; sp < block.SpeciesCount; sp++)
            {
                int baseIdx = sp * block.BandCount + l;
                MaterialPropertyBlock bMpb = block.BucketPropertyBlocks[baseIdx] ?? new MaterialPropertyBlock();
                BindSingleMpb(block, bMpb, l, isEnrichment: false);
                block.BucketPropertyBlocks[baseIdx] = bMpb;

                int enIdx = layerStride + baseIdx;
                MaterialPropertyBlock eMpb = block.BucketPropertyBlocks[enIdx] ?? new MaterialPropertyBlock();
                BindSingleMpb(block, eMpb, l, isEnrichment: true);
                block.BucketPropertyBlocks[enIdx] = eMpb;
            }
        }
    }

    private void BindSingleMpb(GpuInstanceBlock block, MaterialPropertyBlock mpb, int lodBand, bool isEnrichment)
    {
        if (_layout.IsCompact16)
        {
            mpb.SetBuffer(_grassCompactInstancesId, block.InstanceBuffer);
            if (block.ChunkTransformBuffer != null)
                mpb.SetBuffer(_grassChunkTransformsId, block.ChunkTransformBuffer);
        }
        else
        {
            mpb.SetBuffer(_grassInstancesId, block.InstanceBuffer);
        }

        if (block.ChunkInteractorMaskBuffer != null)
        {
            mpb.SetBuffer(_grassChunkInteractorMasksId, block.ChunkInteractorMaskBuffer);
            mpb.SetFloat(_hasPerChunkInteractorMasksId, 1f);
        }
        mpb.SetFloat(_useCompactInstancesId, _layout.IsCompact16 ? 1f : 0f);
        mpb.SetFloat(_currentLodBandId, lodBand);
        mpb.SetFloat(_lodBandCountId, block.BandCount);
        if (!isEnrichment)
        {
            mpb.SetVector(_layerFadeRangeId, new Vector4(99999f, 99999f, 0f, 0f));
        }
    }

    private static int FindFreeRangeIndex(GpuInstanceBlock block, int requiredCount)
    {
        for (int i = 0; i < block.FreeRanges.Count; i++)
        {
            if (block.FreeRanges[i].Length >= requiredCount)
                return i;
        }
        return -1;
    }

    private static void ReturnRangeToBlock(GpuInstanceBlock block, int start, int length)
    {
        if (length <= 0)
            return;

        int insertIdx = 0;
        while (insertIdx < block.FreeRanges.Count && block.FreeRanges[insertIdx].Start < start)
            insertIdx++;

        block.FreeRanges.Insert(insertIdx, new FreeRange { Start = start, Length = length });

        if (insertIdx + 1 < block.FreeRanges.Count)
        {
            FreeRange cur = block.FreeRanges[insertIdx];
            FreeRange next = block.FreeRanges[insertIdx + 1];
            if (cur.Start + cur.Length == next.Start)
            {
                block.FreeRanges[insertIdx] = new FreeRange { Start = cur.Start, Length = cur.Length + next.Length };
                block.FreeRanges.RemoveAt(insertIdx + 1);
            }
        }

        if (insertIdx > 0)
        {
            FreeRange prev = block.FreeRanges[insertIdx - 1];
            FreeRange cur = block.FreeRanges[insertIdx];
            if (prev.Start + prev.Length == cur.Start)
            {
                block.FreeRanges[insertIdx - 1] = new FreeRange { Start = prev.Start, Length = prev.Length + cur.Length };
                block.FreeRanges.RemoveAt(insertIdx);
            }
        }
    }

    private void EnsureStagingCapacity(int requiredCount)
    {
        int cappedRequired = Mathf.Min(requiredCount, DefaultMaxRetainedStagingInstances);
        int currentLen = _layout.IsCompact16
            ? (_staging16 != null ? _staging16.Length : 0)
            : (_staging32 != null ? _staging32.Length : 0);

        if (currentLen >= cappedRequired)
            return;

        int desiredLen = Mathf.Min(DefaultMaxRetainedStagingInstances, Mathf.Max(cappedRequired, currentLen > 0 ? currentLen * 2 : 16384));
        long additionalBytes = (long)(desiredLen - currentLen) * _layout.StrideBytes;

        if (TotalTrackedBudgetBytes + additionalBytes > _maxPoolBudgetBytes)
        {
            long remaining = Math.Max(0L, _maxPoolBudgetBytes - TotalTrackedBudgetBytes);
            int maxAdd = (int)(remaining / _layout.StrideBytes);
            if (maxAdd <= 0 && currentLen > 0)
                return;

            desiredLen = Math.Max(Math.Max(currentLen, 1024), currentLen + maxAdd);
        }

        if (_layout.IsCompact16)
            _staging16 = new GrassCompactInstanceData[desiredLen];
        else
            _staging32 = new GrassInstanceData[desiredLen];
    }

    private bool TryEnsureCommandCapacity(GpuInstanceBlock block, int requiredCommands, bool enforceOperationalHeadroom = false)
    {
        if (block.CommandStaging.Length >= requiredCommands)
            return true;

        long budgetLimit = enforceOperationalHeadroom
            ? Math.Max(0L, _maxPoolBudgetBytes - _operationalHeadroomBytes)
            : _maxPoolBudgetBytes;

        int currentLen = block.CommandStaging.Length;
        int desiredLen = Mathf.Max(requiredCommands, currentLen * 2);
        long bytesPerSlot = (GraphicsBuffer.IndirectDrawIndexedArgs.size + _layout.ChunkTransformStrideBytes) * 2L;
        long additionalBytes = (long)(desiredLen - currentLen) * bytesPerSlot;

        if (TotalTrackedBudgetBytes + additionalBytes > budgetLimit)
        {
            long remaining = Math.Max(0L, budgetLimit - TotalTrackedBudgetBytes);
            int maxAdd = (int)(remaining / bytesPerSlot);
            int maxAllowedLen = currentLen + maxAdd;
            if (maxAllowedLen < requiredCommands)
            {
                BudgetExceeded = true;
                return false;
            }
            desiredLen = maxAllowedLen;
        }

        block.CommandBuffer?.Release();
        GraphicsBuffer.Target cmdTarget = SystemInfo.supportsComputeShaders
            ? (GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Structured)
            : GraphicsBuffer.Target.IndirectArguments;
        block.CommandBuffer = new GraphicsBuffer(cmdTarget, desiredLen, GraphicsBuffer.IndirectDrawIndexedArgs.size);
        Array.Resize(ref block.CommandStaging, desiredLen);

        block.ChunkInteractorMaskBuffer?.Release();
        block.ChunkInteractorMaskBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, desiredLen, sizeof(uint));
        Array.Resize(ref block.ChunkMaskStaging, desiredLen);

        if (_layout.IsCompact16)
        {
            block.ChunkTransformBuffer?.Release();
            block.ChunkTransformBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, desiredLen, GrassChunkQuantizationTransform.StrideBytes);
            Array.Resize(ref block.TransformStaging, desiredLen);
        }
        BindBlockPropertyBlocks(block);

        RecalculateAuxBufferBytes();
        return true;
    }

    private void RecalculateAuxBufferBytes()
    {
        long cmdTotal = 0L;
        long xfTotal = 0L;
        for (int b = 0; b < _blocks.Count; b++)
        {
            if (_blocks[b] == null || _blocks[b].IsReleased)
                continue;
            cmdTotal += _blocks[b].CommandBufferBytes;
            xfTotal += _blocks[b].TransformBufferBytes;
        }
        TotalIndirectCommandBufferBytes = cmdTotal;
        TotalChunkTransformTableBytes = xfTotal;
    }
}
