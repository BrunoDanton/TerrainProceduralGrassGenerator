using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;

/// <summary>
/// Orquestrador principal responsável por configurações, ciclo de vida seguro das meshes,
/// paletas de cor em tempo real (LUT 256×N + MaterialPropertyBlock por terreno), distribuição por tufos,
/// instancing indireto (16 B / 32 B), LOD de densidade/geometria, streaming por proximidade e prévia local.
/// </summary>
[RequireComponent(typeof(Terrain))]
public class GrassGenerationController : MonoBehaviour
{
    public const string GrassContainerName = "GrassContainer";
    private static readonly Vector4 DisabledInteractionPos = new Vector4(0f, -1e6f, 0f, 0f);
    public const string GrassPreviewContainerName = "__GrassLocalPreview_Temp";

    [Header("Configurações Base")]
    [SerializeField] private List<GrassLayerConfig> _grassLayersList = new List<GrassLayerConfig>();
    [SerializeField] private List<BladeType> _bladeTypesList = new List<BladeType>();

    [SerializeField] private GrassDistributionMode _distributionMode = GrassDistributionMode.LegacyIndividual;
    [SerializeField] private GrassDistributionVersion _distributionVersion = GrassDistributionVersion.LegacyV1;
    [SerializeField] private float _targetBladesPerSquareMeter = 12f;
    [SerializeField] private int _chunkSize = 32;
    [SerializeField] private int _grassDensity = 1;
    [SerializeField] private float _leafDispersion = 1f;
    [SerializeField] private int _maxVerticesPerChunk = 60000;

    [Header("Modo de Renderização e Memória")]
    [SerializeField] private GrassRenderingMode _renderingMode = GrassRenderingMode.ChunkMeshes;
    [SerializeField] private GrassInstanceFormat _instanceFormat = GrassInstanceFormat.Full32Bytes;
    [SerializeField] private float _memoryBudgetMiB = 500f;
    [SerializeField] private bool _useFixedSeed = true;
    [SerializeField] private int _randomSeed = 1337;
    [SerializeField] private bool _markRuntimeMeshesNoLongerReadable = true;
    [SerializeField] private bool _autoGenerateChunkMeshesOnStart = true;

    [Header("Streaming por Proximidade (Modo Indireto)")]
    [SerializeField] private bool _enableProximityStreaming = false;
    [SerializeField] private bool _useAsyncBurstStreaming = true;
    [SerializeField] private float _streamingPreloadRadius = 128f;
    [SerializeField] private float _streamingUnloadRadius = 160f;
    [SerializeField] private float _streamingMaxBuildMsPerFrame = 2f;
    [SerializeField] private float _streamingMaxUploadMiBPerFrame = 4f;
    [SerializeField] private bool _enableNearSubcells = true;
    [Range(4f, 40f)] [SerializeField] private float _nearSubcell4mRadius = 15f;
    [Range(8f, 100f)] [SerializeField] private float _nearSubcell8mRadius = 40f;
    [Range(0f, 2f)] [SerializeField] private float _streamingLookAheadSeconds = 0.6f;
    [Range(0f, 40f)] [SerializeField] private float _streamingRearCoverageRadius = 16f;

    [Header("Culling e Performance")]
    [SerializeField] private bool _shouldUseDistanceCulling = true;
    [SerializeField] private float _maxRenderDistance = 95f;
    [SerializeField] private bool _shouldUseFrustumCulling = true;
    [SerializeField] private bool _useGpuComputeCulling = false;
    [SerializeField] private bool _useGpuTerrainOcclusion = false;
    [SerializeField] private float _frustumPadding = 2f;
    [SerializeField] private GrassDistanceMetric _distanceMetric = GrassDistanceMetric.Distance3D;

    [Header("LOD de Densidade e Geometria")]
    [SerializeField] private GrassLodSettings _lodSettings = new GrassLodSettings();

    [Header("Largura Adaptativa, Curvatura e Torção")]
    [SerializeField] private bool _widthCompensationEnabled = false;
    [Range(1f, 2.5f)] [SerializeField] private float _maxWidthMultiplier = 2.5f;
    [Range(0f, 0.8f)] [SerializeField] private float _bladeCurvatureStrength = 0f;
    [Range(0f, 1f)] [SerializeField] private float _bladeCurvatureVariation = 0.35f;
    [Range(0f, 120f)] [SerializeField] private float _bladeTwistDegrees = 0f;
    [Range(0f, 1f)] [SerializeField] private float _bladeTwistVariation = 0.35f;

    [Header("Fade de Geometria por Distância")]
    [SerializeField] private bool _isDistanceFadeEnabled = true;
    [SerializeField] private float _distanceFadeStart = 50f;
    [SerializeField] private float _distanceFadeEnd = 90f;
    [Range(0f, 5f)] [SerializeField] private float _distanceFadeVariation = 4f;

    [Header("Aparência e Cores")]
    [SerializeField] private GrassColorSourceMode _colorSourceMode = GrassColorSourceMode.Legacy;
    [SerializeField] private float _regionalVariationScale = 12f;
    [SerializeField] private Color _globalGrassTint = Color.white;
    [Range(0f, 2f)] [SerializeField] private float _globalGrassIntensity = 1f;
    [Range(0f, 2f)] [SerializeField] private float _globalGrassSaturation = 1f;

    [Header("Integração com o Terreno • Raiz e Cor")]
    [Range(0f, 1f)] [SerializeField] private float _rootBlendStrength = 1f;
    [Range(0f, 1f)] [SerializeField] private float _rootBlendHeight = 0.4f;
    [SerializeField] private float _colorBlendStart = 30f;
    [SerializeField] private float _colorBlendEnd = 90f;
    [Range(0f, 1f)] [SerializeField] private float _distanceColorBlendStrength = 1f;
    [Range(0f, 1f)] [SerializeField] private float _rootNormalBlendStrength = 0.6f;
    [Range(0f, 1f)] [SerializeField] private float _distanceNormalBlendStrength = 1f;
    [SerializeField] private Color _fallbackGrassColor = new Color(0.28f, 0.48f, 0.18f, 1f);

    [Header("Terrain Color Map")]
    [SerializeField] private TerrainColorMapResolution _terrainColorMapResolution = TerrainColorMapResolution.Res2048;
    [SerializeField] private Texture2D _terrainColorMap;
    [SerializeField] private bool _generateTerrainNormalMap = true;
    [SerializeField] private Texture2D _terrainNormalMap;

    [Header("Campo Contínuo • Cobertura e Terreno")]
    [SerializeField] private bool _continuousFieldEnabled = false;
    [Range(0f, 1f)] [SerializeField] private float _groundCoverageStrength = 0.85f;
    [Range(0f, 1f)] [SerializeField] private float _groundPaletteInfluence = 0.85f;
    [Range(0f, 1f)] [SerializeField] private float _nearGroundCoverageWeight = 0.35f;
    [SerializeField] private TerrainColorMapResolution _coverageMapResolution = TerrainColorMapResolution.Res1024;
    [SerializeField] private Texture2D _grassCoverageMap;
    [SerializeField] private Texture2D _grassMeanColorMap;
    [SerializeField] private bool _applyContinuousTerrainMaterial = false;
    [SerializeField] private Material _originalTerrainMaterial;
    [SerializeField] private Material _continuousTerrainMaterial;

    [Header("Iluminação, Translucência e Oclusão (Sprint 14)")]
    [SerializeField] private bool _enableEnhancedLighting = true;
    [Range(0f, 2f)] [SerializeField] private float _translucencyIntensity = 1.0f;
    [Range(1f, 8f)] [SerializeField] private float _translucencyPower = 3.2f;
    [SerializeField] private Color _translucencyTint = new Color(0.88f, 0.96f, 0.48f, 1f);
    [Range(0f, 1f)] [SerializeField] private float _ambientOcclusionStrength = 0.65f;
    [Range(0f, 2f)] [SerializeField] private float _anisotropicIntensity = 1.0f;
    [Range(-0.5f, 0.5f)] [SerializeField] private float _anisotropicShift = 0.15f;

    [Header("Forma e Maturidade das Folhas (Sprint 15)")]
    [SerializeField] private bool _enableMaturityAndBladeShape = true;
    [Range(0f, 1f)] [SerializeField] private float _bladeVFoldStrength = 0.55f;
    [Range(0f, 1f)] [SerializeField] private float _bladeMidribNormalStrength = 0.60f;
    [Range(0f, 1f)] [SerializeField] private float _bladeWidthProfileStrength = 0.65f;
    [Range(0f, 1f)] [SerializeField] private float _bladeTipWeightStrength = 0.50f;
    [Range(0f, 1f)] [SerializeField] private float _maturityColorStrength = 0.75f;

    [Header("Diagnóstico")]
    [SerializeField] private GrassDebugVisualizationMode _debugVisualizationMode = GrassDebugVisualizationMode.None;
    [SerializeField] private bool _showChunkBoundsGizmos = false;
    [SerializeField] private bool _showDistanceRangesGizmos = true;

    [Header("Vento e Interação")]
    [SerializeField] private bool _isWindEnabled = true;
    [SerializeField] private bool _canInteract = false;
    [SerializeField] private Transform _playerTransform;

    [Header("Materiais")]
    [SerializeField] private Material _grassMaterial;
    [SerializeField] private Material _indirectGrassMaterial;
    [SerializeField] private Material _interactionFadeMaterial;

    [Header("Configurações de Vento")]
    [SerializeField] private float _windSpeed = 1f;
    [SerializeField] private float _windStrength = 0.5f;
    [SerializeField] private float _windDirection = 45f;
    [SerializeField] private float _windTurbulence = 0.3f;

    [Header("Configurações de Interação (Flexão Física)")]
    [SerializeField] private float _interactionRadius = 1.5f;
    [SerializeField] private float _interactionStrength = 1f;
    [Range(10f, 88f)] [SerializeField] private float _interactionMaxBendAngle = 75f;
    [Range(0.5f, 5f)] [SerializeField] private float _interactionFalloff = 2f;
    [Range(0f, 1f)] [SerializeField] private float _interactionRootStiffness = 0.8f;
    [Range(0f, 0.5f)] [SerializeField] private float _interactionCompression = 0.15f;

    [Header("Rastros Temporários e Recuperação Elástica (Sprint 12)")]
    [SerializeField] private bool _enableInteractionTrails = true;
    [Range(0f, 3f)] [SerializeField] private float _trailStrength = 1.0f;
    [Range(64, 1024)] [SerializeField] private int _trailMapResolution = GrassTrailMapSystem.DefaultResolution;
    [Range(32f, 256f)] [SerializeField] private float _trailMapWorldSize = GrassTrailMapSystem.DefaultWorldSizeMeters;
    [Range(0.3f, 2.5f)] [SerializeField] private float _trailMaxDeformation = GrassTrailMapSystem.DefaultMaxTrailMagnitude;
    [Range(0f, 2.5f)] [SerializeField] private float _trailTrampleRate = GrassTrailMapSystem.DefaultTrampleAccumRate;

    [Header("LOD de Interação (Sprint 13)")]
    [Range(10f, 100f)] [SerializeField] private float _interactionLodFullDistance = 35f;
    [Range(20f, 150f)] [SerializeField] private float _interactionLodTrailOnlyDistance = 75f;
    [Range(30f, 200f)] [SerializeField] private float _interactionLodMaxDistance = 110f;

    [Header("Distribuição e Ruído")]
    [SerializeField] private GrassNoiseSpaceMode _noiseSpaceMode = GrassNoiseSpaceMode.NormalizedLegacy;
    [SerializeField] private float _perlinNoiseScale = 0.1f;
    [SerializeField] private float _clumpingScale = 10f;
    [SerializeField] private float _perlinWorldScaleMeters = 24f;
    [SerializeField] private float _clumpingWorldScaleMeters = 12f;
    [SerializeField] private Texture2D _densityMap;
    [Range(0f, 1f)] [SerializeField] private float _minimumAcceptableNoise = 0.4f;

    [Header("Configurações Avançadas")]
    [Range(0f, 1f)] [SerializeField] private float _terrainNormalBlend = 0.7f;
    [SerializeField] private float _minScaleMultiplier = 0.8f;
    [SerializeField] private float _maxScaleMultiplier = 1.3f;

    [SerializeField, HideInInspector] private GrassGenerationMetrics _lastGenerationMetrics;
    [SerializeField, HideInInspector] private int _lastGeneratedConfigHash;

    // Cache dos IDs do Shader para máxima performance
    private static readonly int _windStrengthId = Shader.PropertyToID("_WindStrength");
    private static readonly int _windParamsId = Shader.PropertyToID("_WindParams");
    private static readonly int _interactionPosId = Shader.PropertyToID("_InteractionPos");
    private static readonly int _interactionRadiusId = Shader.PropertyToID("_InteractionRadius");
    private static readonly int _grassInteractorCountId = Shader.PropertyToID("_GrassInteractorCount");
    private static readonly int _grassInteractorPosRadiusId = Shader.PropertyToID("_GrassInteractorPosRadius");
    private static readonly int _grassInteractorVelStrengthId = Shader.PropertyToID("_GrassInteractorVelStrength");
    private static readonly int _grassInteractorShapeParamsId = Shader.PropertyToID("_GrassInteractorShapeParams");
    private static readonly int _interactionBendParamsId = Shader.PropertyToID("_InteractionBendParams");
    private static readonly int _interactionLodParamsId = Shader.PropertyToID("_InteractionLodParams");
    private static readonly int _grassTrailMapId = Shader.PropertyToID("_GrassTrailMap");
    private static readonly int _grassTrailMapParamsId = Shader.PropertyToID("_GrassTrailMapParams");
    private static readonly int _speciesTrailParamsId = Shader.PropertyToID("_GrassSpeciesTrailParams");
    private static readonly int _speciesLightingParamsId = Shader.PropertyToID("_GrassSpeciesLightingParams");
    private static readonly int _grassLightingParamsId = Shader.PropertyToID("_GrassLightingParams");
    private static readonly int _grassLightingParams2Id = Shader.PropertyToID("_GrassLightingParams2");
    private static readonly int _grassTranslucencyTintId = Shader.PropertyToID("_GrassTranslucencyTint");
    private static readonly int _speciesMaturityParamsId = Shader.PropertyToID("_GrassSpeciesMaturityParams");
    private static readonly int _grassMaturityParamsId = Shader.PropertyToID("_GrassMaturityParams");
    private static readonly int _grassMaturityParams2Id = Shader.PropertyToID("_GrassMaturityParams2");

    private static readonly int _terrainColorMapId = Shader.PropertyToID("_TerrainColorMap");
    private static readonly int _hasTerrainColorMapId = Shader.PropertyToID("_HasTerrainColorMap");
    private static readonly int _terrainNormalMapId = Shader.PropertyToID("_TerrainNormalMap");
    private static readonly int _hasTerrainNormalMapId = Shader.PropertyToID("_HasTerrainNormalMap");
    private static readonly int _terrainWorldPositionId = Shader.PropertyToID("_TerrainWorldPosition");
    private static readonly int _terrainWorldSizeId = Shader.PropertyToID("_TerrainWorldSize");

    private static readonly int _grassPaletteLutId = Shader.PropertyToID("_GrassPaletteLUT");
    private static readonly int _grassPaletteCountId = Shader.PropertyToID("_GrassPaletteCount");
    private static readonly int _colorSourceModeId = Shader.PropertyToID("_ColorSourceMode");
    private static readonly int _terrainColorInfluenceId = Shader.PropertyToID("_TerrainColorInfluence");
    private static readonly int _regionalVariationScaleId = Shader.PropertyToID("_RegionalVariationScale");
    private static readonly int _variationStrengthsId = Shader.PropertyToID("_VariationStrengths");
    private static readonly int _maxHsvShiftsId = Shader.PropertyToID("_MaxHsvShifts");
    private static readonly int _globalGrassTintId = Shader.PropertyToID("_GlobalGrassTint");
    private static readonly int _globalGrassIntensityId = Shader.PropertyToID("_GlobalGrassIntensity");
    private static readonly int _globalGrassSaturationId = Shader.PropertyToID("_GlobalGrassSaturation");
    private static readonly int _speciesColorParamsId = Shader.PropertyToID("_GrassSpeciesColorParams");
    private static readonly int _speciesVariationParamsId = Shader.PropertyToID("_GrassSpeciesVariationParams");

    private static readonly int _distanceFadeEnabledId = Shader.PropertyToID("_DistanceFadeEnabled");
    private static readonly int _distanceFadeStartId = Shader.PropertyToID("_DistanceFadeStart");
    private static readonly int _distanceFadeEndId = Shader.PropertyToID("_DistanceFadeEnd");
    private static readonly int _distanceFadeVariationId = Shader.PropertyToID("_DistanceFadeVariation");

    private static readonly int _rootBlendStrengthId = Shader.PropertyToID("_RootBlendStrength");
    private static readonly int _rootBlendHeightId = Shader.PropertyToID("_RootBlendHeight");
    private static readonly int _colorBlendStartId = Shader.PropertyToID("_ColorBlendStart");
    private static readonly int _colorBlendEndId = Shader.PropertyToID("_ColorBlendEnd");
    private static readonly int _distanceColorBlendStrengthId = Shader.PropertyToID("_DistanceColorBlendStrength");
    private static readonly int _rootNormalBlendStrengthId = Shader.PropertyToID("_RootNormalBlendStrength");
    private static readonly int _distanceNormalBlendStrengthId = Shader.PropertyToID("_DistanceNormalBlendStrength");
    private static readonly int _meshHasBakedTerrainColorId = Shader.PropertyToID("_MeshHasBakedTerrainColor");
    private static readonly int _fallbackGrassColorId = Shader.PropertyToID("_FallbackGrassColor");
    private static readonly int _debugVisualizationModeId = Shader.PropertyToID("_DebugVisualizationMode");
    private static readonly int _lodBandCountId = Shader.PropertyToID("_LodBandCount");

    private static readonly int _grassCoverageMapId = Shader.PropertyToID("_GrassCoverageMap");
    private static readonly int _hasGrassCoverageMapId = Shader.PropertyToID("_HasGrassCoverageMap");
    private static readonly int _grassMeanColorMapId = Shader.PropertyToID("_GrassMeanColorMap");
    private static readonly int _hasGrassMeanColorMapId = Shader.PropertyToID("_HasGrassMeanColorMap");
    private static readonly int _continuousFieldEnabledId = Shader.PropertyToID("_ContinuousFieldEnabled");
    private static readonly int _groundCoverageStrengthId = Shader.PropertyToID("_GroundCoverageStrength");
    private static readonly int _groundPaletteInfluenceId = Shader.PropertyToID("_GroundPaletteInfluence");
    private static readonly int _nearGroundCoverageWeightId = Shader.PropertyToID("_NearGroundCoverageWeight");
    private static readonly int _globalMeanVegetationColorId = Shader.PropertyToID("_GlobalMeanVegetationColor");
    private static readonly int _continuousTerrainWorldPosId = Shader.PropertyToID("_ContinuousTerrainWorldPos");
    private static readonly int _continuousTerrainWorldSizeId = Shader.PropertyToID("_ContinuousTerrainWorldSize");
    private static readonly int _useHorizontalDistanceMetricId = Shader.PropertyToID("_UseHorizontalDistanceMetric");
    private static readonly int _widthCompensationEnabledId = Shader.PropertyToID("_WidthCompensationEnabled");
    private static readonly int _maxWidthMultiplierId = Shader.PropertyToID("_MaxWidthMultiplier");
    private static readonly int _lodWidthCurveCountId = Shader.PropertyToID("_LodWidthCurveCount");
    private static readonly int _lodWidthCurvePointsId = Shader.PropertyToID("_LodWidthCurvePoints");
    private static readonly int _bladeCurvatureStrengthId = Shader.PropertyToID("_BladeCurvatureStrength");
    private static readonly int _bladeCurvatureVariationId = Shader.PropertyToID("_BladeCurvatureVariation");
    private static readonly int _bladeTwistDegreesId = Shader.PropertyToID("_BladeTwistDegrees");
    private static readonly int _bladeTwistVariationId = Shader.PropertyToID("_BladeTwistVariation");
    private static readonly int _speciesShapeParamsId = Shader.PropertyToID("_GrassSpeciesShapeParams");
    private static readonly int _smoothLodFlagsId = Shader.PropertyToID("_SmoothLodFlags");
    private static readonly int _smoothLodParamsId = Shader.PropertyToID("_SmoothLodParams");
    private static readonly int _smoothLodBandCountId = Shader.PropertyToID("_SmoothLodBandCount");
    private static readonly int _lodSmoothBandParamsId = Shader.PropertyToID("_LodSmoothBandParams");
    private static readonly int _lodSmoothTransitionWindowsId = Shader.PropertyToID("_LodSmoothTransitionWindows");

    public const string ContinuousTerrainShaderName = "Grass/TerrainContinuousLit";

    private sealed class PresetSnapshot
    {
        public GrassRenderingMode RenderingMode;
        public GrassDistributionMode DistributionMode;
        public GrassDistributionVersion DistributionVersion;
        public GrassInstanceFormat InstanceFormat;
        public GrassColorSourceMode ColorSourceMode;
        public bool EnableProximityStreaming;
        public bool UseFixedSeed;
        public float MemoryBudgetMiB;
        public bool EnableNearSubcells;
        public float NearSubcell4mRadius;
        public float NearSubcell8mRadius;
        public bool WidthCompensationEnabled;
        public float MaxWidthMultiplier;
        public float BladeCurvatureStrength;
        public float BladeCurvatureVariation;
        public float BladeTwistDegrees;
        public float BladeTwistVariation;
        public bool ContinuousFieldEnabled;
        public bool ApplyContinuousTerrainMaterial;
        public float MaxRenderDistance;
        public float DistanceFadeStart;
        public float DistanceFadeEnd;
        public float ColorBlendStart;
        public float ColorBlendEnd;
        public float StreamingPreloadRadius;
        public float StreamingUnloadRadius;
        public float GroundCoverageStrength;
        public float GroundPaletteInfluence;
        public float NearGroundCoverageWeight;
        public GrassLodSettings LodSettings;
        public bool[] SpeciesRootFillEnabled;
        public int[] SpeciesMaxFillBlades;
    }

    private PresetSnapshot _previousPresetSnapshot;

    // Estado em runtime
    private Terrain _terrainInstance;
    private Camera _mainCamera;
    private readonly GrassCullingSystem _cullingSystem = new GrassCullingSystem();
    private readonly GrassIndirectRenderer _indirectRenderer = new GrassIndirectRenderer();
    private readonly GrassStreamingManager _streamingManager = new GrassStreamingManager();
    private readonly List<GrassChunk> _activeChunksList = new List<GrassChunk>();
    private readonly List<GrassBladeSample> _indirectSampleScratch = new List<GrassBladeSample>(4096);
    private readonly Vector4[] _speciesColorParamsBuffer = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private readonly Vector4[] _speciesVariationParamsBuffer = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private readonly Vector4[] _speciesShapeParamsBuffer = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private readonly Vector4[] _widthCurvePointsBuffer = new Vector4[GrassLodSettings.MaxSupportedBands];
    private readonly Vector4[] _smoothLodBandParamsBuffer = new Vector4[GrassLodSettings.MaxSupportedBands];
    private readonly Vector4[] _smoothLodTransitionWindowsBuffer = new Vector4[GrassLodSettings.MaxSupportedBands];
    private readonly Vector4[] _interactorPosRadiusBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];
    private readonly Vector4[] _interactorVelStrengthBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];
    private readonly Vector4[] _interactorShapeParamsBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];
    public int ActiveInteractorCount { get; private set; }
    private readonly Plane[] _streamingFrustumPlanes = new Plane[6];
    private Vector3 _prevRuntimeCamPos;
    private bool _hasPrevRuntimeCamPos;

    private Texture2D _paletteLutTexture;
    private MaterialPropertyBlock _terrainPropertyBlock;
    private MaterialPropertyBlock _terrainSplatPropertyBlock;
    private GrassCullingStats _liveCullingStats;
    private Vector4 _currentWindParams;
    private RenderTexture _interactionMap1;
    private RenderTexture _interactionMap2;
    private bool _isFirstMapActive = true;
    private readonly GrassTrailMapSystem _trailMapSystem = new GrassTrailMapSystem();
    private readonly Vector4[] _speciesTrailParamsBuffer = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private readonly Vector4[] _speciesLightingParamsBuffer = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private readonly Vector4[] _speciesMaturityParamsBuffer = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private readonly Vector4[] _interactorPrevPosBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];
    private readonly GrassInteractor[] _selectedInteractorsBuffer = new GrassInteractor[GrassInteractionManager.MaxGpuInteractors];
    // Buffers pré-alocados para até 128 interatores no Compute Shader particionado em tiles (0 B GC/frame)
    private readonly Vector4[] _computePosRadiusBuffer = new Vector4[GrassInteractionManager.MaxComputeInteractors];
    private readonly Vector4[] _computeVelStrengthBuffer = new Vector4[GrassInteractionManager.MaxComputeInteractors];
    private readonly Vector4[] _computeShapeParamsBuffer = new Vector4[GrassInteractionManager.MaxComputeInteractors];
    private readonly Vector4[] _computePrevPosBuffer = new Vector4[GrassInteractionManager.MaxComputeInteractors];
    private readonly GrassInteractor[] _computeSelectedInteractorsBuffer = new GrassInteractor[GrassInteractionManager.MaxComputeInteractors];
    private bool _hasLegacyMeshesWithoutUV1;
    private int _generationCounter;
    private bool _isIndirectActive;
    private Bounds _terrainRenderBounds;

    // Prévia local temporária (até 32×32 m, não salva na cena)
    private GameObject _localPreviewContainer;
    private GrassChunk _localPreviewChunk;
    private readonly List<MeshRenderer> _hiddenByPreviewRenderers = new List<MeshRenderer>(8);
    private int _localPreviewBladeCount;

    // Propriedades públicas de leitura para Editor / Diagnóstico / Testes
    public Terrain TerrainInstance => _terrainInstance != null ? _terrainInstance : (_terrainInstance = GetComponent<Terrain>());
    public Material GrassMaterial => _grassMaterial;
    public Material IndirectGrassMaterial => _indirectGrassMaterial;
    public Texture2D TerrainColorMap => _terrainColorMap;
    public Texture2D TerrainNormalMap => _terrainNormalMap;
    public Texture2D GrassCoverageMap => _grassCoverageMap;
    public Texture2D GrassMeanColorMap => _grassMeanColorMap;
    public Texture2D PaletteLutTexture => _paletteLutTexture;
    public TerrainColorMapResolution ColorMapResolution => _terrainColorMapResolution;
    public TerrainColorMapResolution CoverageMapResolution => _coverageMapResolution;
    public bool ContinuousFieldEnabled => _continuousFieldEnabled;
    public bool ApplyContinuousTerrainMaterial => _applyContinuousTerrainMaterial;
    public Material OriginalTerrainMaterial => _originalTerrainMaterial;
    public Material ContinuousTerrainMaterial => _continuousTerrainMaterial;
    public bool HasSavedPresetSnapshot => _previousPresetSnapshot != null;
    public GrassRenderingMode RenderingMode => _renderingMode;
    public GrassDistributionMode DistributionMode => _distributionMode;
    public GrassDistributionVersion DistributionVersion => _distributionVersion;
    public GrassInstanceFormat InstanceFormat => _instanceFormat;
    public GrassColorSourceMode ColorSourceMode => _colorSourceMode;
    public GrassLodSettings LodSettings => _lodSettings ?? (_lodSettings = new GrassLodSettings());
    public bool EnableNearSubcells => _enableNearSubcells;
    public float NearSubcell4mRadius => _nearSubcell4mRadius;
    public float NearSubcell8mRadius => _nearSubcell8mRadius;
    public float StreamingLookAheadSeconds => _streamingLookAheadSeconds;
    public float StreamingRearCoverageRadius => _streamingRearCoverageRadius;
    public bool WidthCompensationEnabled => _widthCompensationEnabled;
    public float MaxWidthMultiplier => _maxWidthMultiplier;
    public float BladeCurvatureStrength => _bladeCurvatureStrength;
    public float BladeCurvatureVariation => _bladeCurvatureVariation;
    public float BladeTwistDegrees => _bladeTwistDegrees;
    public float BladeTwistVariation => _bladeTwistVariation;
    public List<GrassLayerConfig> GrassLayersList => _grassLayersList;
    public List<BladeType> BladeTypesList => _bladeTypesList;
    public bool IsIndirectActive => _isIndirectActive;
    public bool EnableProximityStreaming => _enableProximityStreaming;
    public bool UseAsyncBurstStreaming => _useAsyncBurstStreaming;
    public void SetUseAsyncBurstStreaming(bool enabled) => _useAsyncBurstStreaming = enabled;
    public bool EnableEnhancedLighting => _enableEnhancedLighting;
    public float TranslucencyIntensity => Mathf.Clamp(_translucencyIntensity, 0f, 2f);
    public float TranslucencyPower => Mathf.Clamp(_translucencyPower, 1f, 8f);
    public Color TranslucencyTint => _translucencyTint;
    public float AmbientOcclusionStrength => Mathf.Clamp01(_ambientOcclusionStrength);
    public float AnisotropicIntensity => Mathf.Clamp(_anisotropicIntensity, 0f, 2f);
    public float AnisotropicShift => Mathf.Clamp(_anisotropicShift, -0.5f, 0.5f);

    public void SetEnhancedLightingEnabled(bool enabled)
    {
        _enableEnhancedLighting = enabled;
        SyncShaderProperties();
    }

    public bool EnableMaturityAndBladeShape => _enableMaturityAndBladeShape;
    public float BladeVFoldStrength => Mathf.Clamp01(_bladeVFoldStrength);
    public float BladeMidribNormalStrength => Mathf.Clamp01(_bladeMidribNormalStrength);
    public float BladeWidthProfileStrength => Mathf.Clamp01(_bladeWidthProfileStrength);
    public float BladeTipWeightStrength => Mathf.Clamp01(_bladeTipWeightStrength);
    public float MaturityColorStrength => Mathf.Clamp01(_maturityColorStrength);

    public void SetMaturityAndBladeShapeEnabled(bool enabled)
    {
        _enableMaturityAndBladeShape = enabled;
        SyncShaderProperties();
    }
    public float StreamingPreloadRadius => _streamingPreloadRadius;
    public float StreamingUnloadRadius => _streamingUnloadRadius;
    public float MemoryBudgetMiB => _memoryBudgetMiB;
    public float TargetBladesPerSquareMeter => _targetBladesPerSquareMeter;
    public GrassNoiseSpaceMode NoiseSpaceMode => _noiseSpaceMode;
    public float PerlinWorldScaleMeters => _perlinWorldScaleMeters;
    public float ClumpingWorldScaleMeters => _clumpingWorldScaleMeters;
    public Texture2D DensityMap => _densityMap;
    public int RandomSeed => _randomSeed;
    public bool UseFixedSeed => _useFixedSeed;
    public IReadOnlyList<GrassChunk> ActiveChunks => _activeChunksList;
    public GrassCullingStats CullingStats => _isIndirectActive ? _liveCullingStats : _cullingSystem.LastStats;
    public GrassGenerationMetrics LastGenerationMetrics => _lastGenerationMetrics;
    public GrassStreamingManager StreamingManager => _streamingManager;
    public GrassIndirectRenderer IndirectRenderer => _indirectRenderer;
    public GrassTrailMapSystem TrailMapSystem => _trailMapSystem;
    public bool EnableInteractionTrails => _enableInteractionTrails;
    public float TrailStrength => Mathf.Clamp(_trailStrength, 0f, 3f);
    public int TrailMapResolution => _trailMapResolution;
    public float TrailMapWorldSize => _trailMapWorldSize;
    public float TrailMaxDeformation => _trailMaxDeformation;
    public float TrailTrampleRate => _trailTrampleRate;
    public float InteractionLodFullDistance => Mathf.Clamp(_interactionLodFullDistance, 10f, 100f);
    public float InteractionLodTrailOnlyDistance => Mathf.Clamp(_interactionLodTrailOnlyDistance, InteractionLodFullDistance + 5f, 150f);
    public float InteractionLodMaxDistance => Mathf.Clamp(_interactionLodMaxDistance, InteractionLodTrailOnlyDistance + 5f, 200f);
    public int ActiveComputeInteractorCount { get; private set; }

    public Vector4 GetInteractionLodParamsVector()
    {
        float fullD = InteractionLodFullDistance;
        float trailD = InteractionLodTrailOnlyDistance;
        float maxD = InteractionLodMaxDistance;
        float fadeW = Mathf.Clamp((maxD - trailD) * 0.35f, 4f, 16f);
        return new Vector4(fullD, trailD, maxD, fadeW);
    }

    public void SetInteractionTrailsEnabled(bool enabled, float trailStrength = -1f)
    {
        _enableInteractionTrails = enabled;
        if (trailStrength >= 0f)
            _trailStrength = Mathf.Clamp(trailStrength, 0f, 3f);
        if (!enabled)
        {
            _trailMapSystem.ClearTrails();
            _trailMapSystem.ResetPositionHistory();
            _indirectRenderer?.SetTrailMapState(false, default, null, InteractionLodMaxDistance);
        }
        ApplyTrailMapToActiveMaterials();
    }

    public void SetInteractionTrailStrength(float trailStrength)
    {
        _trailStrength = Mathf.Clamp(trailStrength, 0f, 3f);
        ApplyTrailMapToActiveMaterials();
    }

    public void SetTrailMapResolution(int resolution)
    {
        _trailMapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(128, resolution)), 128, 1024);
    }

    public void ClearInteractionTrails()
    {
        _trailMapSystem.ClearTrails();
        _indirectRenderer?.SetTrailMapState(false, default);
        ApplyTrailMapToActiveMaterials();
    }

    public void StepInteractionTrailsForTesting(float dt)
    {
        UpdateInteractionSystem(dt);
    }
    public bool HasLocalPreview => _localPreviewContainer != null;
    public int LocalPreviewBladeCount => _localPreviewBladeCount;
    public bool HasGeneratedField => _isIndirectActive || _activeChunksList.Count > 0 || _lastGenerationMetrics.ResidentBlades > 0;
    public bool IsFieldUpToDate => HasGeneratedField && _lastGeneratedConfigHash != 0 && _lastGeneratedConfigHash == ComputeGenerationConfigHash();

    public bool HasLegacyMeshesWithoutUV1 => !_isIndirectActive && (_hasLegacyMeshesWithoutUV1 || _lastGenerationMetrics.HasLegacyMeshesWithoutUV1);
    public bool HasColorMapMismatch => !_isIndirectActive && _activeChunksList.Count > 0 && _lastGenerationMetrics.TotalChunks > 0 &&
                                       _lastGenerationMetrics.GeneratedWithColorMap != (_terrainColorMap != null);

    public bool ShouldUseDistanceCulling => _shouldUseDistanceCulling;
    public bool ShouldUseFrustumCulling => _shouldUseFrustumCulling;
    public bool UseGpuComputeCulling
    {
        get => _useGpuComputeCulling;
        set => _useGpuComputeCulling = value;
    }
    public bool UseGpuTerrainOcclusion
    {
        get => _useGpuTerrainOcclusion;
        set => _useGpuTerrainOcclusion = value;
    }
    public float MaxRenderDistance => _maxRenderDistance;
    public float FrustumPadding => _frustumPadding;
    public GrassDistanceMetric DistanceMetric => _distanceMetric;
    public MaterialPropertyBlock ActiveTerrainPropertyBlock => _terrainPropertyBlock;
    public bool IsDistanceFadeEnabled => _isDistanceFadeEnabled;
    public float DistanceFadeStart => _distanceFadeStart;
    public float DistanceFadeEnd => _distanceFadeEnd;
    public float DistanceFadeVariation => _distanceFadeVariation;
    public float ColorBlendStart => _colorBlendStart;
    public float ColorBlendEnd => _colorBlendEnd;
    public float RootNormalBlendStrength => _rootNormalBlendStrength;
    public float DistanceNormalBlendStrength => _distanceNormalBlendStrength;
    public bool MeshHasBakedTerrainColor => _lastGenerationMetrics.TotalChunks > 0 && !_lastGenerationMetrics.GeneratedWithColorMap;
    public bool ShowChunkBoundsGizmos => _showChunkBoundsGizmos;
    public bool ShowDistanceRangesGizmos => _showDistanceRangesGizmos;
    public bool IsWindEnabled => _isWindEnabled;
    public float WindStrength => _windStrength;
    public bool CanInteract => _canInteract;
    public Transform PlayerTransform => _playerTransform;
    public float InteractionRadius => _interactionRadius;
    public float InteractionStrength => _interactionStrength;
    public float InteractionMaxBendAngle => _interactionMaxBendAngle;
    public float InteractionFalloff => _interactionFalloff;
    public float InteractionRootStiffness => _interactionRootStiffness;
    public float InteractionCompression => _interactionCompression;

    /// <summary>
    /// Configura o alvo e os parâmetros de interação (colisão física com a vegetação) em tempo de execução.
    /// Desacoplado de playerTransform != null: permite interatores autônomos (NPCs, veículos) mesmo sem jogador.
    /// </summary>
    public void SetPlayerInteraction(Transform playerTransform, bool enabled, float radius = -1f, float strength = -1f)
    {
        _playerTransform = playerTransform;
        _canInteract = enabled;
        if (radius > 0f) _interactionRadius = Mathf.Clamp(radius, 0.25f, 12f);
        if (strength >= 0f) _interactionStrength = Mathf.Clamp(strength, 0f, 5f);

        if (!_canInteract || !GrassInteractionManager.GlobalInteractionEnabled)
        {
            ClearInteractionOnActiveMaterials();
        }
        else
        {
            UpdateInteractionSystem();
        }
    }

    /// <summary>
    /// Ajusta estado e intensidade do vento em tempo de execução sem exigir regeneração.
    /// </summary>
    public void SetWindRuntime(bool enabled, float strength = -1f)
    {
        _isWindEnabled = enabled;
        if (strength >= 0f) _windStrength = Mathf.Clamp(strength, 0f, 4f);

        if (!_isWindEnabled)
        {
            SetFloatOnActiveMaterials(_windStrengthId, 0f);
        }
        else
        {
            UpdateWindSystem();
        }
    }

    private void OnEnable()
    {
        InitializeSystem();
        RecoverExistingChunksIfNeeded();
        ValidateParameters();
        RebuildPaletteLut();
        SyncShaderProperties();
    }

    private void Start()
    {
        ClearLocalPreview();
        InitializeSystem();
        ValidateParameters();
        RebuildPaletteLut();

        if (_renderingMode == GrassRenderingMode.IndirectInstanced && !_isIndirectActive)
        {
            GenerateGrass();
        }
        else
        {
            RecoverExistingChunksIfNeeded();
            if (_activeChunksList.Count == 0 && _autoGenerateChunkMeshesOnStart &&
                _bladeTypesList != null && _bladeTypesList.Count > 0 &&
                _grassLayersList != null && _grassLayersList.Count > 0)
            {
                GenerateGrass();
            }
            else
            {
                SyncShaderProperties();
            }
        }
    }

    private void OnDisable()
    {
        ClearLocalPreview();
        ReleaseIndirectResources();
        ReleasePaletteLut();
    }

    private void OnValidate()
    {
        ValidateParameters();
        RebuildPaletteLut();
        SyncShaderProperties();

        if (!_shouldUseDistanceCulling && !_shouldUseFrustumCulling && _activeChunksList.Count > 0)
        {
            _cullingSystem.RestoreAllVisibility(_activeChunksList);
        }
    }

    private void Update()
    {
        if (_isWindEnabled)
        {
            UpdateWindSystem();
        }
        else
        {
            SetFloatOnActiveMaterials(_windStrengthId, 0f);
        }

        if (_canInteract && GrassInteractionManager.GlobalInteractionEnabled)
        {
            UpdateInteractionSystem();
        }
        else
        {
            ClearInteractionOnActiveMaterials();
        }

        if (!_isIndirectActive && _terrainPropertyBlock != null)
        {
            foreach (var chunk in _activeChunksList)
                if (chunk.ChunkRenderer != null && chunk.ChunkRenderer.enabled)
                    chunk.ChunkRenderer.SetPropertyBlock(_terrainPropertyBlock);
        }

        if (_isIndirectActive)
        {
            UpdateIndirectRuntime();
        }
        else
        {
            ProcessChunkMeshCulling();
        }
    }

    public void ValidateParameters()
    {
        _chunkSize = Mathf.Max(1, _chunkSize);
        _grassDensity = Mathf.Max(1, _grassDensity);
        _targetBladesPerSquareMeter = Mathf.Clamp(_targetBladesPerSquareMeter, 0.25f, 200f);
        _leafDispersion = Mathf.Max(0f, _leafDispersion);
        _maxVerticesPerChunk = Mathf.Max(100, _maxVerticesPerChunk);
        _memoryBudgetMiB = Mathf.Clamp(_memoryBudgetMiB, 16f, 4096f);

        _maxRenderDistance = Mathf.Max(1f, _maxRenderDistance);
        _frustumPadding = Mathf.Max(0f, _frustumPadding);

        _streamingPreloadRadius = Mathf.Max(_maxRenderDistance, _streamingPreloadRadius);
        _streamingUnloadRadius = Mathf.Max(_streamingPreloadRadius + 8f, _streamingUnloadRadius);
        _streamingMaxBuildMsPerFrame = Mathf.Clamp(_streamingMaxBuildMsPerFrame, 0.25f, 16f);
        _streamingMaxUploadMiBPerFrame = Mathf.Clamp(_streamingMaxUploadMiBPerFrame, 0.25f, 32f);
        _nearSubcell4mRadius = Mathf.Clamp(_nearSubcell4mRadius, 4f, 40f);
        _nearSubcell8mRadius = Mathf.Clamp(_nearSubcell8mRadius, _nearSubcell4mRadius, 100f);
        _streamingLookAheadSeconds = Mathf.Clamp(_streamingLookAheadSeconds, 0f, 2f);
        _streamingRearCoverageRadius = Mathf.Clamp(_streamingRearCoverageRadius, 0f, 40f);
        _maxWidthMultiplier = Mathf.Clamp(_maxWidthMultiplier, 1f, GrassLodBand.MaxWidthCompensation);
        _bladeCurvatureStrength = Mathf.Clamp(_bladeCurvatureStrength, 0f, 0.8f);
        _bladeCurvatureVariation = Mathf.Clamp01(_bladeCurvatureVariation);
        _bladeTwistDegrees = Mathf.Clamp(_bladeTwistDegrees, 0f, 120f);
        _bladeTwistVariation = Mathf.Clamp01(_bladeTwistVariation);

        _distanceFadeStart = Mathf.Max(0f, _distanceFadeStart);
        _distanceFadeEnd = Mathf.Max(_distanceFadeStart + 0.1f, _distanceFadeEnd);

        if (_shouldUseDistanceCulling && _distanceFadeEnd > _maxRenderDistance)
        {
            _distanceFadeEnd = _maxRenderDistance;
            if (_distanceFadeStart >= _distanceFadeEnd)
            {
                _distanceFadeStart = Mathf.Max(0f, _distanceFadeEnd - 0.1f);
            }
        }

        _distanceFadeVariation = Mathf.Clamp(_distanceFadeVariation, 0f, 5f);
        _regionalVariationScale = Mathf.Max(0.5f, _regionalVariationScale);
        _globalGrassIntensity = Mathf.Clamp(_globalGrassIntensity, 0f, 2f);
        _globalGrassSaturation = Mathf.Clamp(_globalGrassSaturation, 0f, 2f);

        _rootBlendStrength = Mathf.Clamp01(_rootBlendStrength);
        _rootBlendHeight = Mathf.Clamp01(_rootBlendHeight);

        _colorBlendStart = Mathf.Max(0f, _colorBlendStart);
        _colorBlendEnd = Mathf.Max(_colorBlendStart + 0.1f, _colorBlendEnd);
        if (_continuousFieldEnabled && _colorBlendEnd > _distanceFadeEnd)
        {
            _colorBlendEnd = _distanceFadeEnd;
            if (_colorBlendStart >= _colorBlendEnd)
                _colorBlendStart = Mathf.Max(0f, _colorBlendEnd - 0.1f);
        }

        _groundCoverageStrength = Mathf.Clamp01(_groundCoverageStrength);
        _groundPaletteInfluence = Mathf.Clamp01(_groundPaletteInfluence);
        _nearGroundCoverageWeight = Mathf.Clamp01(_nearGroundCoverageWeight);

        _distanceColorBlendStrength = Mathf.Clamp01(_distanceColorBlendStrength);
        _rootNormalBlendStrength = Mathf.Clamp01(_rootNormalBlendStrength);
        _distanceNormalBlendStrength = Mathf.Clamp01(_distanceNormalBlendStrength);

        _minScaleMultiplier = Mathf.Max(0.05f, _minScaleMultiplier);
        _maxScaleMultiplier = Mathf.Max(_minScaleMultiplier, _maxScaleMultiplier);
        _perlinWorldScaleMeters = Mathf.Max(0.5f, _perlinWorldScaleMeters);
        _clumpingWorldScaleMeters = Mathf.Max(0.5f, _clumpingWorldScaleMeters);

        LodSettings.Validate(_maxRenderDistance);
    }

    public bool IsCameraFarClipSufficient(out float cameraFarClip)
    {
        Camera cam = GetActiveReferenceCamera();
        if (cam == null)
        {
            cameraFarClip = 1000f;
            return true;
        }
        cameraFarClip = cam.farClipPlane;
        return cameraFarClip >= _maxRenderDistance + 25f;
    }

    /// <summary>
    /// Aplica o preset experimental "Campo contínuo" (reversível via RestorePreviousPreset / Undo),
    /// escalonando as curvas de cor, fade, descarte, pré-carga, descarregamento e 7 faixas de LOD para targetRangeMeters (95/130/160/205 m).
    /// </summary>
    public void ApplyContinuousFieldPreset(float targetRangeMeters = 205f)
    {
        if (_previousPresetSnapshot == null)
        {
            _previousPresetSnapshot = CapturePresetSnapshot();
        }

        float safeRange = Mathf.Clamp(targetRangeMeters, 60f, 500f);
        float fadeEnd = Mathf.Max(40f, safeRange - 5f);
        float scale = fadeEnd / 200f;

        _renderingMode = GrassRenderingMode.IndirectInstanced;
        _distributionMode = GrassDistributionMode.Clumps;
        _instanceFormat = GrassInstanceFormat.Compact16Bytes;
        _enableProximityStreaming = true;
        if (_colorSourceMode == GrassColorSourceMode.Legacy)
            _colorSourceMode = GrassColorSourceMode.PalettePlusTerrain;

        _continuousFieldEnabled = true;
        _groundCoverageStrength = 0.85f;
        _groundPaletteInfluence = 0.85f;
        _nearGroundCoverageWeight = 0.35f;

        _maxRenderDistance = safeRange;
        _distanceFadeEnd = fadeEnd;
        _distanceFadeStart = Mathf.Clamp(130f * scale, 15f, fadeEnd - 5f);
        _colorBlendStart = Mathf.Clamp(25f * scale, 5f, fadeEnd - 10f);
        _colorBlendEnd = Mathf.Clamp(195f * scale, _colorBlendStart + 5f, fadeEnd);
        _streamingPreloadRadius = Mathf.Round(safeRange + Mathf.Max(25f, 35f * scale));
        _streamingUnloadRadius = Mathf.Round(_streamingPreloadRadius + Mathf.Max(30f, 40f * scale));

        LodSettings.Enabled = true;
        LodSettings.ApplyPreset(GrassLodPreset.ContinuousField7Bands, fadeEnd);

        if (_bladeTypesList != null)
        {
            for (int i = 0; i < _bladeTypesList.Count; i++)
            {
                if (_bladeTypesList[i] != null)
                {
                    _bladeTypesList[i].ClumpSettings.RootFill.Enabled = true;
                }
            }
        }

        ValidateParameters();
        RebuildPaletteLut();
        SyncShaderProperties();
    }

    /// <summary>
    /// Aplica o preset "Campo exuberante" (reversível via RestorePreviousPreset / Undo):
    /// modo indireto, seed fixa, formato 16 B quando compatível, amostragem progressiva direta V2,
    /// streaming com subcélulas esparsas (4 m / 8 m), 9 faixas de LOD, largura adaptativa e curvatura quadrática.
    /// Começa com a contagem anterior de folhas curtas e só habilita 11 quando enableExtendedFill11 = true.
    /// </summary>
    public void ApplyLushFieldPreset(
        float targetRangeMeters = 205f,
        bool enableExtendedFill11 = false,
        float nearDensityMultiplier = 3.00f,
        float budgetMiB = 256f)
    {
        if (_previousPresetSnapshot == null)
        {
            _previousPresetSnapshot = CapturePresetSnapshot();
        }

        float safeRange = Mathf.Clamp(targetRangeMeters, 80f, 500f);
        float fadeEnd = Mathf.Max(40f, safeRange - 5f);
        float scale = fadeEnd / 250f;

        _renderingMode = GrassIndirectRenderer.IsPlatformSupported()
            ? GrassRenderingMode.IndirectInstanced
            : GrassRenderingMode.ChunkMeshes;
        _distributionMode = GrassDistributionMode.Clumps;
        _distributionVersion = GrassDistributionVersion.ProgressiveV2;
        _instanceFormat = GrassInstanceFormat.Compact16Bytes;
        _useFixedSeed = true;
        _memoryBudgetMiB = Mathf.Clamp(budgetMiB, 64f, 4096f);
        _enableProximityStreaming = GrassIndirectRenderer.IsPlatformSupported();
        _enableNearSubcells = true;
        _nearSubcell4mRadius = 15f;
        _nearSubcell8mRadius = 40f;

        if (_colorSourceMode == GrassColorSourceMode.Legacy)
            _colorSourceMode = GrassColorSourceMode.PalettePlusTerrain;

        _continuousFieldEnabled = true;
        _groundCoverageStrength = 0.85f;
        _groundPaletteInfluence = 0.85f;
        _nearGroundCoverageWeight = 0.35f;

        _widthCompensationEnabled = true;
        _maxWidthMultiplier = 2.50f;
        _bladeCurvatureStrength = 0.28f;
        _bladeCurvatureVariation = 0.35f;

        _maxRenderDistance = safeRange;
        _distanceFadeEnd = fadeEnd;
        _distanceFadeStart = Mathf.Clamp(210f * scale, 20f, fadeEnd - 5f);
        _colorBlendStart = Mathf.Clamp(30f * scale, 5f, fadeEnd - 10f);
        _colorBlendEnd = Mathf.Clamp(245f * scale, _colorBlendStart + 5f, fadeEnd);
        _streamingPreloadRadius = Mathf.Round(safeRange + Mathf.Max(25f, 35f * scale));
        _streamingUnloadRadius = Mathf.Round(_streamingPreloadRadius + Mathf.Max(30f, 40f * scale));

        LodSettings.Enabled = true;
        LodSettings.ApplyPreset(GrassLodPreset.LushField9Bands, fadeEnd, nearDensityMultiplier);

        if (_bladeTypesList != null)
        {
            for (int i = 0; i < _bladeTypesList.Count; i++)
            {
                if (_bladeTypesList[i] != null)
                {
                    _bladeTypesList[i].ClumpSettings.RootFill.Enabled = true;
                    if (enableExtendedFill11)
                    {
                        _bladeTypesList[i].ClumpSettings.RootFill.MaxFillBlades = 11;
                    }
                }
            }
        }

        ValidateParameters();
        RebuildPaletteLut();
        SyncShaderProperties();
    }

    /// <summary>
    /// Configura explicitamente o modo streaming recomendado para um novo controlador compatível (reversível).
    /// </summary>
    public void ApplyRecommendedStreamingDefaults()
    {
        if (_previousPresetSnapshot == null)
        {
            _previousPresetSnapshot = CapturePresetSnapshot();
        }

        ConfigureStreamingDefaults();
        ValidateParameters();
        RebuildPaletteLut();
        SyncShaderProperties();
    }

    // Unity invokes Reset on component creation in the editor, never on scene load.
    private void Reset() => ConfigureStreamingDefaults();

    private void ConfigureStreamingDefaults()
    {
        if (GrassIndirectRenderer.IsPlatformSupported())
        {
            _renderingMode = GrassRenderingMode.IndirectInstanced;
            _instanceFormat = GrassInstanceFormat.Compact16Bytes;
            _enableProximityStreaming = true;
            _distributionMode = GrassDistributionMode.Clumps;
            _distributionVersion = GrassDistributionVersion.ProgressiveV2;
            _memoryBudgetMiB = 256f;
        }
    }

    /// <summary>
    /// Alterna explicitamente para modo integral (sem streaming) ou legado (ChunkMeshes), preservando reversibilidade.
    /// </summary>
    public void SwitchExecutionModeReversible(GrassRenderingMode mode, bool enableStreaming)
    {
        if (_previousPresetSnapshot == null)
        {
            _previousPresetSnapshot = CapturePresetSnapshot();
        }

        _renderingMode = mode;
        _enableProximityStreaming = mode == GrassRenderingMode.IndirectInstanced && enableStreaming;
        ValidateParameters();
        SyncShaderProperties();
    }

    /// <summary>
    /// Escala as curvas de alcance, cor, fade, LOD e streaming para um passo de validação (95, 130, 160, 205 ou 250 m).
    /// </summary>
    public void ScaleRangeToStep(float targetRangeMeters)
    {
        float safeRange = Mathf.Clamp(targetRangeMeters, 40f, 500f);
        float fadeEnd = Mathf.Max(30f, safeRange - 5f);

        if (LodSettings.ActivePreset == GrassLodPreset.LushField9Bands)
        {
            float scale = fadeEnd / 250f;
            _maxRenderDistance = safeRange;
            _distanceFadeEnd = fadeEnd;
            _distanceFadeStart = Mathf.Clamp(210f * scale, 20f, fadeEnd - 5f);
            _colorBlendStart = Mathf.Clamp(30f * scale, 5f, fadeEnd - 10f);
            _colorBlendEnd = Mathf.Clamp(245f * scale, _colorBlendStart + 5f, fadeEnd);
            _streamingPreloadRadius = Mathf.Round(safeRange + Mathf.Max(25f, 35f * scale));
            _streamingUnloadRadius = Mathf.Round(_streamingPreloadRadius + Mathf.Max(30f, 40f * scale));
            float nearMult = LodSettings.GetBand(0).ResidentDensityMultiplier;
            LodSettings.ApplyPreset(GrassLodPreset.LushField9Bands, fadeEnd, nearMult);
        }
        else
        {
            float scale = fadeEnd / 200f;
            _maxRenderDistance = safeRange;
            _distanceFadeEnd = fadeEnd;
            _distanceFadeStart = Mathf.Clamp(130f * scale, 15f, fadeEnd - 5f);
            _colorBlendStart = Mathf.Clamp(25f * scale, 5f, fadeEnd - 10f);
            _colorBlendEnd = Mathf.Clamp(195f * scale, _colorBlendStart + 5f, fadeEnd);
            _streamingPreloadRadius = Mathf.Round(safeRange + Mathf.Max(25f, 35f * scale));
            _streamingUnloadRadius = Mathf.Round(_streamingPreloadRadius + Mathf.Max(30f, 40f * scale));
            LodSettings.ScaleDistancesToMaxRange(fadeEnd);
        }

        ValidateParameters();
        SyncShaderProperties();
    }

    /// <summary>
    /// Restaura integralmente o preset salvo antes de aplicar Campo Contínuo ou Campo Exuberante.
    /// </summary>
    public bool RestorePreviousPreset()
    {
        if (_previousPresetSnapshot == null)
            return false;

        PresetSnapshot snap = _previousPresetSnapshot;
        _previousPresetSnapshot = null;

        _renderingMode = snap.RenderingMode;
        _distributionMode = snap.DistributionMode;
        _distributionVersion = snap.DistributionVersion;
        _instanceFormat = snap.InstanceFormat;
        _colorSourceMode = snap.ColorSourceMode;
        _enableProximityStreaming = snap.EnableProximityStreaming;
        _useFixedSeed = snap.UseFixedSeed;
        _memoryBudgetMiB = snap.MemoryBudgetMiB;
        _enableNearSubcells = snap.EnableNearSubcells;
        _nearSubcell4mRadius = snap.NearSubcell4mRadius;
        _nearSubcell8mRadius = snap.NearSubcell8mRadius;
        _widthCompensationEnabled = snap.WidthCompensationEnabled;
        _maxWidthMultiplier = snap.MaxWidthMultiplier;
        _bladeCurvatureStrength = snap.BladeCurvatureStrength;
        _bladeCurvatureVariation = snap.BladeCurvatureVariation;
        _bladeTwistDegrees = snap.BladeTwistDegrees;
        _bladeTwistVariation = snap.BladeTwistVariation;
        _continuousFieldEnabled = snap.ContinuousFieldEnabled;
        _maxRenderDistance = snap.MaxRenderDistance;
        _distanceFadeStart = snap.DistanceFadeStart;
        _distanceFadeEnd = snap.DistanceFadeEnd;
        _colorBlendStart = snap.ColorBlendStart;
        _colorBlendEnd = snap.ColorBlendEnd;
        _streamingPreloadRadius = snap.StreamingPreloadRadius;
        _streamingUnloadRadius = snap.StreamingUnloadRadius;
        _groundCoverageStrength = snap.GroundCoverageStrength;
        _groundPaletteInfluence = snap.GroundPaletteInfluence;
        _nearGroundCoverageWeight = snap.NearGroundCoverageWeight;
        _lodSettings = snap.LodSettings != null ? snap.LodSettings.Clone() : new GrassLodSettings();

        if (_bladeTypesList != null && snap.SpeciesRootFillEnabled != null)
        {
            int count = Mathf.Min(_bladeTypesList.Count, snap.SpeciesRootFillEnabled.Length);
            for (int i = 0; i < count; i++)
            {
                if (_bladeTypesList[i] != null)
                {
                    _bladeTypesList[i].ClumpSettings.RootFill.Enabled = snap.SpeciesRootFillEnabled[i];
                    if (snap.SpeciesMaxFillBlades != null && i < snap.SpeciesMaxFillBlades.Length)
                        _bladeTypesList[i].ClumpSettings.RootFill.MaxFillBlades = snap.SpeciesMaxFillBlades[i];
                }
            }
        }

        if (!snap.ApplyContinuousTerrainMaterial)
        {
            RestoreOriginalTerrainMaterial();
        }

        ValidateParameters();
        RebuildPaletteLut();
        SyncShaderProperties();
        return true;
    }

    private PresetSnapshot CapturePresetSnapshot()
    {
        bool[] rfFlags = null;
        int[] rfMaxBlades = null;
        if (_bladeTypesList != null)
        {
            rfFlags = new bool[_bladeTypesList.Count];
            rfMaxBlades = new int[_bladeTypesList.Count];
            for (int i = 0; i < _bladeTypesList.Count; i++)
            {
                rfFlags[i] = _bladeTypesList[i] != null && _bladeTypesList[i].ClumpSettings.RootFill.Enabled;
                rfMaxBlades[i] = _bladeTypesList[i] != null ? _bladeTypesList[i].ClumpSettings.RootFill.MaxFillBlades : 7;
            }
        }

        return new PresetSnapshot
        {
            RenderingMode = _renderingMode,
            DistributionMode = _distributionMode,
            DistributionVersion = _distributionVersion,
            InstanceFormat = _instanceFormat,
            ColorSourceMode = _colorSourceMode,
            EnableProximityStreaming = _enableProximityStreaming,
            UseFixedSeed = _useFixedSeed,
            MemoryBudgetMiB = _memoryBudgetMiB,
            EnableNearSubcells = _enableNearSubcells,
            NearSubcell4mRadius = _nearSubcell4mRadius,
            NearSubcell8mRadius = _nearSubcell8mRadius,
            WidthCompensationEnabled = _widthCompensationEnabled,
            MaxWidthMultiplier = _maxWidthMultiplier,
            BladeCurvatureStrength = _bladeCurvatureStrength,
            BladeCurvatureVariation = _bladeCurvatureVariation,
            BladeTwistDegrees = _bladeTwistDegrees,
            BladeTwistVariation = _bladeTwistVariation,
            ContinuousFieldEnabled = _continuousFieldEnabled,
            ApplyContinuousTerrainMaterial = _applyContinuousTerrainMaterial,
            MaxRenderDistance = _maxRenderDistance,
            DistanceFadeStart = _distanceFadeStart,
            DistanceFadeEnd = _distanceFadeEnd,
            ColorBlendStart = _colorBlendStart,
            ColorBlendEnd = _colorBlendEnd,
            StreamingPreloadRadius = _streamingPreloadRadius,
            StreamingUnloadRadius = _streamingUnloadRadius,
            GroundCoverageStrength = _groundCoverageStrength,
            GroundPaletteInfluence = _groundPaletteInfluence,
            NearGroundCoverageWeight = _nearGroundCoverageWeight,
            LodSettings = LodSettings.Clone(),
            SpeciesRootFillEnabled = rfFlags,
            SpeciesMaxFillBlades = rfMaxBlades
        };
    }

    /// <summary>
    /// Converte a porcentagem configurada em tufos/m², folhas visuais/m² e triângulos/m² (base e faixa 0–5 m).
    /// </summary>
    public void EstimateDensityConversion(
        out float baseClumpsPerM2,
        out float nearClumpsPerM2,
        out float baseVisualBladesPerM2,
        out float nearVisualBladesPerM2,
        out float nearTrianglesPerM2)
    {
        int basePrimary = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0] != null
            ? (_distributionMode == GrassDistributionMode.Clumps ? _bladeTypesList[0].ClumpSettings.BladesPerClump : 1)
            : 1;
        bool fillOn = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0] != null &&
                      _distributionMode == GrassDistributionMode.Clumps && _bladeTypesList[0].ClumpSettings.RootFill.Enabled;
        int maxFill = fillOn ? _bladeTypesList[0].ClumpSettings.RootFill.MaxFillBlades : 0;

        GrassLodBand band0 = LodSettings.GetBand(0);
        float nearMult = _distributionVersion == GrassDistributionVersion.ProgressiveV2
            ? band0.ResidentDensityMultiplier
            : band0.SafeDrawDensityFraction;

        float basePrimaryPerM2 = _distributionMode == GrassDistributionMode.Clumps ? _targetBladesPerSquareMeter : _grassDensity;
        baseClumpsPerM2 = basePrimaryPerM2 / Mathf.Max(1, basePrimary);
        nearClumpsPerM2 = baseClumpsPerM2 * nearMult;

        int fillAtNear = band0.ResolveFillBladeCount(maxFill, fillOn);
        int primaryAtNear = _distributionMode == GrassDistributionMode.Clumps ? band0.ResolvePrimaryBladeCount(basePrimary) : 1;
        baseVisualBladesPerM2 = baseClumpsPerM2 * (basePrimary + (fillOn ? maxFill : 0));
        nearVisualBladesPerM2 = nearClumpsPerM2 * (primaryAtNear + fillAtNear);
        nearTrianglesPerM2 = nearClumpsPerM2 * band0.EstimateTrianglesPerClump(basePrimary, maxFill, fillOn);
    }

    /// <summary>
    /// Estima o custo de memória (MiB) caso a GPU seja incompatível com instancing indireto e caia para ChunkMeshes.
    /// </summary>
    public float EstimateFullMapFallbackCostMiB()
    {
        float terrainAreaM2 = 512f * 512f;
        if (TerrainInstance != null && TerrainInstance.terrainData != null)
        {
            Vector3 sz = TerrainInstance.terrainData.size;
            terrainAreaM2 = sz.x * sz.z;
        }

        float bladesPerM2 = _distributionMode == GrassDistributionMode.Clumps ? _targetBladesPerSquareMeter : _grassDensity;
        int segs = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0] != null && _bladeTypesList[0].SegmentsList != null
            ? _bladeTypesList[0].SegmentsList.Count
            : 2;
        int vertsPerBlade = segs * 4 + 3;
        long bytesPerBlade = vertsPerBlade * (GrassMeshBuilder.BytesPerVertexBase + GrassMeshBuilder.BytesPerVertexUV1 + GrassMeshBuilder.BytesPerVertexUV2) + (segs * 6 + 3) * 4L;
        return (float)(terrainAreaM2 * bladesPerM2 * bytesPerBlade / (1024d * 1024d));
    }

    /// <summary>
    /// Estima a contagem de tufos, folhas e triângulos por faixa no alcance configurado antes de gerar.
    /// </summary>
    public void EstimatePreApplyStats(out long estimatedClumpsInRange, out long estimatedPrimaryBladesInRange, out long estimatedNearTrianglesPerClump)
    {
        estimatedClumpsInRange = 0;
        estimatedPrimaryBladesInRange = 0;
        estimatedNearTrianglesPerClump = 5;

        float areaM2 = Mathf.PI * _maxRenderDistance * _maxRenderDistance;
        if (TerrainInstance != null && TerrainInstance.terrainData != null)
        {
            Vector3 sz = TerrainInstance.terrainData.size;
            areaM2 = Mathf.Min(areaM2, sz.x * sz.z);
        }

        int basePrimary = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0] != null
            ? (_distributionMode == GrassDistributionMode.Clumps ? _bladeTypesList[0].ClumpSettings.BladesPerClump : 1)
            : 1;
        bool fillOn = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0] != null &&
                      _distributionMode == GrassDistributionMode.Clumps && _bladeTypesList[0].ClumpSettings.RootFill.Enabled;
        int maxFill = fillOn ? _bladeTypesList[0].ClumpSettings.RootFill.MaxFillBlades : 0;

        estimatedNearTrianglesPerClump = LodSettings.GetBand(0).EstimateTrianglesPerClump(basePrimary, maxFill, fillOn);

        float bladesPerM2 = _distributionMode == GrassDistributionMode.Clumps ? _targetBladesPerSquareMeter : _grassDensity;
        estimatedPrimaryBladesInRange = (long)(areaM2 * bladesPerM2);
        estimatedClumpsInRange = (long)(estimatedPrimaryBladesInRange / Mathf.Max(1, basePrimary));
    }

    /// <summary>
    /// Reconstrói ou atualiza in-place a LUT 256×N de gradientes das espécies (ao vivo, sem reconstruir geometria).
    /// </summary>
    public void RebuildPaletteLut()
    {
        GrassPaletteLutBuilder.BuildOrUpdateLut(
            _bladeTypesList,
            ref _paletteLutTexture,
            _speciesColorParamsBuffer,
            _speciesVariationParamsBuffer
        );
        _lastGenerationMetrics.PaletteLutMemoryBytes = GrassPaletteLutBuilder.EstimateLutBytes(_bladeTypesList != null ? _bladeTypesList.Count : 1);
    }

    private void ReleasePaletteLut()
    {
        if (_paletteLutTexture != null)
        {
            if (Application.isPlaying)
                Destroy(_paletteLutTexture);
            else
                DestroyImmediate(_paletteLutTexture);
            _paletteLutTexture = null;
        }
    }

    /// <summary>
    /// Calcula hash determinístico das configurações estruturais que exigem reconstrução do campo.
    /// Alterações puramente ao vivo (paletas, vento, fade, cores globais) não invalidam o hash.
    /// </summary>
    public int ComputeGenerationConfigHash()
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + (int)_renderingMode;
            h = h * 31 + (int)_distributionMode;
            h = h * 31 + (int)_distributionVersion;
            h = h * 31 + (int)_instanceFormat;
            h = h * 31 + (_enableProximityStreaming ? 1 : 0);
            h = h * 31 + (_enableNearSubcells ? 1 : 0);
            h = h * 31 + Mathf.RoundToInt(_nearSubcell4mRadius * 10f);
            h = h * 31 + Mathf.RoundToInt(_nearSubcell8mRadius * 10f);
            h = h * 31 + _chunkSize;
            h = h * 31 + _grassDensity;
            h = h * 31 + Mathf.RoundToInt(_targetBladesPerSquareMeter * 100f);
            h = h * 31 + Mathf.RoundToInt(_leafDispersion * 100f);
            h = h * 31 + _maxVerticesPerChunk;
            h = h * 31 + (_useFixedSeed ? _randomSeed : 0);
            h = h * 31 + (int)_noiseSpaceMode;
            h = h * 31 + Mathf.RoundToInt(_perlinNoiseScale * 1000f);
            h = h * 31 + Mathf.RoundToInt(_clumpingScale * 100f);
            h = h * 31 + Mathf.RoundToInt(_perlinWorldScaleMeters * 100f);
            h = h * 31 + Mathf.RoundToInt(_clumpingWorldScaleMeters * 100f);
            h = h * 31 + (_densityMap != null ? _densityMap.GetInstanceID() : 0);
            h = h * 31 + Mathf.RoundToInt(_minimumAcceptableNoise * 1000f);
            h = h * 31 + Mathf.RoundToInt(_terrainNormalBlend * 100f);
            h = h * 31 + Mathf.RoundToInt(_minScaleMultiplier * 100f);
            h = h * 31 + Mathf.RoundToInt(_maxScaleMultiplier * 100f);
            h = h * 31 + (_terrainColorMap != null ? 1 : 0);

            if (_grassLayersList != null)
            {
                h = h * 31 + _grassLayersList.Count;
                for (int i = 0; i < _grassLayersList.Count; i++)
                {
                    if (_grassLayersList[i] == null) continue;
                    h = h * 31 + _grassLayersList[i].LayerIndex;
                    h = h * 31 + (_grassLayersList[i].CanGenerateGrass ? 1 : 0);
                }
            }

            if (_bladeTypesList != null)
            {
                h = h * 31 + _bladeTypesList.Count;
                for (int i = 0; i < _bladeTypesList.Count; i++)
                {
                    BladeType bt = _bladeTypesList[i];
                    if (bt == null) continue;
                    h = h * 31 + Mathf.RoundToInt(bt.BladeSize.x * 1000f);
                    h = h * 31 + Mathf.RoundToInt(bt.BladeSize.y * 1000f);
                    h = h * 31 + Mathf.RoundToInt(bt.SpeciesWeight * 100f);
                    h = h * 31 + bt.ClumpSettings.BladesPerClump;
                    h = h * 31 + Mathf.RoundToInt(bt.ClumpSettings.ClumpRadius * 1000f);
                    h = h * 31 + Mathf.RoundToInt(bt.ClumpSettings.DominantDirectionDegrees * 10f);
                    h = h * 31 + Mathf.RoundToInt(bt.ClumpSettings.AngularDispersion * 1000f);
                    h = h * 31 + Mathf.RoundToInt(bt.ClumpSettings.TiltDegrees * 10f);
                    h = h * 31 + Mathf.RoundToInt(bt.ClumpSettings.OpeningAngleDegrees * 10f);
                    h = h * 31 + Mathf.RoundToInt(bt.ClumpSettings.IndividualTiltVariationDegrees * 10f);
                    h = h * 31 + (bt.ClumpSettings.RootFill.Enabled ? 1 : 0);
                    h = h * 31 + bt.ClumpSettings.RootFill.MaxFillBlades;
                    h = h * 31 + (bt.SegmentsList != null ? bt.SegmentsList.Count : 0);
                    if (bt.SegmentsList != null)
                    {
                        for (int sg = 0; sg < bt.SegmentsList.Count; sg++)
                        {
                            h = h * 31 + Mathf.RoundToInt(bt.SegmentsList[sg].TopVerticesDistance * 10000f);
                            h = h * 31 + Mathf.RoundToInt(bt.SegmentsList[sg].HeightPercentage * 1000f);
                        }
                    }
                    GrassSpeciesHabitatSettings hab = bt.HabitatSettings;
                    h = h * 31 + (hab.UseAltitudeFilter ? 1 : 0);
                    h = h * 31 + Mathf.RoundToInt(hab.MinAltitudeMeters * 10f);
                    h = h * 31 + Mathf.RoundToInt(hab.MaxAltitudeMeters * 10f);
                    h = h * 31 + (hab.UseSlopeFilter ? 1 : 0);
                    h = h * 31 + Mathf.RoundToInt(hab.MinSlopeDegrees * 10f);
                    h = h * 31 + Mathf.RoundToInt(hab.MaxSlopeDegrees * 10f);
                    h = h * 31 + hab.LayerWeights.Count;
                    for (int lw = 0; lw < hab.LayerWeights.Count; lw++)
                    {
                        h = h * 31 + hab.LayerWeights[lw].LayerIndex;
                        h = h * 31 + Mathf.RoundToInt(hab.LayerWeights[lw].Weight * 1000f);
                    }
                }
            }

            h = h * 31 + (LodSettings.Enabled ? LodSettings.ActiveBandCount : 0);

            return h == 0 ? 1 : h;
        }
    }

    public GrassInstanceLayoutInfo GetEffectiveInstanceLayoutPreview()
    {
        bool requiresBaked = _colorSourceMode == GrassColorSourceMode.Legacy && _terrainColorMap == null;
        return GrassInstanceLayoutInfo.Create(_instanceFormat, requiresBaked);
    }

    private void InitializeSystem()
    {
        _terrainInstance = GetComponent<Terrain>();
        if (_mainCamera == null)
            _mainCamera = Camera.main;

        if (_terrainPropertyBlock == null)
            _terrainPropertyBlock = new MaterialPropertyBlock();

        UpdateTerrainRenderBounds();

        if (Application.isPlaying && _terrainInstance != null && _terrainInstance.terrainData != null && _canInteract)
        {
            int resolution = _terrainInstance.terrainData.heightmapResolution;
            RenderTextureDescriptor descriptor = new RenderTextureDescriptor(resolution, resolution, RenderTextureFormat.ARGBFloat)
            {
                enableRandomWrite = true
            };

            if (_interactionMap1 == null)
            {
                _interactionMap1 = new RenderTexture(descriptor);
                _interactionMap1.Create();
            }
            if (_interactionMap2 == null)
            {
                _interactionMap2 = new RenderTexture(descriptor);
                _interactionMap2.Create();
            }
        }
    }

    private void UpdateTerrainRenderBounds()
    {
        if (_terrainInstance != null && _terrainInstance.terrainData != null)
        {
            Vector3 pos = _terrainInstance.GetPosition();
            Vector3 size = _terrainInstance.terrainData.size;
            _terrainRenderBounds = new Bounds(pos + size * 0.5f, size + Vector3.one * 16f);
        }
        else
        {
            _terrainRenderBounds = new Bounds(Vector3.zero, Vector3.one * 2048f);
        }
    }

    public int RecoverExistingChunksIfNeeded()
    {
        if (_activeChunksList.Count > 0)
        {
            bool anyValid = false;
            for (int i = 0; i < _activeChunksList.Count; i++)
            {
                if (_activeChunksList[i] != null && _activeChunksList[i].ChunkRenderer != null)
                {
                    anyValid = true;
                    break;
                }
            }
            if (anyValid)
                return _activeChunksList.Count;
        }

        Transform container = transform.Find(GrassContainerName);
        int recovered = _cullingSystem.RecoverChunksFromContainer(container, _activeChunksList, out _hasLegacyMeshesWithoutUV1);
        _lastGenerationMetrics.HasLegacyMeshesWithoutUV1 = _hasLegacyMeshesWithoutUV1;
        _lastGenerationMetrics.OwnedMeshCount = CountOwnedMeshesInActiveChunks();

        if (recovered > 0)
        {
            int totalBlades = 0;
            int totalVerts = 0;
            bool anyTagWithColorMap = false;
            bool hasAnyOwnershipTag = false;
            for (int i = 0; i < _activeChunksList.Count; i++)
            {
                GrassChunk ch = _activeChunksList[i];
                if (ch == null) continue;
                totalBlades += ch.BladeCount;
                totalVerts += ch.VertexCount;
                if (ch.OwnershipTag != null)
                {
                    hasAnyOwnershipTag = true;
                    if (ch.OwnershipTag.GeneratedWithColorMap)
                        anyTagWithColorMap = true;
                }
            }

            if (_lastGenerationMetrics.TotalChunks == 0)
            {
                _lastGenerationMetrics.TotalChunks = recovered;
                _lastGenerationMetrics.ResidentChunks = recovered;
                _lastGenerationMetrics.ResidentBlades = totalBlades;
                _lastGenerationMetrics.TotalBlades = totalBlades;
                _lastGenerationMetrics.TotalVertices = totalVerts;
                if (hasAnyOwnershipTag)
                    _lastGenerationMetrics.GeneratedWithColorMap = anyTagWithColorMap;
            }
        }

        return recovered;
    }

    public float CalculateMaxBladeHeight()
    {
        float maxBladeHeight = 1f;
        if (_bladeTypesList != null)
        {
            for (int i = 0; i < _bladeTypesList.Count; i++)
            {
                if (_bladeTypesList[i] != null)
                {
                    maxBladeHeight = Mathf.Max(maxBladeHeight, _bladeTypesList[i].BladeSize.y * _maxScaleMultiplier);
                }
            }
        }
        return maxBladeHeight;
    }

    public float CalculateMaxDeformationMargin()
    {
        float maxBladeHeight = CalculateMaxBladeHeight();
        float maxBladeWidth = 0.06f;
        float maxEffectiveCurvature = _bladeCurvatureStrength;
        float maxEffectiveTwist = _bladeTwistDegrees;
        if (_bladeTypesList != null)
        {
            for (int i = 0; i < _bladeTypesList.Count; i++)
            {
                BladeType bt = _bladeTypesList[i];
                if (bt == null) continue;
                maxBladeWidth = Mathf.Max(maxBladeWidth, bt.BladeSize.x * _maxScaleMultiplier);
                if (bt.ClumpSettings.UseCustomBladeShape)
                {
                    maxEffectiveCurvature = Mathf.Max(maxEffectiveCurvature, bt.ClumpSettings.BladeCurvature);
                    maxEffectiveTwist = Mathf.Max(maxEffectiveTwist, bt.ClumpSettings.MaxTwistDegrees);
                }
            }
        }

        float windMargin = _isWindEnabled ? Mathf.Abs(_windStrength) * (1.5f + Mathf.Abs(_windTurbulence)) : 0f;
        float interactionMargin = _canInteract ? Mathf.Max(maxBladeHeight, Mathf.Abs(_interactionStrength)) : 0f;
        float curvatureMargin = maxEffectiveCurvature > 0.001f ? maxBladeHeight * Mathf.Clamp(maxEffectiveCurvature * (1f + _bladeCurvatureVariation), 0f, 0.85f) : 0f;
        float widthMargin = _widthCompensationEnabled ? maxBladeWidth * Mathf.Max(0f, _maxWidthMultiplier - 1f) * 0.5f : 0f;
        float twistMargin = maxEffectiveTwist > 0.01f ? maxBladeWidth * (_widthCompensationEnabled ? _maxWidthMultiplier : 1f) * 0.5f : 0f;
        return Mathf.Max(0.25f, windMargin + interactionMargin + curvatureMargin + widthMargin + twistMargin);
    }

    public GrassDistributionSettings BuildDistributionSettings(int effectiveSeed)
    {
        return new GrassDistributionSettings
        {
            ChunkSize = _chunkSize,
            GrassDensity = _grassDensity,
            TargetBladesPerSquareMeter = _targetBladesPerSquareMeter,
            DistributionMode = _distributionMode,
            DistributionVersion = _distributionVersion,
            LeafDispersion = _leafDispersion,
            MinTextureWeight = 0.5f,
            PerlinNoiseScale = _perlinNoiseScale,
            ClumpingScale = _clumpingScale,
            NoiseSpaceMode = _noiseSpaceMode,
            PerlinWorldScaleMeters = _perlinWorldScaleMeters,
            ClumpingWorldScaleMeters = _clumpingWorldScaleMeters,
            DensityMap = _densityMap,
            MinimumAcceptableNoise = _minimumAcceptableNoise,
            TerrainNormalBlend = _terrainNormalBlend,
            MinScaleMultiplier = _minScaleMultiplier,
            MaxScaleMultiplier = _maxScaleMultiplier,
            HasTerrainColorMap = _terrainColorMap != null,
            Seed = effectiveSeed
        };
    }

    /// <summary>
    /// Gera uma prévia temporária de até 32×32 m centrada em worldCenter usando o mesmo sampler e seed do campo.
    /// Oculta chunks sobrepostos durante a prévia para nunca desenhar duas vezes a mesma região.
    /// </summary>
    public bool BuildLocalPreview(Vector3 worldCenter, float regionSizeMeters = 24f)
    {
        ClearLocalPreview();
        InitializeSystem();
        ValidateParameters();
        RebuildPaletteLut();

        TerrainDataProcessor processor = new TerrainDataProcessor();
        if (!processor.TryInitialize(_terrainInstance))
            return false;

        int seed = _useFixedSeed ? _randomSeed : 1337;
        GrassDistributionSampler sampler = new GrassDistributionSampler(processor, _grassLayersList, _bladeTypesList, BuildDistributionSettings(seed));

        _localPreviewContainer = new GameObject(GrassPreviewContainerName)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        _localPreviewContainer.transform.SetParent(transform, false);

        GrassMeshBuilder builder = new GrassMeshBuilder(processor, _localPreviewContainer.transform, _grassMaterial);
        _localPreviewChunk = builder.BuildLocalPreviewRegion(
            sampler,
            _bladeTypesList,
            worldCenter,
            Mathf.Clamp(regionSizeMeters, 4f, 32f),
            _maxVerticesPerChunk,
            _terrainColorMap != null,
            CalculateMaxDeformationMargin(),
            seed,
            out _localPreviewBladeCount
        );

        if (_localPreviewChunk == null)
        {
            ClearLocalPreview();
            return false;
        }

        _localPreviewChunk.ChunkGameObject.hideFlags = HideFlags.HideAndDontSave;
        if (_localPreviewChunk.ChunkMeshFilter != null && _localPreviewChunk.ChunkMeshFilter.sharedMesh != null)
        {
            _localPreviewChunk.ChunkMeshFilter.sharedMesh.hideFlags = HideFlags.HideAndDontSave;
        }

        // Oculta temporariamente chunks do campo principal que se sobrepõem à prévia
        Bounds previewBounds = _localPreviewChunk.ChunkBounds;
        for (int i = 0; i < _activeChunksList.Count; i++)
        {
            GrassChunk ch = _activeChunksList[i];
            if (ch != null && ch.ChunkRenderer != null && ch.ChunkRenderer.enabled && ch.ChunkBounds.Intersects(previewBounds))
            {
                ch.ChunkRenderer.enabled = false;
                _hiddenByPreviewRenderers.Add(ch.ChunkRenderer);
            }
        }

        SyncShaderProperties();
        return true;
    }

    public void ClearLocalPreview()
    {
        for (int i = 0; i < _hiddenByPreviewRenderers.Count; i++)
        {
            if (_hiddenByPreviewRenderers[i] != null)
            {
                _hiddenByPreviewRenderers[i].enabled = true;
            }
        }
        _hiddenByPreviewRenderers.Clear();

        if (_localPreviewChunk != null && _localPreviewChunk.ChunkMeshFilter != null && _localPreviewChunk.ChunkMeshFilter.sharedMesh != null)
        {
            Mesh previewMesh = _localPreviewChunk.ChunkMeshFilter.sharedMesh;
            _localPreviewChunk.ChunkMeshFilter.sharedMesh = null;
            if (Application.isPlaying)
                Destroy(previewMesh);
            else
                DestroyImmediate(previewMesh);
        }

        if (_localPreviewContainer != null)
        {
            if (Application.isPlaying)
                Destroy(_localPreviewContainer);
            else
                DestroyImmediate(_localPreviewContainer);
        }

        _localPreviewContainer = null;
        _localPreviewChunk = null;
        _localPreviewBladeCount = 0;
    }

    public void CancelPendingStreaming()
    {
        if (_streamingManager.IsInitialized)
        {
            _streamingManager.Reset();
        }
    }

    [ContextMenu("Gerar Grama")]
    public void GenerateGrass()
    {
        ClearLocalPreview();
        InitializeSystem();
        ValidateParameters();
        RebuildPaletteLut();
        ClearOldGrass();

        TerrainDataProcessor terrainProcessor = new TerrainDataProcessor();
        if (!terrainProcessor.TryInitialize(_terrainInstance))
        {
            UnityEngine.Debug.LogError("GrassGenerationController: Falha ao inicializar TerrainDataProcessor.");
            return;
        }

        int effectiveSeed = _useFixedSeed ? _randomSeed : Environment.TickCount;
        _generationCounter++;

        bool useIndirect = _renderingMode == GrassRenderingMode.IndirectInstanced;
        string fallbackReason = string.Empty;
        if (useIndirect && !GrassIndirectRenderer.IsPlatformSupported())
        {
            fallbackReason = "GPU/Plataforma sem suporte a RenderMeshIndirect (SM 4.5+). Usando ChunkMeshes.";
            UnityEngine.Debug.LogWarning($"GrassGenerationController: {fallbackReason}");
            useIndirect = false;
        }

        if (useIndirect)
        {
            GenerateIndirectGrass(terrainProcessor, effectiveSeed);
        }
        else
        {
            GenerateChunkMeshGrass(terrainProcessor, effectiveSeed, fallbackReason);
        }

        _lastGenerationMetrics.RequestedRenderingMode = _renderingMode;
        _lastGenerationMetrics.FallbackReason = fallbackReason;
        _lastGenerationMetrics.TextureMapsMemoryBytes = EstimateAssignedTextureMapsBytes();
        _lastGenerationMetrics.PaletteLutMemoryBytes = GrassPaletteLutBuilder.EstimateLutBytes(_bladeTypesList != null ? _bladeTypesList.Count : 1);
        _lastGeneratedConfigHash = ComputeGenerationConfigHash();
        SyncShaderProperties();
    }

    private void GenerateChunkMeshGrass(TerrainDataProcessor terrainProcessor, int effectiveSeed, string fallbackReason)
    {
        _isIndirectActive = false;

        GameObject containerObject = new GameObject(GrassContainerName);
        containerObject.transform.SetParent(transform, worldPositionStays: false);
        containerObject.transform.localPosition = Vector3.zero;
        containerObject.transform.localRotation = Quaternion.identity;
        containerObject.transform.localScale = Vector3.one;

        try
        {
            GrassMeshBuilder meshBuilder = new GrassMeshBuilder(terrainProcessor, containerObject.transform, _grassMaterial);
            float deformationPadding = CalculateMaxDeformationMargin();
            long budgetBytes = (long)(_memoryBudgetMiB * 1024f * 1024f);

            List<GrassChunk> generatedChunks = meshBuilder.BuildGrassChunksList(
                _chunkSize,
                _grassDensity,
                _leafDispersion,
                _grassLayersList,
                _bladeTypesList,
                0.5f,
                _perlinNoiseScale,
                _clumpingScale,
                _minimumAcceptableNoise,
                _maxVerticesPerChunk,
                _terrainNormalBlend,
                _minScaleMultiplier,
                _maxScaleMultiplier,
                _terrainColorMap != null,
                deformationPadding,
                out _lastGenerationMetrics,
                randomSeed: effectiveSeed,
                generationId: _generationCounter,
                markNoLongerReadableInRuntime: _markRuntimeMeshesNoLongerReadable,
                maxMemoryBudgetBytes: budgetBytes,
                distributionMode: _distributionMode,
                targetBladesPerSquareMeter: _targetBladesPerSquareMeter,
                noiseSpaceMode: _noiseSpaceMode,
                perlinWorldScaleMeters: _perlinWorldScaleMeters,
                clumpingWorldScaleMeters: _clumpingWorldScaleMeters,
                densityMap: _densityMap,
                bladeCurvatureStrength: _bladeCurvatureStrength,
                bladeCurvatureVariation: _bladeCurvatureVariation,
                bladeTwistDegrees: _bladeTwistDegrees,
                bladeTwistVariation: _bladeTwistVariation
            );

            _lastGenerationMetrics.FallbackReason = fallbackReason;
            _activeChunksList.Clear();
            _activeChunksList.AddRange(generatedChunks);
            _hasLegacyMeshesWithoutUV1 = _lastGenerationMetrics.HasLegacyMeshesWithoutUV1;

            if (_lastGenerationMetrics.GenerationAbortedByBudget)
            {
                UnityEngine.Debug.LogWarning($"GrassGenerationController: {_lastGenerationMetrics.AbortReason}");
            }

            UnityEngine.Debug.Log(
                $"[ChunkMeshes / {_distributionMode}] Concluído em {_lastGenerationMetrics.LastGenerationTimeMs:F1} ms | " +
                $"Chunks: {_lastGenerationMetrics.ResidentChunks} | " +
                $"Tufos/Folhas: {_lastGenerationMetrics.ResidentClumps:N0} / {_lastGenerationMetrics.ResidentBlades:N0} | " +
                $"Memória própria: {_lastGenerationMetrics.TotalOwnGeometryAndBuffersMiB:F2} MiB"
            );
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"GrassGenerationController: Erro durante geração de meshes. Limpando recursos parciais. {ex}");
            ClearOldGrass();
        }
    }

    private void GenerateIndirectGrass(TerrainDataProcessor terrainProcessor, int effectiveSeed)
    {
        if (_bladeTypesList == null || _bladeTypesList.Count == 0)
        {
            UnityEngine.Debug.LogWarning("GrassGenerationController: Nenhum BladeType configurado.");
            return;
        }

        Stopwatch sw = Stopwatch.StartNew();
        long budgetBytes = (long)(_memoryBudgetMiB * 1024f * 1024f);
        bool requiresPerInstanceBaked = _colorSourceMode == GrassColorSourceMode.Legacy && _terrainColorMap == null;

        if (!_indirectRenderer.Initialize(
            _bladeTypesList,
            _indirectGrassMaterial,
            budgetBytes,
            GrassIndirectRenderer.DefaultBlockInstanceCapacity,
            _instanceFormat,
            requiresPerInstanceBaked,
            _distributionMode,
            _minScaleMultiplier,
            _maxScaleMultiplier,
            effectiveSeed,
            LodSettings))
        {
            UnityEngine.Debug.LogError("GrassGenerationController: Falha ao inicializar GrassIndirectRenderer.");
            return;
        }

        GrassDistributionSampler sampler = new GrassDistributionSampler(
            terrainProcessor, _grassLayersList, _bladeTypesList, BuildDistributionSettings(effectiveSeed));
        float maxBladeHeight = CalculateMaxBladeHeight();
        float deformationPadding = CalculateMaxDeformationMargin();

        _lastGenerationMetrics = new GrassGenerationMetrics
        {
            RequestedRenderingMode = _renderingMode,
            ActiveRenderingMode = GrassRenderingMode.IndirectInstanced,
            ActiveDistributionMode = _distributionMode,
            ActiveDistributionVersion = _distributionVersion,
            ActiveInstanceFormat = _indirectRenderer.ActiveLayout.Format,
            IsStreamingEnabled = _enableProximityStreaming,
            RandomSeed = effectiveSeed,
            GeneratedWithColorMap = _terrainColorMap != null,
            HasLegacyMeshesWithoutUV1 = false
        };

        try
        {
            if (_enableProximityStreaming)
            {
                _streamingManager.Initialize(sampler, _indirectRenderer, _chunkSize, maxBladeHeight, deformationPadding);
                _streamingManager.ConfigureAsyncBurst(_bladeTypesList, _useAsyncBurstStreaming);
                _lastGenerationMetrics.TotalChunks = _streamingManager.TotalGridChunks;

                Camera refCam = GetActiveReferenceCamera();
                if (refCam != null)
                {
                    GeometryUtility.CalculateFrustumPlanes(refCam, _streamingFrustumPlanes);
                    _prevRuntimeCamPos = refCam.transform.position;
                    _hasPrevRuntimeCamPos = true;

                    _streamingManager.UpdateStreaming(
                        refCam.transform.position,
                        _maxRenderDistance,
                        _streamingPreloadRadius,
                        _streamingUnloadRadius,
                        Mathf.Max(4f, _streamingMaxBuildMsPerFrame),
                        (long)(_streamingMaxUploadMiBPerFrame * 1024f * 1024f),
                        _terrainNormalBlend,
                        hasBakedTerrainColor: requiresPerInstanceBaked,
                        lodSettings: LodSettings,
                        distanceMetric: _distanceMetric,
                        enableNearSubcells: _enableNearSubcells,
                        nearSubcell4mRadius: _nearSubcell4mRadius,
                        nearSubcell8mRadius: _nearSubcell8mRadius,
                        cameraForward: refCam.transform.forward,
                        cameraVelocity: Vector3.zero,
                        lookAheadSeconds: _streamingLookAheadSeconds,
                        rearCoverageRadius: _streamingRearCoverageRadius,
                        frustumPlanes: _streamingFrustumPlanes
                    );
                }
            }
            else
            {
                sampler.GetChunkGridDimensions(_chunkSize, out int countX, out int countZ);
                _lastGenerationMetrics.TotalChunks = countX * countZ;

                Vector3 terrainOrigin = terrainProcessor.TerrainPosition;
                long peakBytes = 0L;

                for (int cx = 0; cx < countX; cx++)
                {
                    for (int cz = 0; cz < countZ; cz++)
                    {
                        int count = sampler.SampleChunk(cx, cz, _chunkSize, _indirectSampleScratch, out Bounds sampleBounds);
                        for (int k = 0; k < count; k++)
                        {
                            _lastGenerationMetrics.PotentialBlades += Mathf.Max(1, _indirectSampleScratch[k].ClumpBladeCount);
                        }

                        if (count == 0)
                            continue;

                        // Agrupa por espécie e ordena por prioridade determinística de LOD (subconjuntos aninhados por espécie)
                        if (_indirectRenderer.SpeciesCount > 1 || LodSettings.Enabled)
                        {
                            GrassDistributionSampler.SortSamplesBySpeciesAndLodPriority(_indirectSampleScratch);
                        }

                        sampleBounds.Expand(new Vector3(deformationPadding * 2f, (maxBladeHeight + deformationPadding) * 2f, deformationPadding * 2f));
                        _indirectRenderer.ExternalOverheadBytes = (long)_indirectSampleScratch.Capacity * 72L;

                        bool ok = _indirectRenderer.TryAllocateAndUploadChunk(
                            _indirectSampleScratch,
                            sampleBounds,
                            terrainOrigin,
                            _terrainNormalBlend,
                            requiresPerInstanceBaked,
                            out _
                        );

                        if (!ok)
                        {
                            _lastGenerationMetrics.BudgetExceeded = true;
                            _lastGenerationMetrics.GenerationAbortedByBudget = true;
                            _lastGenerationMetrics.AbortReason =
                                $"Orçamento global de {_memoryBudgetMiB:F0} MiB atingido no chunk ({cx},{cz}) com {_indirectRenderer.ResidentInstanceCount:N0} instâncias.";
                            break;
                        }

                        long curBytes = _indirectRenderer.TotalTrackedBudgetBytes;
                        if (curBytes > peakBytes) peakBytes = curBytes;
                    }

                    if (_lastGenerationMetrics.GenerationAbortedByBudget)
                        break;
                }

                _indirectSampleScratch.Clear();
                if (_indirectSampleScratch.Capacity > 16384) _indirectSampleScratch.Capacity = 16384;
                _indirectRenderer.TrimCpuStagingBuffer();
                _indirectRenderer.ExternalOverheadBytes = (long)_indirectSampleScratch.Capacity * 72L;
                _lastGenerationMetrics.PeakGenerationMemoryBytes = peakBytes;
            }

            sw.Stop();
            _isIndirectActive = true;
            _lastGenerationMetrics.LastGenerationTimeMs = (float)sw.Elapsed.TotalMilliseconds;
            RefreshIndirectMetrics();

            if (_lastGenerationMetrics.GenerationAbortedByBudget)
            {
                UnityEngine.Debug.LogWarning($"GrassGenerationController: {_lastGenerationMetrics.AbortReason}");
            }

            UnityEngine.Debug.Log(
                $"[IndirectInstanced / {_indirectRenderer.ActiveLayout.Format} / {_distributionMode}{(_enableProximityStreaming ? " + Streaming" : "")}] " +
                $"Pronto em {_lastGenerationMetrics.LastGenerationTimeMs:F1} ms | " +
                $"Blocos GPU: {_indirectRenderer.BlockCount} | " +
                $"Tufos/Folhas: {_lastGenerationMetrics.ResidentClumps:N0} / {_lastGenerationMetrics.ResidentBlades:N0} | " +
                $"Memória própria: {_lastGenerationMetrics.TotalOwnGeometryAndBuffersMiB:F2} MiB"
            );
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"GrassGenerationController: Erro durante geração indireta. Liberando buffers. {ex}");
            ReleaseIndirectResources();
        }
    }

    public int InvalidateTerrainRegion(Bounds worldBounds, TerrainInvalidationKind kind = TerrainInvalidationKind.AlphamapPaint)
    {
        if (kind == TerrainInvalidationKind.HeightSculpt)
            _trailMapSystem.InvalidateTerrainHeightmap();
        if (!_isIndirectActive || !_streamingManager.IsInitialized)
            return 0;

        int invalidated = _streamingManager.IsInitialized ? _streamingManager.InvalidateRegion(worldBounds, kind) : 0;

        // Atualiza também o trecho afetado do mapa de cobertura permanente (sem recalcular regiões distantes)
        if (_grassCoverageMap != null && _grassCoverageMap.isReadable)
        {
            TerrainDataProcessor proc = _streamingManager.IsInitialized
                ? null
                : new TerrainDataProcessor();
            if (proc != null && proc.TryInitialize(TerrainInstance))
            {
                GrassCoverageMapGenerator.UpdateCoverageRegion(
                    _grassCoverageMap,
                    _grassMeanColorMap,
                    worldBounds,
                    proc,
                    _grassLayersList,
                    _bladeTypesList,
                    BuildDistributionSettings(_useFixedSeed ? _randomSeed : 1337),
                    _regionalVariationScale
                );
            }
        }

        return invalidated;
    }

    [ContextMenu("Gerar Mapa de Cobertura")]
    public void GenerateCoverageMap()
    {
        InitializeSystem();
        ValidateParameters();

        TerrainDataProcessor proc = new TerrainDataProcessor();
        if (!proc.TryInitialize(_terrainInstance))
        {
            UnityEngine.Debug.LogError("GrassGenerationController: Terrain inválido para gerar o Mapa de Cobertura.");
            return;
        }

        int seed = _useFixedSeed ? _randomSeed : 1337;
        GrassCoverageMapGenerator.CoverageGenerationResult res = GrassCoverageMapGenerator.GenerateFullMaps(
            proc,
            _grassLayersList,
            _bladeTypesList,
            BuildDistributionSettings(seed),
            resolution: (int)_coverageMapResolution,
            generateMeanColorMap: true,
            regionalVariationScale: _regionalVariationScale,
            existingCoverageMap: _grassCoverageMap,
            existingMeanColorMap: _grassMeanColorMap
        );

        _grassCoverageMap = res.CoverageMap;
        _grassMeanColorMap = res.MeanColorMap;

#if UNITY_EDITOR
        if (!Application.isPlaying && _terrainInstance != null && _grassCoverageMap != null)
        {
            GrassCoverageMapGenerator.SaveMapsAsAssets(_terrainInstance, ref _grassCoverageMap, ref _grassMeanColorMap);
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif

        _lastGenerationMetrics.CoverageMapMemoryBytes = res.CoverageBytes;
        _lastGenerationMetrics.MeanColorMapMemoryBytes = res.MeanColorBytes;
        _lastGenerationMetrics.TextureMapsMemoryBytes = EstimateAssignedTextureMapsBytes();
        SyncShaderProperties();

        UnityEngine.Debug.Log(
            $"Mapa de cobertura gerado ({res.Resolution}×{res.Resolution} linear = {res.CoverageBytes / (1024f * 1024f):F2} MiB, " +
            $"cor média = {res.MeanColorBytes / (1024f * 1024f):F2} MiB, cobertura média = {res.AverageCoveredFraction * 100f:F1}%) em {res.GenerationTimeMs:F1} ms."
        );
    }

    public void RefreshCoverageMeanColorOnly()
    {
        if (_grassMeanColorMap == null || TerrainInstance == null)
            return;

        TerrainDataProcessor proc = new TerrainDataProcessor();
        if (!proc.TryInitialize(TerrainInstance))
            return;

        int seed = _useFixedSeed ? _randomSeed : 1337;
        _grassMeanColorMap = GrassCoverageMapGenerator.RebuildMeanColorMapOnly(
            proc,
            _grassLayersList,
            _bladeTypesList,
            BuildDistributionSettings(seed),
            (int)_coverageMapResolution,
            _grassMeanColorMap
        );
        SyncShaderProperties();
    }

    /// <summary>
    /// Ativa o material de Terrain compatível com URP ("Grass/TerrainContinuousLit"), preservando o material original para reversão.
    /// </summary>
    public bool EnableContinuousTerrainMaterial()
    {
        Terrain terrain = TerrainInstance;
        if (terrain == null)
            return false;

        if (_originalTerrainMaterial == null && terrain.materialTemplate != null &&
            (terrain.materialTemplate.shader == null || terrain.materialTemplate.shader.name != ContinuousTerrainShaderName))
        {
            _originalTerrainMaterial = terrain.materialTemplate;
        }

        if (_continuousTerrainMaterial == null)
        {
            Shader shader = Shader.Find(ContinuousTerrainShaderName);
            if (shader == null)
            {
                UnityEngine.Debug.LogError($"GrassGenerationController: Shader '{ContinuousTerrainShaderName}' não encontrado.");
                return false;
            }

            _continuousTerrainMaterial = new Material(shader)
            {
                name = $"M_{terrain.name}_ContinuousTerrainLit"
            };
            if (_originalTerrainMaterial != null)
            {
                _continuousTerrainMaterial.CopyMatchingPropertiesFromMaterial(_originalTerrainMaterial);
            }
        }

        terrain.materialTemplate = _continuousTerrainMaterial;
        _applyContinuousTerrainMaterial = true;
        SyncShaderProperties();
        return true;
    }

    /// <summary>
    /// Restaura o material original do Terrain sem alterar as camadas ou dados do terreno.
    /// </summary>
    public void RestoreOriginalTerrainMaterial()
    {
        Terrain terrain = TerrainInstance;
        if (terrain != null && terrain.materialTemplate == _continuousTerrainMaterial)
        {
            terrain.materialTemplate = _originalTerrainMaterial;
        }
        _applyContinuousTerrainMaterial = false;
        SyncShaderProperties();
    }

    private void UpdateIndirectRuntime()
    {
        Camera targetCamera = GetActiveReferenceCamera();
        bool requiresBaked = _colorSourceMode == GrassColorSourceMode.Legacy && _terrainColorMap == null;

        if (_enableProximityStreaming && _streamingManager.IsInitialized && targetCamera != null)
        {
            Vector3 camPos = targetCamera.transform.position;
            Vector3 camVel = Vector3.zero;
            if (_hasPrevRuntimeCamPos)
            {
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
                Vector3 rawVel = (camPos - _prevRuntimeCamPos) / dt;
                if (rawVel.sqrMagnitude <= 2500f) // ignora picos de teleporte (> 50 m/s)
                    camVel = rawVel;
            }
            _prevRuntimeCamPos = camPos;
            _hasPrevRuntimeCamPos = true;

            GeometryUtility.CalculateFrustumPlanes(targetCamera, _streamingFrustumPlanes);

            _streamingManager.UpdateStreaming(
                camPos,
                _maxRenderDistance,
                _streamingPreloadRadius,
                _streamingUnloadRadius,
                _streamingMaxBuildMsPerFrame,
                (long)(_streamingMaxUploadMiBPerFrame * 1024f * 1024f),
                _terrainNormalBlend,
                hasBakedTerrainColor: requiresBaked,
                lodSettings: LodSettings,
                distanceMetric: _distanceMetric,
                enableNearSubcells: _enableNearSubcells,
                nearSubcell4mRadius: _nearSubcell4mRadius,
                nearSubcell8mRadius: _nearSubcell8mRadius,
                cameraForward: targetCamera.transform.forward,
                cameraVelocity: camVel,
                lookAheadSeconds: _streamingLookAheadSeconds,
                rearCoverageRadius: _streamingRearCoverageRadius,
                frustumPlanes: _streamingFrustumPlanes
            );

            _liveCullingStats.TotalChunks = _streamingManager.TotalGridChunks;
            _liveCullingStats.PendingLoadChunks = _streamingManager.PendingRequestCount;
        }
        else
        {
            _liveCullingStats.TotalChunks = _indirectRenderer.ResidentChunkCount;
            _liveCullingStats.PendingLoadChunks = 0;
        }

        // Quando não-streaming, usa prefixo dinâmico de densidade LOD; quando streaming, densidade já é residente
        _indirectRenderer.RenderVisibleChunks(
            targetCamera,
            _shouldUseDistanceCulling,
            _maxRenderDistance,
            _shouldUseFrustumCulling,
            _frustumPadding,
            _terrainRenderBounds,
            ref _liveCullingStats,
            lodSettings: LodSettings,
            useDynamicDensityPrefixLod: !_enableProximityStreaming,
            distanceMetric: _distanceMetric,
            useGpuComputeCulling: _useGpuComputeCulling,
            useGpuTerrainOcclusion: _useGpuTerrainOcclusion,
            occlusionTerrain: _terrainInstance
        );

        _liveCullingStats.PreloadedNotVisibleChunks = Mathf.Max(0, _liveCullingStats.ResidentChunks - _liveCullingStats.VisibleChunks);
        RefreshIndirectMetrics();
    }

    private void RefreshIndirectMetrics()
    {
        Mesh refMesh = _indirectRenderer.ReferenceMesh;
        _lastGenerationMetrics.ActiveRenderingMode = GrassRenderingMode.IndirectInstanced;
        _lastGenerationMetrics.ActiveDistributionMode = _distributionMode;
        _lastGenerationMetrics.ActiveDistributionVersion = _distributionVersion;
        _lastGenerationMetrics.ActiveInstanceFormat = _indirectRenderer.ActiveLayout.Format;
        _lastGenerationMetrics.IsStreamingEnabled = _enableProximityStreaming;
        _lastGenerationMetrics.ResidentChunks = _indirectRenderer.ResidentChunkCount;
        _lastGenerationMetrics.VisibleChunks = _indirectRenderer.LastVisibleChunkCount;
        _lastGenerationMetrics.ResidentClumps = _indirectRenderer.ResidentInstanceCount;
        _lastGenerationMetrics.DrawnClumps = _indirectRenderer.LastDrawnInstanceCount;
        _lastGenerationMetrics.ResidentBlades = _indirectRenderer.ResidentBladesCount;
        _lastGenerationMetrics.TotalBlades = _indirectRenderer.ResidentBladesCount;
        _lastGenerationMetrics.DrawnBlades = _indirectRenderer.LastDrawnBladesCount;
        _lastGenerationMetrics.EstimatedDrawnTriangles = _indirectRenderer.LastEstimatedDrawnTriangles;
        _lastGenerationMetrics.TotalVertices = refMesh != null ? refMesh.vertexCount : 0;
        _lastGenerationMetrics.TotalTriangles = refMesh != null ? (int)(refMesh.GetIndexCount(0) / 3) : 0;
        _lastGenerationMetrics.OwnedMeshCount = _indirectRenderer.UniqueReferenceMeshCount;
        _lastGenerationMetrics.UniqueReferenceMeshCount = _indirectRenderer.UniqueReferenceMeshCount;
        _lastGenerationMetrics.DeferredLodUpgrades = _streamingManager.DeferredLodUpgrades;
        _lastGenerationMetrics.ActiveNearSubcell4mCount = _streamingManager.ActiveNearSubcell4mCount;
        _lastGenerationMetrics.ActiveNearSubcell8mCount = _streamingManager.ActiveNearSubcell8mCount;
        _lastGenerationMetrics.LastFrameCandidatesEvaluated = _streamingManager.LastFrameCandidatesEvaluated;
        _lastGenerationMetrics.LastFrameCommandCount = _indirectRenderer.LastSubmittedCommandCount;
        _lastGenerationMetrics.PoolFragmentationRatio = _indirectRenderer.PoolFragmentationRatio;
        _lastGenerationMetrics.MiddleEmptyBlockCount = _indirectRenderer.MiddleEmptyBlockCount;
        _lastGenerationMetrics.BatchOverrunCount = _streamingManager.BatchOverrunCount;
        _lastGenerationMetrics.TimeToFirstCoverageMs = _streamingManager.TimeToFirstCoverageMs;
        _lastGenerationMetrics.TimeToFullQualityMs = _streamingManager.TimeToFullQualityMs;
        _lastGenerationMetrics.DensityReducedByBudget = _streamingManager.DensityReducedByBudget;
        _lastGenerationMetrics.CoverageMapMemoryBytes = _grassCoverageMap != null ? GrassCoverageMapGenerator.EstimateCoverageMapBytes(_grassCoverageMap.width) : 0L;
        _lastGenerationMetrics.MeanColorMapMemoryBytes = _grassMeanColorMap != null ? (long)_grassMeanColorMap.width * _grassMeanColorMap.height * 4L : 0L;
        _lastGenerationMetrics.EstimatedMeshMemoryBytes = _indirectRenderer.ReferenceMeshBytes;
        _lastGenerationMetrics.EstimatedUV1MemoryBytes = 0L;
        _lastGenerationMetrics.InstanceBufferCapacityBytes = _indirectRenderer.TotalAllocatedInstanceBufferBytes;
        _lastGenerationMetrics.InstanceBufferUsedBytes = _indirectRenderer.TotalUsedInstanceBufferBytes;
        _lastGenerationMetrics.ChunkTransformTableBytes = _indirectRenderer.TotalChunkTransformTableBytes;
        _lastGenerationMetrics.VisibilityBufferBytes = 0L;
        _lastGenerationMetrics.IndirectArgsBufferBytes = _indirectRenderer.TotalIndirectCommandBufferBytes;
        _lastGenerationMetrics.CpuStagingBufferBytes =
            _indirectRenderer.CpuStagingBufferBytes +
            _indirectRenderer.EstimatedMetadataBytes +
            _indirectRenderer.ExternalOverheadBytes;
        _lastGenerationMetrics.BudgetExceeded = _indirectRenderer.BudgetExceeded || _streamingManager.VisibleAreaExceedsBudget;
    }

    [ContextMenu("Gerar Terrain Color Map")]
    public void GenerateTerrainColorMap()
    {
        InitializeSystem();
        if (_terrainInstance == null || _terrainInstance.terrainData == null)
        {
            UnityEngine.Debug.LogError("GrassGenerationController: Terrain inválido para gerar o Color Map.");
            return;
        }

        int resolution = (int)_terrainColorMapResolution;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Texture2D savedColorMap = TerrainColorMapGenerator.BakeAndSaveColorMapAsset(_terrainInstance, resolution);
            if (savedColorMap != null) _terrainColorMap = savedColorMap;

            if (_generateTerrainNormalMap)
            {
                Texture2D savedNormalMap = TerrainColorMapGenerator.BakeAndSaveNormalMapAsset(_terrainInstance, 512);
                if (savedNormalMap != null) _terrainNormalMap = savedNormalMap;
            }

            UnityEditor.EditorUtility.SetDirty(this);
        }
        else
#endif
        {
            Texture2D runtimeColorMap = TerrainColorMapGenerator.BakeColorMap(_terrainInstance, resolution, generateMipmaps: true);
            if (runtimeColorMap != null) _terrainColorMap = runtimeColorMap;

            if (_generateTerrainNormalMap)
            {
                Texture2D runtimeNormalMap = TerrainColorMapGenerator.BakeWorldNormalMap(_terrainInstance, 512, generateMipmaps: true);
                if (runtimeNormalMap != null) _terrainNormalMap = runtimeNormalMap;
            }
        }

        _lastGenerationMetrics.TextureMapsMemoryBytes = EstimateAssignedTextureMapsBytes();
        SyncShaderProperties();

        if (_terrainColorMap != null)
        {
            float baseMiB = TerrainColorMapGenerator.EstimateMemoryBytes(resolution, includeMipmaps: false) / (1024f * 1024f);
            UnityEngine.Debug.Log($"Terrain Color Map gerado ({resolution}x{resolution}, ~{baseMiB:F1} MiB RGBA32 sem mipmaps) sem reconstruir meshes.");
        }
    }

    /// <summary>
    /// Sincroniza propriedades ao vivo (paletas, variação, terreno, fade, normais e diagnóstico).
    /// Usa MaterialPropertyBlock por terreno nos chunks de mesh para isolar múltiplos terrenos compartilhando o mesmo material.
    /// </summary>
    public void SyncShaderProperties()
    {
        if (_paletteLutTexture == null)
            RebuildPaletteLut();

        Terrain terrain = TerrainInstance;
        TerrainColorMapGenerator.GetTerrainWorldParams(terrain, out Vector4 terrainWorldPos, out Vector4 terrainWorldSize);

        bool effectiveDistanceFadeEnabled = _isDistanceFadeEnabled && !HasLegacyMeshesWithoutUV1;
        Vector4 fallbackVec = new Vector4(_fallbackGrassColor.r, _fallbackGrassColor.g, _fallbackGrassColor.b, 1f);
        Vector4 globalTintVec = new Vector4(_globalGrassTint.r, _globalGrassTint.g, _globalGrassTint.b, 1f);

        GrassSpeciesAppearance primaryAppearance = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0] != null
            ? _bladeTypesList[0].Appearance
            : GrassSpeciesAppearance.CreateDefault();

        int paletteCount = _bladeTypesList != null && _bladeTypesList.Count > 0
            ? Mathf.Min(_bladeTypesList.Count, GrassPaletteLutBuilder.MaxSupportedSpecies)
            : 1;

        Vector4 varStr = new Vector4(
            primaryAppearance.RegionalVariationStrength,
            primaryAppearance.ClumpVariationStrength,
            primaryAppearance.BladeVariationStrength,
            0f
        );
        Vector4 maxHsv = new Vector4(
            primaryAppearance.MaxHueShift,
            primaryAppearance.MaxSaturationShift,
            primaryAppearance.MaxBrightnessShift,
            0f
        );

        // 1. Aplica ao material indireto e aos MaterialPropertyBlocks dos blocos (isola múltiplos terrenos compartilhando o mesmo material indireto)
        int widthCurveCount = LodSettings.FillWidthCurvePoints(_widthCurvePointsBuffer, _maxWidthMultiplier);
        int smoothBandCount = LodSettings.FillSmoothLodGpuBuffers(_smoothLodBandParamsBuffer, _smoothLodTransitionWindowsBuffer, _maxWidthMultiplier);
        Vector4 smoothLodFlags = LodSettings.Enabled ? LodSettings.SmoothLod.ToFlagsVector() : Vector4.zero;
        Vector4 smoothLodParams = LodSettings.SmoothLod.ToParamsVector();

        // Preenche parâmetros de curvatura, torção máxima, rigidez (Sprint 06) e recuperação elástica (Sprint 12) por espécie
        for (int i = 0; i < _speciesShapeParamsBuffer.Length; i++)
        {
            if (_bladeTypesList != null && i < _bladeTypesList.Count && _bladeTypesList[i] != null)
            {
                GrassClumpSettings cs = _bladeTypesList[i].ClumpSettings;
                _speciesShapeParamsBuffer[i] = new Vector4(
                    cs.BladeCurvature,
                    cs.MaxTwistDegrees,
                    cs.Stiffness,
                    cs.UseCustomBladeShape ? 1f : 0f
                );
                _speciesTrailParamsBuffer[i] = cs.GetTrailRecoveryParamsVector();
                _speciesLightingParamsBuffer[i] = _bladeTypesList[i].Appearance.GetLightingParamsVector();
                _speciesMaturityParamsBuffer[i] = _bladeTypesList[i].Appearance.GetNormalizedMaturityThresholds();
            }
            else
            {
                _speciesShapeParamsBuffer[i] = Vector4.zero;
                _speciesTrailParamsBuffer[i] = new Vector4(6.0f, 0.45f, 0.65f, 0.40f);
                _speciesLightingParamsBuffer[i] = new Vector4(0.55f, 0.52f, 0.35f, 0.35f);
                _speciesMaturityParamsBuffer[i] = new Vector4(0.20f, 0.65f, 0.90f, 1.0f);
            }
        }

        Vector4 maturityParams = new Vector4(
            _enableMaturityAndBladeShape ? 1f : 0f,
            Mathf.Clamp01(_bladeVFoldStrength),
            Mathf.Clamp01(_bladeMidribNormalStrength),
            Mathf.Clamp01(_bladeWidthProfileStrength));
        Vector4 maturityParams2 = new Vector4(
            Mathf.Clamp01(_bladeTipWeightStrength),
            Mathf.Clamp01(_maturityColorStrength),
            (_randomSeed & 0x7FFF) * 0.00137f,
            0f);

        Vector4 lightingParams = new Vector4(
            _enableEnhancedLighting ? 1f : 0f,
            Mathf.Clamp(_translucencyIntensity, 0f, 2f),
            Mathf.Clamp(_translucencyPower, 1f, 8f),
            Mathf.Clamp01(_ambientOcclusionStrength));
        Vector4 lightingParams2 = new Vector4(
            Mathf.Clamp(_anisotropicIntensity, 0f, 2f),
            Mathf.Clamp(_anisotropicShift, -0.5f, 0.5f),
            0f, 0f);
        Color tintLin = _translucencyTint.linear;
        Vector4 translucencyTintVec = new Vector4(tintLin.r, tintLin.g, tintLin.b, 1f);

        Material indMat = _indirectRenderer.IndirectMaterial;
        Material indInterMat = _indirectRenderer.IndirectInteractionMaterial;
        if (indMat != null)
        {
            SyncIndirectMaterialProperties(
                indMat, terrainWorldPos, terrainWorldSize, fallbackVec, paletteCount,
                primaryAppearance.TerrainColorInfluence, varStr, maxHsv, globalTintVec,
                widthCurveCount, smoothLodFlags, smoothLodParams, smoothBandCount);
            if (indInterMat != null)
            {
                SyncIndirectMaterialProperties(
                    indInterMat, terrainWorldPos, terrainWorldSize, fallbackVec, paletteCount,
                    primaryAppearance.TerrainColorInfluence, varStr, maxHsv, globalTintVec,
                    widthCurveCount, smoothLodFlags, smoothLodParams, smoothBandCount);
            }

            _indirectRenderer.ApplyTerrainPropertyBlock(mpb =>
            {
                ApplyCommonPropertiesToPropertyBlock(
                    mpb, terrainWorldPos, terrainWorldSize, _isDistanceFadeEnabled, fallbackVec,
                    paletteCount, primaryAppearance.TerrainColorInfluence, varStr, maxHsv, globalTintVec);
                mpb.SetVectorArray(_speciesColorParamsId, _speciesColorParamsBuffer);
                mpb.SetVectorArray(_speciesVariationParamsId, _speciesVariationParamsBuffer);
                mpb.SetVectorArray(_speciesShapeParamsId, _speciesShapeParamsBuffer);
                mpb.SetVectorArray(_speciesTrailParamsId, _speciesTrailParamsBuffer);
                mpb.SetVectorArray(_speciesLightingParamsId, _speciesLightingParamsBuffer);
                mpb.SetVector(_grassLightingParamsId, lightingParams);
                mpb.SetVector(_grassLightingParams2Id, lightingParams2);
                mpb.SetVector(_grassTranslucencyTintId, translucencyTintVec);
                mpb.SetVectorArray(_speciesMaturityParamsId, _speciesMaturityParamsBuffer);
                mpb.SetVector(_grassMaturityParamsId, maturityParams);
                mpb.SetVector(_grassMaturityParams2Id, maturityParams2);
                mpb.SetFloat(_widthCompensationEnabledId, _widthCompensationEnabled ? 1f : 0f);
                mpb.SetFloat(_maxWidthMultiplierId, _maxWidthMultiplier);
                mpb.SetFloat(_lodWidthCurveCountId, widthCurveCount);
                mpb.SetVectorArray(_lodWidthCurvePointsId, _widthCurvePointsBuffer);
                mpb.SetFloat(_bladeCurvatureStrengthId, _bladeCurvatureStrength);
                mpb.SetFloat(_bladeCurvatureVariationId, _bladeCurvatureVariation);
                mpb.SetFloat(_bladeTwistDegreesId, _bladeTwistDegrees);
                mpb.SetFloat(_bladeTwistVariationId, _bladeTwistVariation);
                mpb.SetVector(_smoothLodFlagsId, smoothLodFlags);
                mpb.SetVector(_smoothLodParamsId, smoothLodParams);
                mpb.SetFloat(_smoothLodBandCountId, smoothBandCount);
                mpb.SetVectorArray(_lodSmoothBandParamsId, _smoothLodBandParamsBuffer);
                mpb.SetVectorArray(_lodSmoothTransitionWindowsId, _smoothLodTransitionWindowsBuffer);
            });
        }

        // 2. Aplica ao MaterialPropertyBlock compartilhado deste terreno (isola 2+ terrenos usando o mesmo M_Grass sem duplicar material)
        if (_terrainPropertyBlock == null)
            _terrainPropertyBlock = new MaterialPropertyBlock();

        ApplyCommonPropertiesToPropertyBlock(
            _terrainPropertyBlock, terrainWorldPos, terrainWorldSize, effectiveDistanceFadeEnabled, fallbackVec,
            paletteCount, primaryAppearance.TerrainColorInfluence, varStr, maxHsv, globalTintVec);
        _terrainPropertyBlock.SetVectorArray(_speciesColorParamsId, _speciesColorParamsBuffer);
        _terrainPropertyBlock.SetVectorArray(_speciesVariationParamsId, _speciesVariationParamsBuffer);
        if (!_canInteract || !GrassInteractionManager.GlobalInteractionEnabled || _playerTransform == null)
        {
            _terrainPropertyBlock.SetVector(_interactionPosId, DisabledInteractionPos);
            _terrainPropertyBlock.SetFloat(_interactionRadiusId, 0f);
        }

        for (int i = 0; i < _activeChunksList.Count; i++)
        {
            GrassChunk ch = _activeChunksList[i];
            if (ch != null && ch.ChunkRenderer != null)
            {
                ch.ChunkRenderer.SetPropertyBlock(_terrainPropertyBlock);
            }
        }

        if (_localPreviewChunk != null && _localPreviewChunk.ChunkRenderer != null)
        {
            _localPreviewChunk.ChunkRenderer.SetPropertyBlock(_terrainPropertyBlock);
        }

        // Evita mutar assets compartilhados persistentes (ex.: M_Grass.mat em disco) ao alternar entre cenas;
        // renderers de chunks e prévia local sempre recebem _terrainPropertyBlock isolado por terreno.
        if (_grassMaterial != null)
        {
#if UNITY_EDITOR
            bool allowMaterialMutation = !UnityEditor.EditorUtility.IsPersistent(_grassMaterial);
#else
            bool allowMaterialMutation = true;
#endif
            if (allowMaterialMutation)
            {
                ApplyCommonPropertiesToMaterial(
                    _grassMaterial, terrainWorldPos, terrainWorldSize, effectiveDistanceFadeEnabled, fallbackVec,
                    paletteCount, primaryAppearance.TerrainColorInfluence, varStr, maxHsv, globalTintVec);
                _grassMaterial.SetVectorArray(_speciesColorParamsId, _speciesColorParamsBuffer);
                _grassMaterial.SetVectorArray(_speciesVariationParamsId, _speciesVariationParamsBuffer);
            }
        }

        // 3. Sincroniza propriedades isoladas POR TERRENO no material contínuo do Terrain (sem poluição de Shader.SetGlobal*)
        SyncContinuousFieldPerTerrainMaterial(terrain, terrainWorldPos, terrainWorldSize);
    }

    private Color ComputeWeightedGlobalMeanVegetationColor()
    {
        if (_bladeTypesList == null || _bladeTypesList.Count == 0)
            return _fallbackGrassColor;

        float r = 0f, g = 0f, b = 0f, wSum = 0f;
        for (int i = 0; i < _bladeTypesList.Count; i++)
        {
            BladeType bt = _bladeTypesList[i];
            if (bt == null) continue;
            float w = Mathf.Max(0.05f, bt.SpeciesWeight);
            Color mc = bt.Appearance.EvaluateMeanVegetationColor();
            r += mc.r * w;
            g += mc.g * w;
            b += mc.b * w;
            wSum += w;
        }

        if (wSum <= 0.0001f)
            return _fallbackGrassColor;

        Color meanSrgb = new Color(r / wSum, g / wSum, b / wSum, 1f);
        // Aplica tinta/intensidade global para coerência entre terreno e folhas
        Color tinted = new Color(
            Mathf.Clamp01(meanSrgb.r * _globalGrassTint.r * _globalGrassIntensity),
            Mathf.Clamp01(meanSrgb.g * _globalGrassTint.g * _globalGrassIntensity),
            Mathf.Clamp01(meanSrgb.b * _globalGrassTint.b * _globalGrassIntensity),
            1f
        );
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? tinted.linear : tinted;
    }

    private void SyncContinuousFieldPerTerrainMaterial(Terrain terrain, Vector4 terrainWorldPos, Vector4 terrainWorldSize)
    {
        Color meanVegLinear = ComputeWeightedGlobalMeanVegetationColor();
        Vector4 meanVegVec = new Vector4(meanVegLinear.r, meanVegLinear.g, meanVegLinear.b, 1f);
        float contOn = _continuousFieldEnabled ? 1f : 0f;
        float hasCov = _grassCoverageMap != null ? 1f : 0f;
        float hasMean = _grassMeanColorMap != null ? 1f : 0f;
        float horizMetric = _distanceMetric == GrassDistanceMetric.HorizontalXZ ? 1f : 0f;

        // Aplica estritamente no Material próprio deste Terrain (e no SplatMaterialPropertyBlock),
        // garantindo isolamento completo quando múltiplos terrenos com paletas/coberturas diferentes coexistem na cena.
        if (_continuousTerrainMaterial != null)
        {
            _continuousTerrainMaterial.SetFloat(_continuousFieldEnabledId, contOn);
            _continuousTerrainMaterial.SetFloat(_hasGrassCoverageMapId, hasCov);
            _continuousTerrainMaterial.SetFloat(_hasGrassMeanColorMapId, hasMean);
            if (_grassCoverageMap != null) _continuousTerrainMaterial.SetTexture(_grassCoverageMapId, _grassCoverageMap);
            if (_grassMeanColorMap != null) _continuousTerrainMaterial.SetTexture(_grassMeanColorMapId, _grassMeanColorMap);
            _continuousTerrainMaterial.SetFloat(_groundCoverageStrengthId, _groundCoverageStrength);
            _continuousTerrainMaterial.SetFloat(_groundPaletteInfluenceId, _groundPaletteInfluence);
            _continuousTerrainMaterial.SetFloat(_nearGroundCoverageWeightId, _nearGroundCoverageWeight);
            _continuousTerrainMaterial.SetVector(_globalMeanVegetationColorId, meanVegVec);
            _continuousTerrainMaterial.SetVector(_continuousTerrainWorldPosId, terrainWorldPos);
            _continuousTerrainMaterial.SetVector(_continuousTerrainWorldSizeId, terrainWorldSize);
            _continuousTerrainMaterial.SetFloat(_colorBlendStartId, _colorBlendStart);
            _continuousTerrainMaterial.SetFloat(_colorBlendEndId, _colorBlendEnd);
            _continuousTerrainMaterial.SetFloat(_debugVisualizationModeId, (float)_debugVisualizationMode);
            _continuousTerrainMaterial.SetFloat(_useHorizontalDistanceMetricId, horizMetric);
        }

        if (terrain != null && _applyContinuousTerrainMaterial)
        {
            if (_terrainSplatPropertyBlock == null)
                _terrainSplatPropertyBlock = new MaterialPropertyBlock();

            _terrainSplatPropertyBlock.Clear();
            _terrainSplatPropertyBlock.SetFloat(_continuousFieldEnabledId, contOn);
            _terrainSplatPropertyBlock.SetFloat(_hasGrassCoverageMapId, hasCov);
            _terrainSplatPropertyBlock.SetFloat(_hasGrassMeanColorMapId, hasMean);
            if (_grassCoverageMap != null) _terrainSplatPropertyBlock.SetTexture(_grassCoverageMapId, _grassCoverageMap);
            if (_grassMeanColorMap != null) _terrainSplatPropertyBlock.SetTexture(_grassMeanColorMapId, _grassMeanColorMap);
            _terrainSplatPropertyBlock.SetFloat(_groundCoverageStrengthId, _groundCoverageStrength);
            _terrainSplatPropertyBlock.SetFloat(_groundPaletteInfluenceId, _groundPaletteInfluence);
            _terrainSplatPropertyBlock.SetFloat(_nearGroundCoverageWeightId, _nearGroundCoverageWeight);
            _terrainSplatPropertyBlock.SetVector(_globalMeanVegetationColorId, meanVegVec);
            _terrainSplatPropertyBlock.SetVector(_continuousTerrainWorldPosId, terrainWorldPos);
            _terrainSplatPropertyBlock.SetVector(_continuousTerrainWorldSizeId, terrainWorldSize);
            _terrainSplatPropertyBlock.SetFloat(_colorBlendStartId, _colorBlendStart);
            _terrainSplatPropertyBlock.SetFloat(_colorBlendEndId, _colorBlendEnd);
            _terrainSplatPropertyBlock.SetFloat(_debugVisualizationModeId, (float)_debugVisualizationMode);
            _terrainSplatPropertyBlock.SetFloat(_useHorizontalDistanceMetricId, horizMetric);
            terrain.SetSplatMaterialPropertyBlock(_terrainSplatPropertyBlock);
        }
    }

    private void ApplyCommonPropertiesToMaterial(
        Material mat,
        Vector4 terrainWorldPos,
        Vector4 terrainWorldSize,
        bool fadeEnabled,
        Vector4 fallbackVec,
        int paletteCount,
        float primaryTerrainInfluence,
        Vector4 varStr,
        Vector4 maxHsv,
        Vector4 globalTintVec)
    {
        if (mat == null) return;

        mat.SetTexture(_terrainColorMapId, _terrainColorMap);
        mat.SetFloat(_hasTerrainColorMapId, _terrainColorMap != null ? 1f : 0f);
        mat.SetTexture(_terrainNormalMapId, _terrainNormalMap);
        mat.SetFloat(_hasTerrainNormalMapId, _terrainNormalMap != null ? 1f : 0f);
        mat.SetVector(_terrainWorldPositionId, terrainWorldPos);
        mat.SetVector(_terrainWorldSizeId, terrainWorldSize);

        if (_paletteLutTexture != null)
            mat.SetTexture(_grassPaletteLutId, _paletteLutTexture);
        mat.SetFloat(_grassPaletteCountId, paletteCount);
        mat.SetFloat(_colorSourceModeId, (float)_colorSourceMode);
        mat.SetFloat(_terrainColorInfluenceId, primaryTerrainInfluence);
        mat.SetFloat(_regionalVariationScaleId, _regionalVariationScale);
        mat.SetVector(_variationStrengthsId, varStr);
        mat.SetVector(_maxHsvShiftsId, maxHsv);
        mat.SetVector(_globalGrassTintId, globalTintVec);
        mat.SetFloat(_globalGrassIntensityId, _globalGrassIntensity);
        mat.SetFloat(_globalGrassSaturationId, _globalGrassSaturation);

        mat.SetFloat(_distanceFadeEnabledId, fadeEnabled ? 1f : 0f);
        mat.SetFloat(_distanceFadeStartId, _distanceFadeStart);
        mat.SetFloat(_distanceFadeEndId, _distanceFadeEnd);
        mat.SetFloat(_distanceFadeVariationId, _distanceFadeVariation);

        mat.SetFloat(_rootBlendStrengthId, _rootBlendStrength);
        mat.SetFloat(_rootBlendHeightId, _rootBlendHeight);
        mat.SetFloat(_colorBlendStartId, _colorBlendStart);
        mat.SetFloat(_colorBlendEndId, _colorBlendEnd);
        mat.SetFloat(_distanceColorBlendStrengthId, _distanceColorBlendStrength);
        mat.SetFloat(_rootNormalBlendStrengthId, _rootNormalBlendStrength);
        mat.SetFloat(_distanceNormalBlendStrengthId, _distanceNormalBlendStrength);
        mat.SetFloat(_meshHasBakedTerrainColorId, MeshHasBakedTerrainColor ? 1f : 0f);
        mat.SetVector(_fallbackGrassColorId, fallbackVec);
        mat.SetFloat(_debugVisualizationModeId, (float)_debugVisualizationMode);
        mat.SetFloat(_lodBandCountId, LodSettings.ActiveBandCount);

        // Parâmetros de Campo Contínuo no material da grama
        Color meanVeg = ComputeWeightedGlobalMeanVegetationColor();
        mat.SetFloat(_continuousFieldEnabledId, _continuousFieldEnabled ? 1f : 0f);
        mat.SetFloat(_hasGrassCoverageMapId, _grassCoverageMap != null ? 1f : 0f);
        mat.SetFloat(_hasGrassMeanColorMapId, _grassMeanColorMap != null ? 1f : 0f);
        if (_grassCoverageMap != null) mat.SetTexture(_grassCoverageMapId, _grassCoverageMap);
        if (_grassMeanColorMap != null) mat.SetTexture(_grassMeanColorMapId, _grassMeanColorMap);
        mat.SetFloat(_groundCoverageStrengthId, _groundCoverageStrength);
        mat.SetFloat(_groundPaletteInfluenceId, _groundPaletteInfluence);
        mat.SetFloat(_nearGroundCoverageWeightId, _nearGroundCoverageWeight);
        mat.SetVector(_globalMeanVegetationColorId, new Vector4(meanVeg.r, meanVeg.g, meanVeg.b, 1f));
        mat.SetVector(_continuousTerrainWorldPosId, terrainWorldPos);
        mat.SetVector(_continuousTerrainWorldSizeId, terrainWorldSize);
        mat.SetFloat(_useHorizontalDistanceMetricId, _distanceMetric == GrassDistanceMetric.HorizontalXZ ? 1f : 0f);
        mat.SetVector(_interactionBendParamsId, GetInteractionBendParamsVector());

        if (!_canInteract || !GrassInteractionManager.GlobalInteractionEnabled || _playerTransform == null)
        {
            mat.SetVector(_interactionPosId, DisabledInteractionPos);
            mat.SetFloat(_interactionRadiusId, 0f);
            if (!_canInteract || !GrassInteractionManager.GlobalInteractionEnabled)
                mat.SetFloat(_grassInteractorCountId, 0f);
        }
    }

    private void ApplyCommonPropertiesToPropertyBlock(
        MaterialPropertyBlock mpb,
        Vector4 terrainWorldPos,
        Vector4 terrainWorldSize,
        bool fadeEnabled,
        Vector4 fallbackVec,
        int paletteCount,
        float primaryTerrainInfluence,
        Vector4 varStr,
        Vector4 maxHsv,
        Vector4 globalTintVec)
    {
        mpb.Clear();
        if (_terrainColorMap != null) mpb.SetTexture(_terrainColorMapId, _terrainColorMap);
        mpb.SetFloat(_hasTerrainColorMapId, _terrainColorMap != null ? 1f : 0f);
        if (_terrainNormalMap != null) mpb.SetTexture(_terrainNormalMapId, _terrainNormalMap);
        mpb.SetFloat(_hasTerrainNormalMapId, _terrainNormalMap != null ? 1f : 0f);
        mpb.SetVector(_terrainWorldPositionId, terrainWorldPos);
        mpb.SetVector(_terrainWorldSizeId, terrainWorldSize);

        if (_paletteLutTexture != null) mpb.SetTexture(_grassPaletteLutId, _paletteLutTexture);
        mpb.SetFloat(_grassPaletteCountId, paletteCount);
        mpb.SetFloat(_colorSourceModeId, (float)_colorSourceMode);
        mpb.SetFloat(_terrainColorInfluenceId, primaryTerrainInfluence);
        mpb.SetFloat(_regionalVariationScaleId, _regionalVariationScale);
        mpb.SetVector(_variationStrengthsId, varStr);
        mpb.SetVector(_maxHsvShiftsId, maxHsv);
        mpb.SetVector(_globalGrassTintId, globalTintVec);
        mpb.SetFloat(_globalGrassIntensityId, _globalGrassIntensity);
        mpb.SetFloat(_globalGrassSaturationId, _globalGrassSaturation);

        mpb.SetFloat(_distanceFadeEnabledId, fadeEnabled ? 1f : 0f);
        mpb.SetFloat(_distanceFadeStartId, _distanceFadeStart);
        mpb.SetFloat(_distanceFadeEndId, _distanceFadeEnd);
        mpb.SetFloat(_distanceFadeVariationId, _distanceFadeVariation);

        mpb.SetFloat(_rootBlendStrengthId, _rootBlendStrength);
        mpb.SetFloat(_rootBlendHeightId, _rootBlendHeight);
        mpb.SetFloat(_colorBlendStartId, _colorBlendStart);
        mpb.SetFloat(_colorBlendEndId, _colorBlendEnd);
        mpb.SetFloat(_distanceColorBlendStrengthId, _distanceColorBlendStrength);
        mpb.SetFloat(_rootNormalBlendStrengthId, _rootNormalBlendStrength);
        mpb.SetFloat(_distanceNormalBlendStrengthId, _distanceNormalBlendStrength);
        mpb.SetFloat(_meshHasBakedTerrainColorId, MeshHasBakedTerrainColor ? 1f : 0f);
        mpb.SetVector(_fallbackGrassColorId, fallbackVec);
        mpb.SetFloat(_debugVisualizationModeId, (float)_debugVisualizationMode);
        mpb.SetFloat(_lodBandCountId, LodSettings.ActiveBandCount);

        Color meanVeg = ComputeWeightedGlobalMeanVegetationColor();
        mpb.SetFloat(_continuousFieldEnabledId, _continuousFieldEnabled ? 1f : 0f);
        mpb.SetFloat(_hasGrassCoverageMapId, _grassCoverageMap != null ? 1f : 0f);
        mpb.SetFloat(_hasGrassMeanColorMapId, _grassMeanColorMap != null ? 1f : 0f);
        if (_grassCoverageMap != null) mpb.SetTexture(_grassCoverageMapId, _grassCoverageMap);
        if (_grassMeanColorMap != null) mpb.SetTexture(_grassMeanColorMapId, _grassMeanColorMap);
        mpb.SetFloat(_groundCoverageStrengthId, _groundCoverageStrength);
        mpb.SetFloat(_groundPaletteInfluenceId, _groundPaletteInfluence);
        mpb.SetFloat(_nearGroundCoverageWeightId, _nearGroundCoverageWeight);
        mpb.SetVector(_globalMeanVegetationColorId, new Vector4(meanVeg.r, meanVeg.g, meanVeg.b, 1f));
        mpb.SetVector(_continuousTerrainWorldPosId, terrainWorldPos);
        mpb.SetVector(_continuousTerrainWorldSizeId, terrainWorldSize);
        mpb.SetFloat(_useHorizontalDistanceMetricId, _distanceMetric == GrassDistanceMetric.HorizontalXZ ? 1f : 0f);
        mpb.SetVector(_interactionBendParamsId, GetInteractionBendParamsVector());
        // Nota: _InteractionPos, _InteractionRadius e _GrassInteractorCount NÃO devem ser gravados aqui
        // para não sombrear os valores atualizados por quadro no IndirectMaterial dos blocos indiretos.
    }

    public void SetReferenceCamera(Camera targetCamera)
    {
        _mainCamera = targetCamera;
    }

    private void ProcessChunkMeshCulling()
    {
        if (_activeChunksList.Count == 0)
            return;

        if (!_shouldUseDistanceCulling && !_shouldUseFrustumCulling)
        {
            _cullingSystem.RestoreAllVisibility(_activeChunksList);
            UpdateChunkMeshDrawnMetrics();
            return;
        }

        if (_mainCamera == null || !_mainCamera.isActiveAndEnabled)
            _mainCamera = Camera.main;

        _cullingSystem.UpdateCulling(
            _activeChunksList,
            _mainCamera,
            _shouldUseDistanceCulling,
            _maxRenderDistance,
            _shouldUseFrustumCulling,
            _frustumPadding,
            _distanceMetric
        );

        UpdateChunkMeshDrawnMetrics();
    }

    private void UpdateChunkMeshDrawnMetrics()
    {
        int drawnBlades = 0;
        long drawnTriangles = 0;
        for (int i = 0; i < _activeChunksList.Count; i++)
        {
            GrassChunk chunk = _activeChunksList[i];
            if (chunk != null && chunk.IsVisible)
            {
                drawnBlades += chunk.BladeCount;
                Mesh mesh = chunk.ChunkMeshFilter != null ? chunk.ChunkMeshFilter.sharedMesh : null;
                if (mesh != null && mesh.subMeshCount > 0)
                {
                    drawnTriangles += mesh.GetIndexCount(0) / 3;
                }
            }
        }

        _lastGenerationMetrics.VisibleChunks = _cullingSystem.LastStats.VisibleChunks;
        _lastGenerationMetrics.DrawnBlades = drawnBlades;
        _lastGenerationMetrics.EstimatedDrawnTriangles = drawnTriangles;
    }

    public void RestoreAllChunksVisibility()
    {
        RecoverExistingChunksIfNeeded();
        _cullingSystem.RestoreAllVisibility(_activeChunksList);
    }

    private void UpdateWindSystem()
    {
        float scaledTime = Time.unscaledTime * _windSpeed;
        float windDirectionRadians = _windDirection * Mathf.Deg2Rad;
        float directionX = Mathf.Cos(windDirectionRadians);
        float directionZ = Mathf.Sin(windDirectionRadians);

        _currentWindParams = new Vector4(directionX, _windTurbulence, directionZ, scaledTime);

        SetVectorOnActiveMaterials(_windParamsId, _currentWindParams);
        SetFloatOnActiveMaterials(_windStrengthId, _windStrength);
    }

    private void SyncIndirectMaterialProperties(
        Material mat,
        Vector4 terrainWorldPos,
        Vector4 terrainWorldSize,
        Vector4 fallbackVec,
        int paletteCount,
        float primaryTerrainInfluence,
        Vector4 varStr,
        Vector4 maxHsv,
        Vector4 globalTintVec,
        int widthCurveCount,
        Vector4 smoothLodFlags,
        Vector4 smoothLodParams,
        int smoothBandCount)
    {
        ApplyCommonPropertiesToMaterial(
            mat, terrainWorldPos, terrainWorldSize, _isDistanceFadeEnabled, fallbackVec,
            paletteCount, primaryTerrainInfluence, varStr, maxHsv, globalTintVec);
        mat.SetVectorArray(_speciesColorParamsId, _speciesColorParamsBuffer);
        mat.SetVectorArray(_speciesVariationParamsId, _speciesVariationParamsBuffer);
        mat.SetVectorArray(_speciesShapeParamsId, _speciesShapeParamsBuffer);
        mat.SetVectorArray(_speciesTrailParamsId, _speciesTrailParamsBuffer);
        mat.SetVectorArray(_speciesLightingParamsId, _speciesLightingParamsBuffer);
        mat.SetVector(_grassLightingParamsId, new Vector4(
            _enableEnhancedLighting ? 1f : 0f,
            Mathf.Clamp(_translucencyIntensity, 0f, 2f),
            Mathf.Clamp(_translucencyPower, 1f, 8f),
            Mathf.Clamp01(_ambientOcclusionStrength)));
        mat.SetVector(_grassLightingParams2Id, new Vector4(
            Mathf.Clamp(_anisotropicIntensity, 0f, 2f),
            Mathf.Clamp(_anisotropicShift, -0.5f, 0.5f),
            0f, 0f));
        Color tintLinMat = _translucencyTint.linear;
        mat.SetVector(_grassTranslucencyTintId, new Vector4(tintLinMat.r, tintLinMat.g, tintLinMat.b, 1f));
        mat.SetVectorArray(_speciesMaturityParamsId, _speciesMaturityParamsBuffer);
        mat.SetVector(_grassMaturityParamsId, new Vector4(
            _enableMaturityAndBladeShape ? 1f : 0f,
            Mathf.Clamp01(_bladeVFoldStrength),
            Mathf.Clamp01(_bladeMidribNormalStrength),
            Mathf.Clamp01(_bladeWidthProfileStrength)));
        mat.SetVector(_grassMaturityParams2Id, new Vector4(
            Mathf.Clamp01(_bladeTipWeightStrength),
            Mathf.Clamp01(_maturityColorStrength),
            (_randomSeed & 0x7FFF) * 0.00137f,
            0f));
        mat.SetFloat(_widthCompensationEnabledId, _widthCompensationEnabled ? 1f : 0f);
        mat.SetFloat(_maxWidthMultiplierId, _maxWidthMultiplier);
        mat.SetFloat(_lodWidthCurveCountId, widthCurveCount);
        mat.SetVectorArray(_lodWidthCurvePointsId, _widthCurvePointsBuffer);
        mat.SetFloat(_bladeCurvatureStrengthId, _bladeCurvatureStrength);
        mat.SetFloat(_bladeCurvatureVariationId, _bladeCurvatureVariation);
        mat.SetFloat(_bladeTwistDegreesId, _bladeTwistDegrees);
        mat.SetFloat(_bladeTwistVariationId, _bladeTwistVariation);
        mat.SetVector(_smoothLodFlagsId, smoothLodFlags);
        mat.SetVector(_smoothLodParamsId, smoothLodParams);
        mat.SetFloat(_smoothLodBandCountId, smoothBandCount);
        mat.SetVectorArray(_lodSmoothBandParamsId, _smoothLodBandParamsBuffer);
        mat.SetVectorArray(_lodSmoothTransitionWindowsId, _smoothLodTransitionWindowsBuffer);
    }

    private Vector4 GetInteractionBendParamsVector()
    {
        return new Vector4(
            Mathf.Clamp(_interactionMaxBendAngle, 10f, 88f) * Mathf.Deg2Rad,
            Mathf.Clamp(_interactionFalloff, 0.5f, 5f),
            Mathf.Clamp01(_interactionRootStiffness),
            Mathf.Clamp(_interactionCompression, 0f, 0.5f));
    }

    private void ClearInteractionOnActiveMaterials()
    {
        ActiveInteractorCount = 0;
        ActiveComputeInteractorCount = 0;
        _indirectRenderer?.SetActiveInteractors(0, null, null);
        _indirectRenderer?.SetTrailMapState(false, default, null, InteractionLodMaxDistance);
        SetVectorOnActiveMaterials(_interactionPosId, DisabledInteractionPos);
        SetFloatOnActiveMaterials(_interactionRadiusId, 0f);
        SetFloatOnActiveMaterials(_grassInteractorCountId, 0f);
        SetVectorOnActiveMaterials(_grassTrailMapParamsId, Vector4.zero);
    }

    private float GetMaxSpeciesRecoveryTimeSeconds()
    {
        float maxSec = 6f;
        if (_bladeTypesList != null)
        {
            for (int i = 0; i < _bladeTypesList.Count; i++)
            {
                if (_bladeTypesList[i] != null)
                    maxSec = Mathf.Max(maxSec, _bladeTypesList[i].ClumpSettings.TrailRecoveryTimeSeconds);
            }
        }
        return maxSec;
    }

    private void ApplyTrailMapToActiveMaterials()
    {
        Texture trailTex = _trailMapSystem.CurrentTrailTexture != null ? (Texture)_trailMapSystem.CurrentTrailTexture : Texture2D.blackTexture;
        Vector4 trailParams = _trailMapSystem.GetShaderTrailMapParams(
            _enableInteractionTrails && GrassInteractionManager.GlobalInteractionEnabled,
            _trailStrength);
        Material indMat = _indirectRenderer != null ? _indirectRenderer.IndirectMaterial : null;
        if (indMat != null)
        {
            indMat.SetTexture(_grassTrailMapId, trailTex);
            indMat.SetVector(_grassTrailMapParamsId, trailParams);
        }
        Material indInterMat = _indirectRenderer != null ? _indirectRenderer.IndirectInteractionMaterial : null;
        if (indInterMat != null)
        {
            indInterMat.SetTexture(_grassTrailMapId, trailTex);
            indInterMat.SetVector(_grassTrailMapParamsId, trailParams);
        }
    }

    private void UpdateInteractionSystem()
    {
        UpdateInteractionSystem(Time.deltaTime);
    }

    private void UpdateInteractionSystem(float dt)
    {
        if (!GrassInteractionManager.GlobalInteractionEnabled)
        {
            ClearInteractionOnActiveMaterials();
            return;
        }

        if (_interactionFadeMaterial != null && _interactionMap1 != null && _interactionMap2 != null)
        {
            RenderTexture sourceMap = _isFirstMapActive ? _interactionMap1 : _interactionMap2;
            RenderTexture destinationMap = _isFirstMapActive ? _interactionMap2 : _interactionMap1;

            Graphics.Blit(sourceMap, destinationMap, _interactionFadeMaterial);
            _terrainPropertyBlock?.SetTexture("_InteractionMap", destinationMap);
            _indirectRenderer.IndirectMaterial?.SetTexture("_InteractionMap", destinationMap);
            _isFirstMapActive = !_isFirstMapActive;
        }

        if (_playerTransform != null)
        {
            Vector3 playerPosition = _playerTransform.position;
            Vector4 interactionVec = new Vector4(playerPosition.x, playerPosition.y, playerPosition.z, _interactionStrength);
            SetVectorOnActiveMaterials(_interactionPosId, interactionVec);
            SetFloatOnActiveMaterials(_interactionRadiusId, Mathf.Max(0.01f, _interactionRadius));
        }
        else
        {
            SetVectorOnActiveMaterials(_interactionPosId, DisabledInteractionPos);
            SetFloatOnActiveMaterials(_interactionRadiusId, 0f);
        }

        // Atualiza buffer multi-interator: top-16 para contato 3D imediato no vertex shader + até 128 no Compute particionado (0 GC/frame)
        Camera refCam = GetActiveReferenceCamera();
        Vector3 refPos = refCam != null ? refCam.transform.position : (_playerTransform != null ? _playerTransform.position : transform.position);
        int count = GrassInteractionManager.FillGpuInteractorBuffers(
            refPos,
            _interactorPosRadiusBuffer,
            _interactorVelStrengthBuffer,
            _interactorShapeParamsBuffer,
            legacyFallbackTransform: _playerTransform,
            legacyEnabled: _canInteract,
            legacyRadius: _interactionRadius,
            legacyStrength: _interactionStrength,
            prevPosDest: _interactorPrevPosBuffer,
            selectedInteractorsDest: _selectedInteractorsBuffer);
        ActiveInteractorCount = count;
        _indirectRenderer?.SetActiveInteractors(count, _interactorPosRadiusBuffer, _interactorShapeParamsBuffer);

        int computeCount = GrassInteractionManager.FillComputeInteractorBuffers(
            refPos,
            _computePosRadiusBuffer,
            _computeVelStrengthBuffer,
            _computeShapeParamsBuffer,
            legacyFallbackTransform: _playerTransform,
            legacyEnabled: _canInteract,
            legacyRadius: _interactionRadius,
            legacyStrength: _interactionStrength,
            prevPosDest: _computePrevPosBuffer,
            selectedInteractorsDest: _computeSelectedInteractorsBuffer);
        ActiveComputeInteractorCount = computeCount;

        // Sprint 13: atualiza mapa GPU particionado em 16×16 tiles para até 128 interatores simultâneos (0 GC/frame)
        if (_enableInteractionTrails)
        {
            float maxRecSec = GetMaxSpeciesRecoveryTimeSeconds();
            if (!_trailMapSystem.IsInitialized || _trailMapSystem.Resolution != _trailMapResolution || Mathf.Abs(_trailMapSystem.WorldSizeMeters - _trailMapWorldSize) > 0.5f)
            {
                _trailMapSystem.Initialize(_trailMapResolution, _trailMapWorldSize, _trailMaxDeformation, _trailTrampleRate, maxRecSec);
            }
            else
            {
                _trailMapSystem.UpdateTuningParameters(_trailMaxDeformation, _trailTrampleRate, maxRecSec);
            }

            if (_trailMapSystem.IsInitialized)
            {
                _trailMapSystem.SetTerrainHeightmap(TerrainInstance, CalculateMaxBladeHeight(), forceRebuild: false, heightmapVersion: _streamingManager.CurrentHeightmapVersion);
                _trailMapSystem.StepSimulation(refPos, dt, computeCount, _computePosRadiusBuffer, _computeVelStrengthBuffer, _computeShapeParamsBuffer, _computePrevPosBuffer, _computeSelectedInteractorsBuffer);
                _indirectRenderer?.SetTrailMapState(_trailMapSystem.HasActiveTrails, _trailMapSystem.ActiveTrailWorldBounds, _trailMapSystem, InteractionLodMaxDistance);
            }
            else
            {
                _indirectRenderer?.SetTrailMapState(false, default, null, InteractionLodMaxDistance);
            }
        }
        else
        {
            _indirectRenderer?.SetTrailMapState(false, default, null, InteractionLodMaxDistance);
        }

        Vector4 bendParams = GetInteractionBendParamsVector();
        Vector4 lodParams = GetInteractionLodParamsVector();
        Material indMat = _indirectRenderer != null ? _indirectRenderer.IndirectMaterial : null;
        if (indMat != null)
        {
            indMat.SetVector(_interactionBendParamsId, bendParams);
            indMat.SetVector(_interactionLodParamsId, lodParams);
            indMat.SetFloat(_grassInteractorCountId, count);
            indMat.SetVectorArray(_grassInteractorPosRadiusId, _interactorPosRadiusBuffer);
            indMat.SetVectorArray(_grassInteractorVelStrengthId, _interactorVelStrengthBuffer);
            indMat.SetVectorArray(_grassInteractorShapeParamsId, _interactorShapeParamsBuffer);
        }
        Material indInterMat = _indirectRenderer != null ? _indirectRenderer.IndirectInteractionMaterial : null;
        if (indInterMat != null)
        {
            indInterMat.SetVector(_interactionBendParamsId, bendParams);
            indInterMat.SetVector(_interactionLodParamsId, lodParams);
            indInterMat.SetFloat(_grassInteractorCountId, count);
            indInterMat.SetVectorArray(_grassInteractorPosRadiusId, _interactorPosRadiusBuffer);
            indInterMat.SetVectorArray(_grassInteractorVelStrengthId, _interactorVelStrengthBuffer);
            indInterMat.SetVectorArray(_grassInteractorShapeParamsId, _interactorShapeParamsBuffer);
        }
        ApplyTrailMapToActiveMaterials();
    }

    private void SetFloatOnActiveMaterials(int propertyId, float value)
    {
        _terrainPropertyBlock?.SetFloat(propertyId, value);
        if (_indirectRenderer.IndirectMaterial != null) _indirectRenderer.IndirectMaterial.SetFloat(propertyId, value);
        if (_indirectRenderer.IndirectInteractionMaterial != null) _indirectRenderer.IndirectInteractionMaterial.SetFloat(propertyId, value);
    }

    private void SetVectorOnActiveMaterials(int propertyId, Vector4 value)
    {
        _terrainPropertyBlock?.SetVector(propertyId, value);
        if (_indirectRenderer.IndirectMaterial != null) _indirectRenderer.IndirectMaterial.SetVector(propertyId, value);
        if (_indirectRenderer.IndirectInteractionMaterial != null) _indirectRenderer.IndirectInteractionMaterial.SetVector(propertyId, value);
    }

    [ContextMenu("Limpar Grama")]
    public void ClearOldGrass()
    {
        ClearLocalPreview();
        ReleaseIndirectResources();

        Transform oldContainer = transform.Find(GrassContainerName);
        if (oldContainer != null)
        {
            DestroyOwnedMeshesUnderContainer(oldContainer);

            oldContainer.SetParent(null, worldPositionStays: false);
            oldContainer.gameObject.SetActive(false);

            if (Application.isPlaying)
                Destroy(oldContainer.gameObject);
            else
                DestroyImmediate(oldContainer.gameObject);
        }

        _activeChunksList.Clear();
        _hasLegacyMeshesWithoutUV1 = false;
        _lastGeneratedConfigHash = 0;

        _lastGenerationMetrics = new GrassGenerationMetrics
        {
            RequestedRenderingMode = _renderingMode,
            ActiveRenderingMode = _renderingMode,
            ActiveDistributionMode = _distributionMode,
            ActiveInstanceFormat = _instanceFormat,
            IsStreamingEnabled = _enableProximityStreaming,
            RandomSeed = _randomSeed,
            TextureMapsMemoryBytes = EstimateAssignedTextureMapsBytes()
        };
    }

    private void ReleaseIndirectResources()
    {
        _streamingManager.Reset();
        _indirectRenderer.ReleaseAllResources();
        _trailMapSystem.Dispose();
        _isIndirectActive = false;
    }

    private static void DestroyOwnedMeshesUnderContainer(Transform container)
    {
        MeshFilter[] containerFilters = container.GetComponentsInChildren<MeshFilter>(includeInactive: true);
        if (containerFilters == null || containerFilters.Length == 0)
            return;

        HashSet<Mesh> meshesUsedExternally = new HashSet<Mesh>();
        MeshFilter[] allSceneFilters = FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allSceneFilters.Length; i++)
        {
            MeshFilter mf = allSceneFilters[i];
            if (mf == null || mf.transform.IsChildOf(container))
                continue;

            if (mf.sharedMesh != null)
                meshesUsedExternally.Add(mf.sharedMesh);
        }

        HashSet<Mesh> meshesToDestroy = new HashSet<Mesh>();
        for (int i = 0; i < containerFilters.Length; i++)
        {
            MeshFilter mf = containerFilters[i];
            if (mf == null) continue;

            Mesh mesh = mf.sharedMesh;
            GrassChunkOwnedMeshTag tag = mf.GetComponent<GrassChunkOwnedMeshTag>();

            bool isOwned = tag != null && tag.OwnsMeshInstance;
            if (!isOwned || mesh == null) continue;

#if UNITY_EDITOR
            if (UnityEditor.AssetDatabase.Contains(mesh))
                continue;
#endif
            if (meshesUsedExternally.Contains(mesh))
                continue;

            mf.sharedMesh = null;
            meshesToDestroy.Add(mesh);
        }

        foreach (Mesh mesh in meshesToDestroy)
        {
            if (Application.isPlaying)
                Destroy(mesh);
            else
                DestroyImmediate(mesh);
        }
    }

    private int CountOwnedMeshesInActiveChunks()
    {
        int count = 0;
        for (int i = 0; i < _activeChunksList.Count; i++)
        {
            GrassChunk chunk = _activeChunksList[i];
            if (chunk != null && chunk.OwnershipTag != null && chunk.OwnershipTag.OwnsMeshInstance &&
                chunk.ChunkMeshFilter != null && chunk.ChunkMeshFilter.sharedMesh != null)
            {
                count++;
            }
        }
        return count;
    }

    private long EstimateAssignedTextureMapsBytes()
    {
        long total = 0L;
        if (_terrainColorMap != null)
            total += TerrainColorMapGenerator.EstimateMemoryBytes(_terrainColorMap.width, _terrainColorMap.mipmapCount > 1);
        if (_terrainNormalMap != null)
            total += TerrainColorMapGenerator.EstimateMemoryBytes(_terrainNormalMap.width, _terrainNormalMap.mipmapCount > 1);
        if (_grassCoverageMap != null)
            total += GrassCoverageMapGenerator.EstimateCoverageMapBytes(_grassCoverageMap.width);
        if (_grassMeanColorMap != null)
            total += (long)_grassMeanColorMap.width * _grassMeanColorMap.height * 4L;
        return total;
    }

    private Camera GetActiveReferenceCamera()
    {
        if (_mainCamera == null) _mainCamera = Camera.main;
        if (_mainCamera != null) return _mainCamera;
#if UNITY_EDITOR
        if (!Application.isPlaying && UnityEditor.SceneView.lastActiveSceneView != null)
            return UnityEditor.SceneView.lastActiveSceneView.camera;
#endif
        return null;
    }

    public string BuildDiagnosticReport()
    {
        Terrain t = TerrainInstance;
        Vector3 terrainSize = t != null && t.terrainData != null ? t.terrainData.size : Vector3.zero;
        int segmentCount = _bladeTypesList != null && _bladeTypesList.Count > 0 && _bladeTypesList[0].SegmentsList != null
            ? _bladeTypesList[0].SegmentsList.Count
            : 0;

        GrassGenerationMetrics m = _lastGenerationMetrics;
        GrassCullingStats c = CullingStats;

        StringBuilder sb = new StringBuilder(1280);
        sb.AppendLine("=== Relatório de Vegetação, Memória e Desempenho ===");
        sb.AppendLine($"Unity: {Application.unityVersion} | Plataforma: {Application.platform} | Build: {(UnityEngine.Debug.isDebugBuild ? "Development" : "Release/Editor")}");
        sb.AppendLine($"Hardware: {SystemInfo.processorType} ({SystemInfo.processorCount} cores, {SystemInfo.systemMemorySize} MB RAM) | GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MB VRAM)");
        sb.AppendLine($"Resolução: {Screen.width}x{Screen.height} | Terreno: {terrainSize.x:F0}x{terrainSize.y:F0}x{terrainSize.z:F0} m");
        sb.AppendLine($"Modo: Solicitado={m.RequestedRenderingMode}, Efetivo={m.ActiveRenderingMode}, Layout={m.ActiveInstanceFormat}, Dist={m.ActiveDistributionMode}, Streaming={m.IsStreamingEnabled}, LOD={LodSettings.Enabled}");
        sb.AppendLine($"Parâmetros: Chunk={_chunkSize} m, Folhas/m²={_targetBladesPerSquareMeter:F1} (Legado={_grassDensity}), Espécies={(_bladeTypesList != null ? _bladeTypesList.Count : 0)}, Segmentos={segmentCount}, Seed={m.RandomSeed}, Cor={_colorSourceMode}");
        sb.AppendLine($"Ruído: Perlin={_perlinNoiseScale}, Clumping={_clumpingScale}, Threshold={_minimumAcceptableNoise} | Culling={_maxRenderDistance:F0} m (Preload={_streamingPreloadRadius:F0} m, Unload={_streamingUnloadRadius:F0} m)");
        sb.AppendLine($"Unidades: Tufos Res/Des={m.ResidentClumps:N0}/{m.DrawnClumps:N0} | Folhas Pot/Res/Des={m.PotentialBlades:N0}/{m.ResidentBlades:N0}/{m.DrawnBlades:N0} | Truncadas={m.TruncatedBladesByVertexLimit:N0} | Triângulos Des={m.EstimatedDrawnTriangles:N0}");
        sb.AppendLine($"Chunks: Grade={m.TotalChunks} | Residentes={c.ResidentChunks} | Visíveis={c.VisibleChunks} | Desc.Dist={c.DistanceCulledChunks} | Desc.Frustum={c.FrustumCulledChunks}");
        sb.AppendLine($"Memória Própria (Geometria+Buffers+LUT): {m.TotalOwnGeometryAndBuffersMiB:F2} MiB / Orçamento: {_memoryBudgetMiB:F0} MiB");
        sb.AppendLine($"  - Mesh Geometry: {m.EstimatedMeshMemoryMiB:F2} MiB (UV1: {m.EstimatedUV1MemoryMiB:F2} MiB, OwnedMeshes: {m.OwnedMeshCount})");
        sb.AppendLine($"  - GPU Instâncias (Cap/Uso): {m.InstanceBufferCapacityMiB:F2} / {m.InstanceBufferUsedMiB:F2} MiB (Blocos: {_indirectRenderer.BlockCount}) | ChunkTable: {m.ChunkTransformTableMiB:F3} MiB");
        sb.AppendLine($"  - Indirect Args: {m.IndirectArgsBufferMiB:F3} MiB | CPU Staging/Meta: {m.CpuStagingBufferMiB:F2} MiB | LUT Paletas: {m.PaletteLutMemoryMiB:F4} MiB");
        sb.AppendLine($"  - Texturas (separadas): {m.TextureMapsMemoryMiB:F2} MiB (Cobertura: {m.CoverageMapMemoryMiB:F2} MiB, Cor Média: {m.MeanColorMapMemoryMiB:F2} MiB) | Meshes Ref Únicas: {m.UniqueReferenceMeshCount} | LODs Adiados: {m.DeferredLodUpgrades} | Pico: {m.PeakGenerationMemoryMiB:F2} MiB | Tempo: {m.LastGenerationTimeMs:F1} ms");
        if (m.IsStreamingEnabled && _streamingManager.IsInitialized)
        {
            GrassStreamingTimingStats tStats = _streamingManager.LastFrameTimings;
            sb.AppendLine($"  - Streaming Frame: Total={tStats.TotalMs:F2} ms (Evict={tStats.EvictionMs:F2}, Spatial={tStats.SpatialQueryMs:F2}, Sample={tStats.SamplingMs:F2}, Pack={tStats.PackingMs:F2}, Upload={tStats.GpuUploadMs:F2}, Over={tStats.OverBudgetMs:F2}) | Overruns={m.BatchOverrunCount}");
            sb.AppendLine($"  - Campo Exuberante: DistVer={m.ActiveDistributionVersion} | Sub4m={m.ActiveNearSubcell4mCount}, Sub8m={m.ActiveNearSubcell8mCount} | Candidatos={m.LastFrameCandidatesEvaluated:N0} | Comandos={m.LastFrameCommandCount} | Frag={m.PoolFragmentationRatio * 100f:F1}% | BlocosVaziosMeio={m.MiddleEmptyBlockCount} | 1aCob={m.TimeToFirstCoverageMs:F1}ms / Full={m.TimeToFullQualityMs:F1}ms");
        }
        return sb.ToString();
    }

    [ContextMenu("Preencher Dados de Teste")]
    public void InjectDefaultTestData()
    {
        _grassLayersList = new List<GrassLayerConfig>
        {
            new GrassLayerConfig(0, true)
        };

        List<BladeSegment> basicSegmentsList = new List<BladeSegment>
        {
            new BladeSegment(0.03f, 0.5f),
            new BladeSegment(0.01f, 0.3f)
        };

        _bladeTypesList = new List<BladeType>
        {
            new BladeType("Grama Padrão (Código)", new Vector2(0.06f, 0.8f), 1f, basicSegmentsList, GrassAppearancePreset.GreenMeadow)
        };

        RebuildPaletteLut();
        UnityEngine.Debug.Log("Dados de teste padrão injetados com sucesso! Pode clicar em 'Gerar campo'.");
    }

    private void OnDrawGizmosSelected()
    {
        if (!_showChunkBoundsGizmos || _isIndirectActive)
            return;

        if (_activeChunksList.Count == 0)
            RecoverExistingChunksIfNeeded();

        float maxRenderDistanceSqr = _maxRenderDistance * _maxRenderDistance;
        for (int i = 0; i < _activeChunksList.Count; i++)
        {
            GrassChunk chunk = _activeChunksList[i];
            if (chunk == null || chunk.ChunkRenderer == null)
                continue;

            if (chunk.ChunkRenderer.enabled)
                Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.85f);
            else if (_shouldUseDistanceCulling && chunk.SqrDistanceToCamera > maxRenderDistanceSqr)
                Gizmos.color = new Color(0.95f, 0.25f, 0.2f, 0.5f);
            else
                Gizmos.color = new Color(1f, 0.8f, 0.15f, 0.5f);

            Gizmos.DrawWireCube(chunk.ChunkBounds.center, chunk.ChunkBounds.size);
        }
    }

    private void OnDestroy()
    {
        ClearLocalPreview();
        ReleaseIndirectResources();
        ReleasePaletteLut();
        _interactionMap1?.Release();
        _interactionMap2?.Release();
    }
}
