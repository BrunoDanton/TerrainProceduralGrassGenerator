using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// Regimes controlados de LOD para comparação no mesmo percurso (Sprint 07):
/// todos com o mesmo alcance (205 m) e mesma densidade inicial (100%).
/// </summary>
public enum GrassLodBenchmarkRegime
{
    SceneDefault = 0,
    ReferenceNoLod = 1,
    GeometryOnly = 2,
    DensityOnly = 3,
    Both7Bands = 4,
    Both9Bands = 5
}

/// <summary>
/// Percurso repetível de validação e medição para Editor (Play Mode) e Development Build.
/// Executa cinco trechos determinísticos (aproximação, afastamento, bordas/esquina de chunks, giro 360° e teletransporte),
/// separa estritamente aquecimento e medição, descarta amostras indisponíveis de GPU/CPU dos percentis
/// e registra a contagem exata de amostras válidas (sem ReadPixels nos quadros cronometrados).
/// </summary>
public class GrassValidationCourse : MonoBehaviour
{
    public enum CourseSegment
    {
        Approach = 0,
        Retreat = 1,
        ChunkBorderCrossing = 2,
        Turn360 = 3,
        Teleport = 4
    }

    public struct FrameSample
    {
        public int FrameIndex;
        public CourseSegment Segment;
        public Vector3 CameraPosition;
        public Vector3 CameraEuler;
        public float CpuFrameMs;
        public bool HasValidCpuTiming;
        public float GpuFrameMs;
        public bool HasValidGpuTiming;
        public float WallFrameMs;
        public int ResidentChunks;
        public int VisibleChunks;
        public int DrawnBlades;
        public long EstimatedTriangles;
        public int DrawCalls;
        public float OwnMemoryMiB;
        public int PendingRequests;
        public int ActiveInteractors;
        public int AffectedChunks;
        public bool AffectedChunksValid;
        public int AffectedSlices;
        public int InteractionBuckets;
        public float InteractionVegPct;
        public float AvgInteractorsPerBucket;
        public bool TrailsEnabled;
        public bool TrailSimulationActive;
        public int TrailDispatchCount;
        public int TrailMapResolution;
        public float TrailMapMemoryMiB;
        public float TrailActiveAreaM2;
        public bool TrailRecoveryActive;
        public int ComputeInteractors;
        public int ActiveTrailTiles;
        public long GcAllocBytesFrame;
        public int UniqueProcessedInteractors;
        public int OverflowTiles;
        public int DiscardedTileReferences;
        public int MaxInteractorsPerTile;
        public float AvgInteractorsPerTile;
        public int TotalTileReferences;
        public bool ApplicationFocused;
        public float StreamingTotalMs;
        public float StreamingSamplingMs;
        public float StreamingPackingMs;
        public float StreamingUploadMs;
        public int JobsInFlight;
        public int JobsCompleted;
        public int JobsCancelled;
        public long UploadedBytes;
        public int ChunksLoaded;
        public int ChunksUnloaded;
        public int GcGen0Count;
        public int BenchmarkBufferCapacity;
        public string CpuTimingRejectReason;
        public string GpuTimingRejectReason;
    }

    public const double MinPlausibleTimingMs = 0.0001d;
    public const double MaxPlausibleTimingMs = 1000.0d;
    public const string TimingRejectNone = "none";
    public const string TimingRejectNoSample = "no_sample";
    public const string TimingRejectNonFinite = "non_finite";
    public const string TimingRejectNonPositive = "non_positive";
    public const string TimingRejectAboveMaxPlausible = "above_max_plausible";

    public static bool TryValidateFrameTimingMs(bool hasSample, double rawMs, out float validMs, out string rejectReason)
    {
        if (!hasSample)
        {
            validMs = -1f;
            rejectReason = TimingRejectNoSample;
            return false;
        }
        if (double.IsNaN(rawMs) || double.IsInfinity(rawMs))
        {
            validMs = -1f;
            rejectReason = TimingRejectNonFinite;
            return false;
        }
        if (rawMs <= MinPlausibleTimingMs)
        {
            validMs = -1f;
            rejectReason = TimingRejectNonPositive;
            return false;
        }
        if (rawMs > MaxPlausibleTimingMs)
        {
            validMs = -1f;
            rejectReason = TimingRejectAboveMaxPlausible;
            return false;
        }
        validMs = (float)rawMs;
        rejectReason = TimingRejectNone;
        return true;
    }

    public struct PercentileSummary
    {
        public int TotalMeasuredSamples;
        public int WarmupFrames;
        public int SettleFramesUsed;
        public float SettleDurationMs;
        public int QueueAtMeasurementStart;
        public int MinPendingRequests;
        public int MaxPendingRequests;
        public int ZeroBladeFrames;
        public int ValidCpuSamples;
        public int RejectedCpuSamples;
        public int ValidGpuSamples;
        public int RejectedGpuSamples;
        public int RejectedGpuNoSample;
        public int RejectedGpuNonFinite;
        public int RejectedGpuNonPositive;
        public int RejectedGpuAboveMaxPlausible;
        public float CpuP50;
        public float CpuP95;
        public float GpuP50;
        public float GpuP95;
        public float WallP50;
        public float WallP95;
        public float PeakOwnMiB;
        public int DrawnBladesP50;
        public long EstimatedTrianglesP50;
        public int DrawCallsP50;
    }

    [Header("Referências")]
    [SerializeField] private GrassGenerationController _controller;
    [SerializeField] private Camera _targetCamera;

    [Header("Parâmetros do Percurso Repetível")]
    [SerializeField] private bool _runOnStart = false;
    [SerializeField] private int _warmupFrames = 20;
    [SerializeField] private int _framesPerSegment = 40;
    [SerializeField] private int _maxInitialSettleFrames = 2400;
    [SerializeField] private float _eyeHeight = 1.6f;
    [SerializeField] private float _pitchDegrees = 9f;
    [SerializeField] private float _segmentTravelMeters = 24f;
    [SerializeField] private float _teleportJumpMeters = 320f;
    [SerializeField] private string _outputSubfolder = "validation-course";

    private readonly List<FrameSample> _samples = new List<FrameSample>(256);
    private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
    private readonly Stopwatch _wallTimer = new Stopwatch();
    private readonly Stopwatch _settleTimer = new Stopwatch();

    private bool _isRunning;
    private bool _isSettlingInitialStreaming;
    private int _settleFramesRemaining;
    private int _settleFramesUsed;
    private float _settleDurationMs;
    private int _queueAtMeasurementStart;
    private int _stepIndex;
    private int _totalSteps;
    private Vector3 _originCenter;
    private Vector3 _cornerOrigin;
    private Terrain _terrain;
    private string _cliExportDirectory;
    private bool _quitOnComplete;
    private GrassLodBenchmarkRegime _activeLodRegime = GrassLodBenchmarkRegime.SceneDefault;
    private int _smoothLodOverride = -1; // -1 = default da cena, 0 = desligado, 1 = ligado
    private int _gpuCullingOverride = -1; // -1 = default da cena, 0 = CPU, 1 = GPU Compute
    private int _gpuOcclusionOverride = -1; // -1 = default da cena, 0 = OFF, 1 = ON
    private int _asyncStreamingOverride = -1; // -1 = default da cena, 0 = Síncrono, 1 = Jobs+Burst Assíncrono
    private int _trailsOverride = -1; // -1 = default da cena, 0 = desligado, 1 = ligado
    private int _trailResolutionOverride = -1;
    private int _enhancedLightingOverride = -1; // -1 = default da cena, 0 = pré-Sprint 14, 1 = Sprint 14 ON
    private int _maturityShapeOverride = -1; // -1 = default da cena, 0 = pré-Sprint 15, 1 = Sprint 15 ON
    private float _durationTargetSeconds = 0f;
    private readonly Stopwatch _durationTimer = new Stopwatch();
    private int _drainMaxFrames = 0;
    private bool _isDrainingAfterCourse = false;
    private int _drainFramesElapsed = 0;
    private int _drainInitialQueue = 0;
    private int _drainFinalQueue = 0;
    private float _drainDurationMs = 0f;
    private bool _drainCompleted = false;
    private readonly Stopwatch _drainTimer = new Stopwatch();
    private bool _trailsRecoveryOnly = false;
    private bool _trailsRecoveryCleaned = false;
    private int _benchmarkInteractorCount = 0;
    private bool _freezeCamera = false;
    private readonly List<GameObject> _benchmarkInteractors = new List<GameObject>(128);
    private ProfilerRecorder _gcAllocRecorder;

    public bool IsRunning => _isRunning;
    public bool IsCompleted => !_isRunning && _samples.Count > 0;
    public IReadOnlyList<FrameSample> Samples => _samples;
    public int SettleFramesUsed => _settleFramesUsed;
    public float SettleDurationMs => _settleDurationMs;
    public int QueueAtMeasurementStart => _queueAtMeasurementStart;
    public string LastExportDirectory { get; private set; }
    public GrassLodBenchmarkRegime ActiveLodRegime => _activeLodRegime;

    /// <summary>
    /// Configura um dos 4 regimes comparativos (mais 7 vs. 9 faixas) mantendo exatamente o mesmo
    /// alcance (fadeEnd = maxRenderDistance - 5 m) e a mesma densidade inicial (100% perto da câmera).
    /// </summary>
    public static void ApplyLodBenchmarkRegime(GrassGenerationController ctrl, GrassLodBenchmarkRegime regime)
    {
        if (ctrl == null || regime == GrassLodBenchmarkRegime.SceneDefault)
            return;

        float fadeEnd = Mathf.Max(20f, ctrl.DistanceFadeEnd);
        GrassLodSettings lod = ctrl.LodSettings;
        lod.Enabled = true;

        switch (regime)
        {
            case GrassLodBenchmarkRegime.ReferenceNoLod:
                lod.SetCustomBands(new[]
                {
                    new GrassLodBand(fadeEnd, densityFraction: 1f, geometryTier: 0, primaryBladeFraction: 1f, fillBladeFraction: 1f, residentDensityMultiplier: 1f, widthMultiplier: 1f)
                });
                break;

            case GrassLodBenchmarkRegime.GeometryOnly:
                lod.ApplyPreset(GrassLodPreset.LushField9Bands, fadeEnd, nearMultiplier: 1f);
                GrassLodBand[] geomBands = new GrassLodBand[lod.ActiveBandCount];
                for (int i = 0; i < geomBands.Length; i++)
                {
                    GrassLodBand b = lod.GetBand(i);
                    geomBands[i] = new GrassLodBand(b.MaxDistance, densityFraction: 1f, geometryTier: b.GeometryTier,
                        primaryBladeFraction: b.PrimaryBladeFraction, fillBladeFraction: b.FillBladeFraction,
                        residentDensityMultiplier: 1f, widthMultiplier: b.WidthMultiplier);
                }
                lod.SetCustomBands(geomBands);
                break;

            case GrassLodBenchmarkRegime.DensityOnly:
                lod.ApplyPreset(GrassLodPreset.LushField9Bands, fadeEnd, nearMultiplier: 1f);
                GrassLodBand[] densBands = new GrassLodBand[lod.ActiveBandCount];
                for (int i = 0; i < densBands.Length; i++)
                {
                    GrassLodBand b = lod.GetBand(i);
                    densBands[i] = new GrassLodBand(b.MaxDistance, densityFraction: b.DensityFraction, geometryTier: 0,
                        primaryBladeFraction: 1f, fillBladeFraction: 1f,
                        residentDensityMultiplier: b.ResidentDensityMultiplier, widthMultiplier: 1f);
                }
                lod.SetCustomBands(densBands);
                break;

            case GrassLodBenchmarkRegime.Both7Bands:
                lod.ApplyPreset(GrassLodPreset.ContinuousField7Bands, fadeEnd, nearMultiplier: 1f);
                break;

            case GrassLodBenchmarkRegime.Both9Bands:
                lod.ApplyPreset(GrassLodPreset.LushField9Bands, fadeEnd, nearMultiplier: 1f);
                break;
        }

        ctrl.SyncShaderProperties();
        ctrl.GenerateGrass();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapFromCommandLineIfRequested()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (args == null)
            return;

        bool runCourse = false;
        string requestedScene = null;
        bool quitAfter = false;
        string outputDir = null;
        int warmup = 20;
        int framesPerSeg = 40;
        int settleCap = 2400;
        GrassLodBenchmarkRegime lodRegime = GrassLodBenchmarkRegime.SceneDefault;
        int smoothOverride = -1;
        int gpuCullingOverride = -1;
        int gpuOcclusionOverride = -1;
        int asyncStreamingOverride = -1;
        int trailsOverride = -1;
        int trailResOverride = -1;
        int enhancedLightingOverride = -1;
        int maturityShapeOverride = -1;
        float durationTargetSec = 0f;
        int drainMaxFrames = 0;
        bool trailsRecoveryOnly = false;
        int benchmarkInteractors = 0;
        bool freezeCamera = false;

        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "-loadScene", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                requestedScene = args[++i];
            else if (string.Equals(args[i], "-grassValidationCourse", StringComparison.OrdinalIgnoreCase))
                runCourse = true;
            else if (string.Equals(args[i], "-courseQuit", StringComparison.OrdinalIgnoreCase))
                quitAfter = true;
            else if (string.Equals(args[i], "-courseOutput", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                outputDir = args[++i];
            else if (string.Equals(args[i], "-courseWarmup", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out warmup);
            else if (string.Equals(args[i], "-courseFrames", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out framesPerSeg);
            else if (string.Equals(args[i], "-courseSettle", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out settleCap);
            else if (string.Equals(args[i], "-lodRegime", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                Enum.TryParse(args[++i], ignoreCase: true, out lodRegime);
            else if (string.Equals(args[i], "-smoothLod", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out smoothOverride);
            else if (string.Equals(args[i], "-gpuCulling", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out gpuCullingOverride);
            else if (string.Equals(args[i], "-gpuOcclusion", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out gpuOcclusionOverride);
            else if (string.Equals(args[i], "-asyncStreaming", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out asyncStreamingOverride);
            else if (string.Equals(args[i], "-benchmarkInteractors", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out benchmarkInteractors);
            else if (string.Equals(args[i], "-trailsEnabled", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out trailsOverride);
            else if (string.Equals(args[i], "-trailResolution", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out trailResOverride);
            else if (string.Equals(args[i], "-enhancedLighting", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out enhancedLightingOverride);
            else if (string.Equals(args[i], "-maturityShape", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out maturityShapeOverride);
            else if (string.Equals(args[i], "-courseDurationSeconds", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                float.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out durationTargetSec);
            else if (string.Equals(args[i], "-courseDrainFrames", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                int.TryParse(args[++i], out drainMaxFrames);
            else if (string.Equals(args[i], "-trailsRecoveryOnly", StringComparison.OrdinalIgnoreCase))
                trailsRecoveryOnly = true;
            else if (string.Equals(args[i], "-courseFreezeCamera", StringComparison.OrdinalIgnoreCase))
                freezeCamera = true;
        }

        if (!runCourse)
            return;

        GameObject runnerGo = new GameObject("__GrassValidationCourse_CLI");
        DontDestroyOnLoad(runnerGo);
        GrassValidationCourse course = runnerGo.AddComponent<GrassValidationCourse>();
        course._cliExportDirectory = outputDir;
        course._quitOnComplete = quitAfter;
        course._activeLodRegime = lodRegime;
        course._smoothLodOverride = smoothOverride;
        course._gpuCullingOverride = gpuCullingOverride;
        course._gpuOcclusionOverride = gpuOcclusionOverride;
        course._asyncStreamingOverride = asyncStreamingOverride;
        course._trailsOverride = trailsOverride;
        course._trailResolutionOverride = trailResOverride;
        course._enhancedLightingOverride = enhancedLightingOverride;
        course._maturityShapeOverride = maturityShapeOverride;
        course._durationTargetSeconds = Mathf.Max(0f, durationTargetSec);
        course._drainMaxFrames = Mathf.Max(0, drainMaxFrames);
        course._trailsRecoveryOnly = trailsRecoveryOnly;
        course._benchmarkInteractorCount = Mathf.Clamp(benchmarkInteractors, 0, GrassInteractionManager.MaxComputeInteractors);
        course._freezeCamera = freezeCamera;
        course.Configure(null, null, warmupFrames: warmup, framesPerSegment: framesPerSeg, outputSubfolder: "devbuild-course", maxInitialSettleFrames: settleCap);
        // A demonstração troca de cena após o bootstrap. Vincule a câmera só na cena solicitada.
        if (!string.IsNullOrEmpty(requestedScene) && Application.CanStreamedLevelBeLoaded(requestedScene) &&
            !UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Equals(requestedScene, StringComparison.OrdinalIgnoreCase))
        {
            course._runOnStart = false;
            course.StartCoroutine(course.BeginWhenLoaded(requestedScene));
        }
        else course.BeginCourse();
    }

    private System.Collections.IEnumerator BeginWhenLoaded(string sceneName)
    {
        for (int frame = 0; frame < 300; frame++)
        {
            yield return null;
            if (!UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Equals(sceneName, StringComparison.OrdinalIgnoreCase))
                continue;
            BeginCourse();
            yield break;
        }
        UnityEngine.Debug.LogError($"Cena de validação não carregada: {sceneName}");
        if (_quitOnComplete) Application.Quit(1);
    }

    private void Start()
    {
        if (_runOnStart && !_isRunning)
        {
            BeginCourse(_controller, _targetCamera);
        }
    }

    public void Configure(
        GrassGenerationController controller,
        Camera targetCamera,
        int warmupFrames = 20,
        int framesPerSegment = 40,
        string outputSubfolder = "validation-course",
        int maxInitialSettleFrames = 90)
    {
        _controller = controller;
        _targetCamera = targetCamera;
        _warmupFrames = Mathf.Max(0, warmupFrames);
        _framesPerSegment = Mathf.Max(5, framesPerSegment);
        _maxInitialSettleFrames = Mathf.Max(0, maxInitialSettleFrames);
        _outputSubfolder = string.IsNullOrEmpty(outputSubfolder) ? "validation-course" : outputSubfolder;
    }

    public void BeginCourse(GrassGenerationController controller = null, Camera targetCamera = null)
    {
        if (controller != null) _controller = controller;
        if (targetCamera != null) _targetCamera = targetCamera;
        if (_controller == null) _controller = FindFirstObjectByType<GrassGenerationController>();
        if (_targetCamera == null) _targetCamera = Camera.main;

        _terrain = _controller != null ? _controller.TerrainInstance : FindFirstObjectByType<Terrain>();

        Vector3 tPos = _terrain != null ? _terrain.GetPosition() : Vector3.zero;
        Vector3 tSize = _terrain != null && _terrain.terrainData != null ? _terrain.terrainData.size : new Vector3(512f, 100f, 512f);

        float startX = tSize.x >= 512f ? tPos.x + 256f : tPos.x + tSize.x * 0.5f;
        float startZ = tSize.z >= 512f ? tPos.z + 64f : tPos.z + tSize.z * 0.25f;
        _originCenter = new Vector3(startX, SampleGroundY(startX, startZ) + _eyeHeight, startZ);

        // Esquina exata de 4 chunks contígua ao ponto inicial (sem teletransporte indesejado entre Retreat e ChunkBorderCrossing)
        float cornerX = tPos.x + Mathf.Round((startX - tPos.x) / 32f) * 32f;
        float cornerZ = tPos.z + Mathf.Round((startZ - tPos.z) / 32f) * 32f;
        cornerX = Mathf.Clamp(cornerX, tPos.x + 12f, tPos.x + tSize.x - 12f);
        cornerZ = Mathf.Clamp(cornerZ, tPos.z + 12f, tPos.z + tSize.z - 12f);
        _cornerOrigin = new Vector3(cornerX, SampleGroundY(cornerX, cornerZ) + _eyeHeight, cornerZ);

        if (_controller != null && _targetCamera != null)
        {
            _controller.SetReferenceCamera(_targetCamera);
        }

        if (_controller != null && _gpuCullingOverride >= 0)
            _controller.UseGpuComputeCulling = _gpuCullingOverride > 0;
        if (_controller != null && _gpuOcclusionOverride >= 0)
            _controller.UseGpuTerrainOcclusion = _gpuOcclusionOverride > 0;
        if (_controller != null && _asyncStreamingOverride >= 0)
            _controller.SetUseAsyncBurstStreaming(_asyncStreamingOverride > 0);
        if (_controller != null && _enhancedLightingOverride >= 0)
            _controller.SetEnhancedLightingEnabled(_enhancedLightingOverride > 0);
        if (_controller != null && _maturityShapeOverride >= 0)
            _controller.SetMaturityAndBladeShapeEnabled(_maturityShapeOverride > 0);

        if (_controller != null && _activeLodRegime != GrassLodBenchmarkRegime.SceneDefault)
        {
            if (_smoothLodOverride >= 0)
                _controller.LodSettings.SmoothLod.Enabled = _smoothLodOverride > 0;
            ApplyLodBenchmarkRegime(_controller, _activeLodRegime);
        }
        else if (_controller != null && _smoothLodOverride >= 0)
        {
            _controller.LodSettings.SmoothLod.Enabled = _smoothLodOverride > 0;
            _controller.SyncShaderProperties();
        }
        else if (_controller != null && !_controller.IsIndirectActive && _controller.ActiveChunks.Count == 0)
        {
            // Em cenas limpas sem malhas serializadas em disco (modo ChunkMeshes), regenera em runtime antes do percurso
            _controller.GenerateGrass();
        }

        _samples.Clear();
        int expectedSamples = _durationTargetSeconds > 0f
            ? Mathf.Max(2048, Mathf.CeilToInt(_durationTargetSeconds * 220f))
            : Mathf.Max(256, _framesPerSegment * 5 + 16);
        if (_samples.Capacity < expectedSamples)
            _samples.Capacity = expectedSamples;
        _isSettlingInitialStreaming = _maxInitialSettleFrames > 0 && _controller != null && _controller.EnableProximityStreaming;
        _settleFramesRemaining = _maxInitialSettleFrames;
        _settleFramesUsed = 0;
        _settleDurationMs = 0f;
        _queueAtMeasurementStart = 0;
        _stepIndex = -_warmupFrames;
        _totalSteps = _framesPerSegment * 5;
        _isRunning = true;
        _wallTimer.Restart();
        _durationTimer.Reset();
        if (_isSettlingInitialStreaming)
            _settleTimer.Restart();
        else
            _settleTimer.Reset();

        ApplyPoseForStep(0);
        if (_controller != null && _trailResolutionOverride > 0)
            _controller.SetTrailMapResolution(_trailResolutionOverride);
        if (_controller != null && _trailsOverride >= 0)
            _controller.SetInteractionTrailsEnabled(_trailsOverride > 0);
        if (_controller != null && _trailsRecoveryOnly)
            _controller.SetInteractionTrailsEnabled(true);
        _trailsRecoveryCleaned = false;
        SetupBenchmarkInteractors();
    }

    private void SetupBenchmarkInteractors()
    {
        CleanupBenchmarkInteractors();
        if (_controller == null || _targetCamera == null)
            return;

        int spawnCount = _trailsRecoveryOnly ? Mathf.Max(1, _benchmarkInteractorCount) : _benchmarkInteractorCount;
        if (spawnCount <= 0)
        {
            // Em câmera congelada, mantém _canInteract=true mesmo com N=0 para preservar
            // exatamente a mesma margem de culling e a mesma quantidade de folhas em N=0,1,4,8,16
            if (_freezeCamera)
                _controller.SetPlayerInteraction(null, true);
            return;
        }

        GrassInteractionManager.GlobalInteractionEnabled = true;
        for (int i = 0; i < spawnCount; i++)
        {
            GameObject go = new GameObject($"__BenchInteractor_{i}");
            var inter = go.AddComponent<GrassInteractor>();
            inter.Shape = (GrassInteractorShape)(i % 3);
            inter.Radius = 2.0f;
            inter.Strength = 1.8f;
            inter.SetExternalVelocity(new Vector3(4f, 0f, 2f));
            _benchmarkInteractors.Add(go);
        }
        UpdateBenchmarkInteractorPositions();
        _controller.SetPlayerInteraction(null, true);
    }

    private void UpdateBenchmarkInteractorPositions()
    {
        if (_benchmarkInteractors.Count == 0 || _targetCamera == null)
            return;

        Vector3 camPos = _targetCamera.transform.position;
        Vector3 fwd = _targetCamera.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        for (int i = 0; i < _benchmarkInteractors.Count; i++)
        {
            if (_benchmarkInteractors[i] == null) continue;
            // Distribui até 128 interatores em anéis no campo de visão (6 m .. 66 m) para testar contato 3D + tiles + LOD de interação
            int perRing = _benchmarkInteractors.Count > 16 ? 16 : 4;
            int ringIdx = i / perRing;
            int slotInRing = i % perRing;
            float ringDist = 6f + ringIdx * 7.5f;
            float lateral = (slotInRing - (perRing - 1) * 0.5f) * 3.8f;
            Vector3 p = camPos + fwd * ringDist + right * lateral;
            float y = _terrain != null ? _terrain.GetPosition().y + _terrain.SampleHeight(p) : 0f;
            _benchmarkInteractors[i].transform.position = new Vector3(p.x, y + 0.5f, p.z);
        }
    }

    private void CleanupBenchmarkInteractors()
    {
        for (int i = 0; i < _benchmarkInteractors.Count; i++)
        {
            if (_benchmarkInteractors[i] != null)
                Destroy(_benchmarkInteractors[i]);
        }
        _benchmarkInteractors.Clear();
    }

    private void OnEnable()
    {
        if (!_gcAllocRecorder.Valid)
            _gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
    }

    private void OnDestroy()
    {
        if (_gcAllocRecorder.Valid)
            _gcAllocRecorder.Dispose();
        CleanupBenchmarkInteractors();
    }

    private void LateUpdate()
    {
        if (!_isRunning || _targetCamera == null)
            return;

        double wallMs = _wallTimer.Elapsed.TotalMilliseconds;
        _wallTimer.Restart();

        // Mantém FrameTimingManager alimentado inclusive durante carga inicial e aquecimento
        FrameTimingManager.CaptureFrameTimings();

        if (_isSettlingInitialStreaming)
        {
            _settleFramesUsed++;
            _settleFramesRemaining--;
            int pending = _controller != null ? _controller.CullingStats.PendingLoadChunks : 0;
            if (pending == 0 || _settleFramesRemaining <= 0)
            {
                _settleTimer.Stop();
                _settleDurationMs = (float)_settleTimer.Elapsed.TotalMilliseconds;
                _isSettlingInitialStreaming = false;
                _queueAtMeasurementStart = pending;
            }
            return;
        }

        if (_isDrainingAfterCourse)
        {
            _drainFramesElapsed++;
            int pendingNow = _controller != null ? _controller.CullingStats.PendingLoadChunks : 0;
            int inFlightNow = (_controller != null && _controller.StreamingManager != null)
                ? _controller.StreamingManager.InFlightAsyncJobCount
                : 0;
            if ((pendingNow <= 0 && inFlightNow <= 0) || _drainFramesElapsed >= _drainMaxFrames)
            {
                _drainTimer.Stop();
                _drainFinalQueue = pendingNow;
                _drainDurationMs = (float)_drainTimer.Elapsed.TotalMilliseconds;
                _drainCompleted = pendingNow <= 0 && inFlightNow <= 0;
                _isDrainingAfterCourse = false;
                _isRunning = false;

                if (!string.IsNullOrEmpty(_cliExportDirectory) || _quitOnComplete)
                {
                    ExportCsvAndSummary(_cliExportDirectory);
                    if (_quitOnComplete)
                    {
                        Application.Quit(0);
                    }
                }
            }
            return;
        }

        if (_stepIndex == 0 && _samples.Count == 0 && _controller != null)
        {
            _queueAtMeasurementStart = _controller.CullingStats.PendingLoadChunks;
            if (_durationTargetSeconds > 0f)
                _durationTimer.Restart();
            if (_trailsRecoveryOnly && !_trailsRecoveryCleaned)
            {
                // Retira os interatores no início da janela medida para medir somente recuperação residual dos rastros
                CleanupBenchmarkInteractors();
                _trailsRecoveryCleaned = true;
            }
        }

        if (_stepIndex < 0 && _trailsRecoveryOnly)
        {
            UpdateBenchmarkInteractorPositions();
        }

        if (_stepIndex >= 0)
        {
            if (!_trailsRecoveryOnly)
                UpdateBenchmarkInteractorPositions();
            uint count = FrameTimingManager.GetLatestTimings(1, _frameTimings);
            bool validCpu = TryValidateFrameTimingMs(count > 0, count > 0 ? _frameTimings[0].cpuFrameTime : 0d, out float cpuMs, out string cpuRejectReason);
            bool validGpu = TryValidateFrameTimingMs(count > 0, count > 0 ? _frameTimings[0].gpuFrameTime : 0d, out float gpuMs, out string gpuRejectReason);

            CourseSegment seg = (CourseSegment)Mathf.Clamp((_stepIndex % Math.Max(1, _totalSteps)) / Math.Max(1, _framesPerSegment), 0, 4);
            GrassGenerationMetrics m = _controller != null ? _controller.LastGenerationMetrics : default;
            GrassCullingStats c = _controller != null ? _controller.CullingStats : default;

            int drawCalls = _controller != null
                ? (_controller.IsIndirectActive && _controller.IndirectRenderer != null
                    ? _controller.IndirectRenderer.LastDrawCallCount
                    : c.VisibleChunks)
                : 0;

            GrassIndirectRenderer ir = _controller != null && _controller.IsIndirectActive ? _controller.IndirectRenderer : null;
            GrassTrailMapSystem tm = _controller != null ? _controller.TrailMapSystem : null;
            GrassStreamingManager sm = _controller != null ? _controller.StreamingManager : null;
            GrassStreamingTimingStats smTimings = sm != null ? sm.LastFrameTimings : default;
            _samples.Add(new FrameSample
            {
                FrameIndex = _stepIndex,
                Segment = seg,
                CameraPosition = _targetCamera.transform.position,
                CameraEuler = _targetCamera.transform.eulerAngles,
                CpuFrameMs = cpuMs,
                HasValidCpuTiming = validCpu,
                GpuFrameMs = gpuMs,
                HasValidGpuTiming = validGpu,
                WallFrameMs = (float)wallMs,
                ResidentChunks = c.ResidentChunks,
                VisibleChunks = c.VisibleChunks,
                DrawnBlades = m.DrawnBlades,
                EstimatedTriangles = m.EstimatedDrawnTriangles,
                DrawCalls = drawCalls,
                OwnMemoryMiB = m.TotalOwnGeometryAndBuffersMiB,
                PendingRequests = c.PendingLoadChunks,
                ActiveInteractors = _controller != null ? _controller.ActiveInteractorCount : 0,
                AffectedChunks = ir != null ? ir.LastInteractionAffectedChunkCount : 0,
                AffectedChunksValid = ir == null || ir.LastInteractionAffectedChunkCountValid,
                AffectedSlices = ir != null ? ir.LastInteractionAffectedSliceCount : 0,
                InteractionBuckets = ir != null ? ir.LastInteractionBucketCount : 0,
                InteractionVegPct = ir != null ? ir.LastInteractionVegetationPercent : 0f,
                AvgInteractorsPerBucket = ir != null ? ir.LastAverageInteractorsPerActiveBucket : 0f,
                TrailsEnabled = _controller != null && _controller.EnableInteractionTrails,
                TrailSimulationActive = tm != null && tm.HasActiveTrails,
                TrailDispatchCount = tm != null && tm.LastStepDispatched ? 1 : 0,
                TrailMapResolution = tm != null && tm.IsInitialized ? tm.Resolution : 0,
                TrailMapMemoryMiB = tm != null && tm.IsInitialized ? (tm.EstimatedGpuMemoryBytes / (1024f * 1024f)) : 0f,
                TrailActiveAreaM2 = tm != null ? tm.ActiveTrailAreaM2 : 0f,
                TrailRecoveryActive = tm != null && tm.IsRecoveryOnlyActive,
                ComputeInteractors = _controller != null ? _controller.ActiveComputeInteractorCount : 0,
                ActiveTrailTiles = tm != null ? tm.ActiveTileCount : 0,
                GcAllocBytesFrame = _gcAllocRecorder.Valid ? _gcAllocRecorder.LastValue : -1L,
                UniqueProcessedInteractors = tm != null ? tm.UniqueProcessedInteractorCount : 0,
                OverflowTiles = tm != null ? tm.OverflowTileCount : 0,
                DiscardedTileReferences = tm != null ? tm.DiscardedTileInteractorReferences : 0,
                MaxInteractorsPerTile = tm != null ? tm.MaxInteractorsInSingleTile : 0,
                AvgInteractorsPerTile = tm != null ? tm.AverageInteractorsPerActiveTile : 0f,
                TotalTileReferences = tm != null ? tm.TotalTileReferences : 0,
                ApplicationFocused = Application.isFocused,
                StreamingTotalMs = smTimings.TotalMs,
                StreamingSamplingMs = smTimings.SamplingMs,
                StreamingPackingMs = smTimings.PackingMs,
                StreamingUploadMs = smTimings.GpuUploadMs,
                JobsInFlight = sm != null ? sm.InFlightAsyncJobCount : 0,
                JobsCompleted = sm != null ? sm.AsyncJobsCompletedTotal : 0,
                JobsCancelled = sm != null ? sm.DiscardedStaleJobCount : 0,
                UploadedBytes = sm != null ? sm.LastFrameUploadedBytes : 0L,
                ChunksLoaded = sm != null ? sm.LastFrameLoadedChunks : 0,
                ChunksUnloaded = sm != null ? sm.LastFrameUnloadedChunks : 0,
                GcGen0Count = GC.CollectionCount(0),
                BenchmarkBufferCapacity = _samples.Capacity,
                CpuTimingRejectReason = cpuRejectReason,
                GpuTimingRejectReason = gpuRejectReason
            });
        }

        _stepIndex++;
        bool finished = _durationTargetSeconds > 0f
            ? (_stepIndex > 0 && _durationTimer.IsRunning && _durationTimer.Elapsed.TotalSeconds >= _durationTargetSeconds)
            : (_stepIndex >= _totalSteps);
        if (finished)
        {
            _wallTimer.Stop();
            _durationTimer.Stop();

            if (_drainMaxFrames > 0)
            {
                _isDrainingAfterCourse = true;
                _drainFramesElapsed = 0;
                _drainInitialQueue = _controller != null ? _controller.CullingStats.PendingLoadChunks : 0;
                _drainFinalQueue = _drainInitialQueue;
                _drainCompleted = false;
                _drainTimer.Restart();
                return;
            }

            _isRunning = false;
            if (!string.IsNullOrEmpty(_cliExportDirectory) || _quitOnComplete)
            {
                ExportCsvAndSummary(_cliExportDirectory);
                if (_quitOnComplete)
                {
                    Application.Quit(0);
                }
            }
            return;
        }

        if (!_freezeCamera)
            ApplyPoseForStep(Mathf.Max(0, _stepIndex % Math.Max(1, _totalSteps)));
    }

    public void ApplyPoseForStep(int step)
    {
        if (_targetCamera == null)
            return;

        int segIdx = Mathf.Clamp(step / _framesPerSegment, 0, 4);
        int localIdx = step % _framesPerSegment;
        float t = _framesPerSegment > 1 ? localIdx / (float)(_framesPerSegment - 1) : 0f;

        Vector3 pos = _originCenter;
        Quaternion rot = Quaternion.Euler(_pitchDegrees, 0f, 0f);

        switch ((CourseSegment)segIdx)
        {
            case CourseSegment.Approach:
                pos = new Vector3(_originCenter.x, 0f, _originCenter.z + t * _segmentTravelMeters);
                rot = Quaternion.Euler(_pitchDegrees, 0f, 0f);
                break;

            case CourseSegment.Retreat:
                pos = new Vector3(_originCenter.x, 0f, _originCenter.z + (1f - t) * _segmentTravelMeters);
                rot = Quaternion.Euler(_pitchDegrees, 0f, 0f);
                break;

            case CourseSegment.ChunkBorderCrossing:
                float diag = Mathf.Lerp(-8f, 8f, t);
                pos = new Vector3(_cornerOrigin.x + diag, 0f, _cornerOrigin.z + diag);
                rot = Quaternion.Euler(_pitchDegrees, 45f, 0f);
                break;

            case CourseSegment.Turn360:
                pos = new Vector3(_cornerOrigin.x, 0f, _cornerOrigin.z);
                rot = Quaternion.Euler(_pitchDegrees, t * 360f, 0f);
                break;

            case CourseSegment.Teleport:
                Vector3 tPos = _terrain != null ? _terrain.GetPosition() : Vector3.zero;
                Vector3 tSize = _terrain != null && _terrain.terrainData != null ? _terrain.terrainData.size : new Vector3(512f, 100f, 512f);
                float jumpX = Mathf.Clamp(_originCenter.x + _teleportJumpMeters * 0.7f, tPos.x + 8f, tPos.x + tSize.x - 8f);
                float jumpZ = Mathf.Clamp(_originCenter.z + _teleportJumpMeters * 0.7f, tPos.z + 8f, tPos.z + tSize.z - 8f);
                pos = new Vector3(jumpX, 0f, jumpZ);
                rot = Quaternion.Euler(_pitchDegrees, 180f, 0f);
                break;
        }

        pos.y = SampleGroundY(pos.x, pos.z) + _eyeHeight;
        _targetCamera.transform.SetPositionAndRotation(pos, rot);
    }

    public string ExportCsvAndSummary(string absoluteOutputDir = null)
    {
        string dir = !string.IsNullOrEmpty(absoluteOutputDir)
            ? absoluteOutputDir
            : Path.Combine(Application.persistentDataPath, _outputSubfolder);
        Directory.CreateDirectory(dir);
        LastExportDirectory = dir;

        CultureInfo inv = CultureInfo.InvariantCulture;
        StringBuilder csv = new StringBuilder(16384);
        csv.AppendLine("frame,segment,cam_x,cam_y,cam_z,cpu_ms,cpu_valid,gpu_ms,gpu_valid,wall_ms,resident_chunks,visible_chunks,drawn_blades,est_triangles,draw_calls,own_mib,pending_requests,active_interactors,affected_chunks,affected_slices,interaction_buckets,interaction_veg_pct,avg_interactors_per_bucket,trails_enabled,trail_simulation_active,trail_dispatch_count,trail_map_resolution,trail_map_memory_mib,trail_active_area,trail_recovery_active,compute_interactors,active_trail_tiles,gc_alloc_bytes_frame,unique_processed_interactors,overflow_tiles,discarded_tile_references,max_interactors_per_tile,avg_interactors_per_tile,total_tile_references,application_focused,streaming_total_ms,streaming_sampling_ms,streaming_packing_ms,streaming_upload_ms,jobs_in_flight,jobs_completed,jobs_cancelled,uploaded_bytes,chunks_loaded,chunks_unloaded,gc_gen0_count,benchmark_buffer_capacity,gpu_reject_reason");
        int maxObservedInteractors = 0;
        int maxObservedComputeInteractors = 0;
        int maxActiveTrailTiles = 0;
        int maxUniqueProcessed = 0;
        int maxOverflowTiles = 0;
        int maxDiscardedRefs = 0;
        int maxPerTile = 0;
        int totalTrailDispatches = 0;
        int totalTrailRecoveryFrames = 0;
        long gcAllocSum = 0L;
        int gcAllocValidCount = 0;
        for (int i = 0; i < _samples.Count; i++)
        {
            FrameSample s = _samples[i];
            if (s.ActiveInteractors > maxObservedInteractors) maxObservedInteractors = s.ActiveInteractors;
            if (s.ComputeInteractors > maxObservedComputeInteractors) maxObservedComputeInteractors = s.ComputeInteractors;
            if (s.ActiveTrailTiles > maxActiveTrailTiles) maxActiveTrailTiles = s.ActiveTrailTiles;
            if (s.UniqueProcessedInteractors > maxUniqueProcessed) maxUniqueProcessed = s.UniqueProcessedInteractors;
            if (s.OverflowTiles > maxOverflowTiles) maxOverflowTiles = s.OverflowTiles;
            if (s.DiscardedTileReferences > maxDiscardedRefs) maxDiscardedRefs = s.DiscardedTileReferences;
            if (s.MaxInteractorsPerTile > maxPerTile) maxPerTile = s.MaxInteractorsPerTile;
            if (s.GcAllocBytesFrame >= 0L) { gcAllocSum += s.GcAllocBytesFrame; gcAllocValidCount++; }
            totalTrailDispatches += s.TrailDispatchCount;
            if (s.TrailRecoveryActive) totalTrailRecoveryFrames++;
            string cpuStr = s.HasValidCpuTiming ? s.CpuFrameMs.ToString("F3", inv) : "";
            string gpuStr = s.HasValidGpuTiming ? s.GpuFrameMs.ToString("F3", inv) : "";
            string affectedChunksStr = s.AffectedChunksValid ? s.AffectedChunks.ToString(inv) : "N/A";
            csv.AppendFormat(
                inv,
                "{0},{1},{2:F3},{3:F3},{4:F3},{5},{6},{7},{8},{9:F3},{10},{11},{12},{13},{14},{15:F3},{16},{17},{18},{19},{20},{21:F2},{22:F2},{23},{24},{25},{26},{27:F2},{28:F1},{29},{30},{31},{32},{33},{34},{35},{36},{37:F2},{38},{39},{40:F3},{41:F3},{42:F3},{43:F3},{44},{45},{46},{47},{48},{49},{50},{51},{52}\n",
                s.FrameIndex, s.Segment,
                s.CameraPosition.x, s.CameraPosition.y, s.CameraPosition.z,
                cpuStr, s.HasValidCpuTiming ? 1 : 0,
                gpuStr, s.HasValidGpuTiming ? 1 : 0,
                s.WallFrameMs,
                s.ResidentChunks, s.VisibleChunks, s.DrawnBlades, s.EstimatedTriangles, s.DrawCalls, s.OwnMemoryMiB, s.PendingRequests,
                s.ActiveInteractors, affectedChunksStr, s.AffectedSlices, s.InteractionBuckets, s.InteractionVegPct, s.AvgInteractorsPerBucket,
                s.TrailsEnabled ? 1 : 0, s.TrailSimulationActive ? 1 : 0, s.TrailDispatchCount, s.TrailMapResolution, s.TrailMapMemoryMiB, s.TrailActiveAreaM2, s.TrailRecoveryActive ? 1 : 0,
                s.ComputeInteractors, s.ActiveTrailTiles, s.GcAllocBytesFrame,
                s.UniqueProcessedInteractors, s.OverflowTiles, s.DiscardedTileReferences, s.MaxInteractorsPerTile, s.AvgInteractorsPerTile, s.TotalTileReferences,
                s.ApplicationFocused ? 1 : 0, s.StreamingTotalMs, s.StreamingSamplingMs, s.StreamingPackingMs, s.StreamingUploadMs,
                s.JobsInFlight, s.JobsCompleted, s.JobsCancelled, s.UploadedBytes, s.ChunksLoaded, s.ChunksUnloaded, s.GcGen0Count, s.BenchmarkBufferCapacity,
                string.IsNullOrEmpty(s.GpuTimingRejectReason) ? TimingRejectNone : s.GpuTimingRejectReason
            );
        }
        File.WriteAllText(Path.Combine(dir, "course-frames.csv"), csv.ToString(), Encoding.UTF8);

        int expectedLive = Mathf.Min(_benchmarkInteractorCount, GrassInteractionManager.MaxGpuInteractors);
        bool interactorCheckValid = _trailsRecoveryOnly
            ? totalTrailRecoveryFrames > 0
            : (_benchmarkInteractorCount <= 0 || (maxObservedInteractors >= expectedLive && maxObservedComputeInteractors >= _benchmarkInteractorCount));
        if (!interactorCheckValid)
        {
            UnityEngine.Debug.LogError($"[GrassValidationCourse] Benchmark INVÁLIDO: esperado interactors={_benchmarkInteractorCount} (recoveryOnly={_trailsRecoveryOnly}), observado live={maxObservedInteractors}, compute={maxObservedComputeInteractors}, recoveryFrames={totalTrailRecoveryFrames}.");
        }

        PercentileSummary stats = ComputePercentiles(_samples, _warmupFrames, _settleFramesUsed, _queueAtMeasurementStart, _settleDurationMs);
        StringBuilder summary = new StringBuilder(2048);
        summary.AppendLine("# Resumo do Percurso de Validação");
        summary.AppendLine($"- Cena: `{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}` | Regime LOD: `{_activeLodRegime}`");
        summary.AppendLine($"- Unity: `{Application.unityVersion}` | Build: `{(UnityEngine.Debug.isDebugBuild ? "Development" : "Editor/Release")}` | API: `{SystemInfo.graphicsDeviceType}`");
        summary.AppendLine($"- GPU: `{SystemInfo.graphicsDeviceName}` | Resolução: `{Screen.width}x{Screen.height}` | Estabilização inicial: `{stats.SettleFramesUsed}` quadros (`{stats.SettleDurationMs:F1} ms`, fila ao iniciar: `{stats.QueueAtMeasurementStart}`) | Aquecimento: `{stats.WarmupFrames}` quadros | Medidos: `{stats.TotalMeasuredSamples}` quadros");
        summary.AppendLine(stats.ValidCpuSamples > 0
            ? $"- CPU FrameTiming p50 / p95: `{stats.CpuP50:F2} / {stats.CpuP95:F2} ms` (`{stats.ValidCpuSamples}/{stats.TotalMeasuredSamples}` amostras válidas)"
            : $"- CPU FrameTiming: `Indisponível (0/{stats.TotalMeasuredSamples} amostras válidas)`");
        summary.AppendLine(stats.ValidGpuSamples > 0
            ? $"- GPU FrameTiming p50 / p95 (sem ReadPixels): `{stats.GpuP50:F2} / {stats.GpuP95:F2} ms` (`{stats.ValidGpuSamples}/{stats.TotalMeasuredSamples}` válidas; rejeitadas=`{stats.RejectedGpuSamples}` [no_sample=`{stats.RejectedGpuNoSample}`, non_finite=`{stats.RejectedGpuNonFinite}`, non_positive=`{stats.RejectedGpuNonPositive}`, above_max=`{stats.RejectedGpuAboveMaxPlausible}`])"
            : $"- GPU FrameTiming: `Indisponível (0/{stats.TotalMeasuredSamples} válidas; rejeitadas={stats.RejectedGpuSamples})`");
        summary.AppendLine($"- Frame Wall p50 / p95: `{stats.WallP50:F2} / {stats.WallP95:F2} ms`");
        summary.AppendLine($"- Folhas desenhadas p50: `{stats.DrawnBladesP50:N0}` | Quadros com 0 folhas: `{stats.ZeroBladeFrames}` | Triângulos estimados p50: `{stats.EstimatedTrianglesP50:N0}` | Draw Calls p50: `{stats.DrawCallsP50}` | Pico próprio: `{stats.PeakOwnMiB:F2} MiB` | Fila mín./máx.: `{stats.MinPendingRequests} / {stats.MaxPendingRequests}`");
        string gcAvgStr = gcAllocValidCount > 0 ? $"{(gcAllocSum / (double)gcAllocValidCount):F0} B/frame" : "N/A";
        summary.AppendLine($"- Interação & Rastros: max_live=`{maxObservedInteractors}` | max_compute=`{maxObservedComputeInteractors}` | max_unique_proc=`{maxUniqueProcessed}` | max_per_tile=`{maxPerTile}` | overflow_tiles=`{maxOverflowTiles}` | discarded_refs=`{maxDiscardedRefs}` | max_active_tiles=`{maxActiveTrailTiles}/{GrassTrailMapSystem.TotalTileCount}` | trail_dispatches=`{totalTrailDispatches}/{_samples.Count}` | GC_frame_avg=`{gcAvgStr}` | validação=`{(interactorCheckValid ? "VÁLIDA" : "INVÁLIDA")}`");
        if (_drainMaxFrames > 0)
        {
            summary.AppendLine($"- Drenagem estacionária pós-percurso: fila_inicial=`{_drainInitialQueue}` -> fila_final=`{_drainFinalQueue}` | quadros=`{_drainFramesElapsed}/{_drainMaxFrames}` | tempo=`{_drainDurationMs:F1} ms` | concluída=`{(_drainCompleted ? "SIM" : "NÃO")}`");
        }

        summary.AppendLine();
        summary.AppendLine("## Quebra por trecho");
        summary.AppendLine("| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |");
        summary.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        List<FrameSample> segBuf = new List<FrameSample>(_framesPerSegment);
        for (int sIdx = 0; sIdx < 5; sIdx++)
        {
            CourseSegment seg = (CourseSegment)sIdx;
            segBuf.Clear();
            for (int i = 0; i < _samples.Count; i++)
            {
                if (_samples[i].Segment == seg)
                    segBuf.Add(_samples[i]);
            }
            PercentileSummary segStats = ComputePercentiles(segBuf, 0);
            string cpuCell = segStats.ValidCpuSamples > 0 ? $"{segStats.CpuP50:F2} / {segStats.CpuP95:F2}" : "Indisp.";
            string gpuCell = segStats.ValidGpuSamples > 0 ? $"{segStats.GpuP50:F2} / {segStats.GpuP95:F2}" : "Indisp.";
            summary.AppendLine($"| {seg} | {segStats.TotalMeasuredSamples} | {segStats.ValidCpuSamples} | {cpuCell} | {segStats.ValidGpuSamples} | {gpuCell} | {segStats.WallP50:F2} / {segStats.WallP95:F2} | {segStats.DrawnBladesP50:N0} | {segStats.ZeroBladeFrames} | {segStats.MinPendingRequests} / {segStats.MaxPendingRequests} |");
        }

        File.WriteAllText(Path.Combine(dir, "course-summary.md"), summary.ToString(), Encoding.UTF8);
        return dir;
    }

    /// <summary>
    /// Calcula percentis p50 e p95 descartando rigorosamente amostras indisponíveis de CPU/GPU
    /// (nunca inclui zeros sintéticos no cálculo dos percentis).
    /// </summary>
    public static PercentileSummary ComputePercentiles(
        IReadOnlyList<FrameSample> samples,
        int warmupFrames = 0,
        int settleFramesUsed = 0,
        int queueAtMeasurementStart = 0,
        float settleDurationMs = 0f)
    {
        PercentileSummary res = new PercentileSummary
        {
            WarmupFrames = warmupFrames,
            SettleFramesUsed = settleFramesUsed,
            SettleDurationMs = settleDurationMs,
            QueueAtMeasurementStart = queueAtMeasurementStart
        };
        if (samples == null || samples.Count == 0)
            return res;

        int n = samples.Count;
        res.TotalMeasuredSamples = n;
        res.MinPendingRequests = int.MaxValue;

        List<float> validCpu = new List<float>(n);
        List<float> validGpu = new List<float>(n);
        float[] wall = new float[n];
        int[] blades = new int[n];
        long[] tris = new long[n];
        int[] drawCalls = new int[n];

        for (int i = 0; i < n; i++)
        {
            FrameSample s = samples[i];
            if (s.HasValidCpuTiming && !float.IsNaN(s.CpuFrameMs) && !float.IsInfinity(s.CpuFrameMs) &&
                s.CpuFrameMs > (float)MinPlausibleTimingMs && s.CpuFrameMs <= (float)MaxPlausibleTimingMs)
            {
                validCpu.Add(s.CpuFrameMs);
            }
            else
            {
                res.RejectedCpuSamples++;
            }

            if (s.HasValidGpuTiming && !float.IsNaN(s.GpuFrameMs) && !float.IsInfinity(s.GpuFrameMs) &&
                s.GpuFrameMs > (float)MinPlausibleTimingMs && s.GpuFrameMs <= (float)MaxPlausibleTimingMs)
            {
                validGpu.Add(s.GpuFrameMs);
            }
            else
            {
                res.RejectedGpuSamples++;
                if (s.GpuTimingRejectReason == TimingRejectNoSample) res.RejectedGpuNoSample++;
                else if (s.GpuTimingRejectReason == TimingRejectNonFinite || float.IsNaN(s.GpuFrameMs) || float.IsInfinity(s.GpuFrameMs)) res.RejectedGpuNonFinite++;
                else if (s.GpuTimingRejectReason == TimingRejectAboveMaxPlausible || s.GpuFrameMs > (float)MaxPlausibleTimingMs) res.RejectedGpuAboveMaxPlausible++;
                else res.RejectedGpuNonPositive++;
            }

            wall[i] = s.WallFrameMs;
            blades[i] = s.DrawnBlades;
            tris[i] = s.EstimatedTriangles;
            drawCalls[i] = s.DrawCalls;
            if (s.DrawnBlades == 0) res.ZeroBladeFrames++;
            if (s.OwnMemoryMiB > res.PeakOwnMiB) res.PeakOwnMiB = s.OwnMemoryMiB;
            if (s.PendingRequests < res.MinPendingRequests) res.MinPendingRequests = s.PendingRequests;
            if (s.PendingRequests > res.MaxPendingRequests) res.MaxPendingRequests = s.PendingRequests;
        }
        if (res.MinPendingRequests == int.MaxValue) res.MinPendingRequests = 0;

        res.ValidCpuSamples = validCpu.Count;
        res.ValidGpuSamples = validGpu.Count;

        if (validCpu.Count > 0)
        {
            validCpu.Sort();
            res.CpuP50 = PickPercentile(validCpu, 0.50f);
            res.CpuP95 = PickPercentile(validCpu, 0.95f);
        }

        if (validGpu.Count > 0)
        {
            validGpu.Sort();
            res.GpuP50 = PickPercentile(validGpu, 0.50f);
            res.GpuP95 = PickPercentile(validGpu, 0.95f);
        }

        Array.Sort(wall);
        Array.Sort(blades);
        Array.Sort(tris);
        Array.Sort(drawCalls);

        int i50 = Mathf.Clamp(Mathf.CeilToInt(n * 0.50f) - 1, 0, n - 1);
        int i95 = Mathf.Clamp(Mathf.CeilToInt(n * 0.95f) - 1, 0, n - 1);
        res.WallP50 = wall[i50];
        res.WallP95 = wall[i95];
        res.DrawnBladesP50 = blades[i50];
        res.EstimatedTrianglesP50 = tris[i50];
        res.DrawCallsP50 = drawCalls[i50];
        return res;
    }

    private static float PickPercentile(List<float> sorted, float q)
    {
        int idx = Mathf.Clamp(Mathf.CeilToInt(sorted.Count * q) - 1, 0, sorted.Count - 1);
        return sorted[idx];
    }

    private float SampleGroundY(float worldX, float worldZ)
    {
        if (_terrain != null && _terrain.terrainData != null)
        {
            return _terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + _terrain.GetPosition().y;
        }
        return 0f;
    }
}
