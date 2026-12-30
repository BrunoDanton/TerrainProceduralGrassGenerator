using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Configuração das camadas do terreno permitidas para a geração de grama.
/// </summary>
[Serializable]
public class GrassLayerConfig
{
    [SerializeField] private string _layerName = "Nova Camada";
    [SerializeField] private int _layerIndex;
    [SerializeField] private bool _canGenerateGrass = true;

    public int LayerIndex => _layerIndex;
    public bool CanGenerateGrass => _canGenerateGrass;

    public GrassLayerConfig(int layerIndex, bool canGenerate = true)
    {
        _layerName = "Camada de Teste " + layerIndex;
        _layerIndex = layerIndex;
        _canGenerateGrass = canGenerate;
    }
}

/// <summary>
/// Define a estrutura geométrica de um segmento individual da lâmina de grama.
/// </summary>
[Serializable]
public class BladeSegment
{
    [SerializeField] private float _topVerticesDistance;
    [Range(0.01f, 1f)] [SerializeField] private float _heightPercentage;

    public float TopVerticesDistance => _topVerticesDistance;
    public float HeightPercentage => _heightPercentage;

    public BladeSegment(float topDistance, float heightPercent)
    {
        _topVerticesDistance = topDistance;
        _heightPercentage = heightPercent;
    }
}

/// <summary>
/// Configuração visual, dimensional e de densidade de um tipo específico de grama.
/// </summary>
[Serializable]
public class BladeType
{
    [SerializeField] private string _name = "Tipo de Lâmina";
    
    [Header("Forma")]
    [SerializeField] private Vector2 _bladeSize = new Vector2(0.05f, 1f);
    [SerializeField] private List<BladeSegment> _segmentsList = new List<BladeSegment>();
    
    [Header("Aparência")]
    [SerializeField] private bool _hasGradient = true;
    [Range(0f, 1f)] [SerializeField] private float _baseBrightness = 0.3f;
    [Range(0f, 1f)] [SerializeField] private float _tipBrightness = 1f;
    
    [Header("Densidade Relativa")]
    [Range(0.1f, 5f)] [SerializeField] private float _densityMultiplier = 1f;

    [Header("Aparência e Tufo (Espécie)")]
    [SerializeField] private GrassSpeciesAppearance _appearance = GrassSpeciesAppearance.CreateDefault();

    public string Name
    {
        get => _name;
        set => _name = value;
    }

    public Vector2 BladeSize => _bladeSize;
    public List<BladeSegment> SegmentsList => _segmentsList;
    public bool HasGradient => _hasGradient;
    public float BaseBrightness => _baseBrightness;
    public float TipBrightness => _tipBrightness;
    public float DensityMultiplier => _densityMultiplier;

    public GrassSpeciesAppearance Appearance
    {
        get
        {
            if (_appearance == null)
                _appearance = GrassSpeciesAppearance.CreateDefault();
            return _appearance;
        }
        set => _appearance = value ?? GrassSpeciesAppearance.CreateDefault();
    }

    public string ProfileId => Appearance.ProfileId;
    public GrassClumpSettings ClumpSettings => Appearance.ClumpSettings;
    public GrassSpeciesHabitatSettings HabitatSettings => Appearance.HabitatSettings;
    public float SpeciesWeight => Appearance.SpeciesWeight;

    public BladeType(string name, Vector2 size, float density, List<BladeSegment> segments, GrassAppearancePreset preset = GrassAppearancePreset.GreenMeadow)
    {
        _name = name;
        _bladeSize = size;
        _densityMultiplier = density;
        _segmentsList = segments != null ? segments : new List<BladeSegment>();
        _hasGradient = true;
        _baseBrightness = 0.3f;
        _tipBrightness = 1f;
        _appearance = GrassSpeciesAppearance.CreateDefault(preset);
    }

    public BladeType Clone(string newName = null)
    {
        List<BladeSegment> segCopy = new List<BladeSegment>();
        if (_segmentsList != null)
        {
            for (int i = 0; i < _segmentsList.Count; i++)
            {
                segCopy.Add(new BladeSegment(_segmentsList[i].TopVerticesDistance, _segmentsList[i].HeightPercentage));
            }
        }

        BladeType copy = new BladeType(string.IsNullOrEmpty(newName) ? $"{_name} (Cópia)" : newName, _bladeSize, _densityMultiplier, segCopy)
        {
            _hasGradient = _hasGradient,
            _baseBrightness = _baseBrightness,
            _tipBrightness = _tipBrightness,
            _appearance = Appearance.Clone(preserveId: false)
        };
        return copy;
    }
}

/// <summary>
/// Resoluções suportadas para o mapa de cores do terreno gerado na GPU.
/// </summary>
public enum TerrainColorMapResolution
{
    Res512 = 512,
    Res1024 = 1024,
    Res2048 = 2048,
    Res4096 = 4096
}

/// <summary>
/// Modos de diagnóstico visual exibidos pelos shaders de grama e terreno.
/// </summary>
public enum GrassDebugVisualizationMode
{
    None = 0,
    TerrainColor = 1,
    FadeFactor = 2,
    BlendedNormal = 3,
    LodBand = 4,
    RootFill = 5,
    ExclusionMask = 6,
    CoverageMap = 7,
    UnlitFinalColor = 8,
    LodTransitionHeatmap = 9
}

/// <summary>
/// Modo de renderização da grama: meshes por chunk (compatibilidade) ou instancing indireto na GPU.
/// </summary>
public enum GrassRenderingMode
{
    ChunkMeshes = 0,
    IndirectInstanced = 1
}

/// <summary>
/// Espaço de coordenadas usado para avaliar os ruídos Perlin e Voronoi da distribuição.
/// NormalizedLegacy preserva exatamente cenas antigas (UV normalizado 0..1);
/// WorldMeters usa escala mundial em metros, independente do tamanho do terreno e contínua entre terrenos adjacentes.
/// </summary>
public enum GrassNoiseSpaceMode
{
    NormalizedLegacy = 0,
    WorldMeters = 1
}

/// <summary>
/// Estatísticas instantâneas do sistema de culling e streaming (sem alocação por frame).
/// </summary>
public struct GrassCullingStats
{
    public int TotalChunks;
    public int ResidentChunks;
    public int VisibleChunks;
    public int DistanceCulledChunks;
    public int FrustumCulledChunks;
    public int PreloadedNotVisibleChunks;
    public int PendingLoadChunks;
    public float NearestChunkDistance;
    public float FarthestVisibleChunkDistance;
}

/// <summary>
/// Métricas detalhadas de geometria, buffers, orçamento de memória e pico de geração (Etapa 1).
/// Contabiliza cada alocação própria da grama exatamente uma vez, separando texturas e picos transitórios.
/// </summary>
[Serializable]
public struct GrassGenerationMetrics
{
    public GrassRenderingMode RequestedRenderingMode;
    public GrassRenderingMode ActiveRenderingMode;
    public GrassDistributionMode ActiveDistributionMode;
    public GrassDistributionVersion ActiveDistributionVersion;
    public GrassInstanceFormat ActiveInstanceFormat;
    public string FallbackReason;
    public bool IsStreamingEnabled;
    public int RandomSeed;

    // Contagens de chunks, tufos e folhas (potenciais, residentes, desenhadas e truncadas)
    public int TotalChunks;
    public int ResidentChunks;
    public int VisibleChunks;
    public int PotentialBlades;
    public int TotalBlades; // Alias de folhas residentes para retrocompatibilidade
    public int ResidentBlades;
    public int DrawnBlades;
    public int ResidentClumps;
    public int DrawnClumps;
    public int TruncatedBladesByVertexLimit;
    public long EstimatedDrawnTriangles;

    // Geometria (caminho de meshes ou meshes de referência compartilhadas)
    public int TotalVertices;
    public int TotalTriangles;
    public int OwnedMeshCount;

    // Bytes alocados por categoria (cada alocação contada uma única vez)
    public long EstimatedMeshMemoryBytes;
    public long EstimatedUV1MemoryBytes;
    public long InstanceBufferCapacityBytes;
    public long InstanceBufferUsedBytes;
    public long ChunkTransformTableBytes;
    public long VisibilityBufferBytes;
    public long IndirectArgsBufferBytes;
    public long CpuStagingBufferBytes;
    public long PaletteLutMemoryBytes;
    public long TextureMapsMemoryBytes;
    public long CoverageMapMemoryBytes;
    public long MeanColorMapMemoryBytes;
    public int UniqueReferenceMeshCount;
    public int DeferredLodUpgrades;
    public int ActiveNearSubcell4mCount;
    public int ActiveNearSubcell8mCount;
    public long LastFrameCandidatesEvaluated;
    public int LastFrameCommandCount;
    public float PoolFragmentationRatio;
    public int MiddleEmptyBlockCount;
    public int BatchOverrunCount;
    public float TimeToFirstCoverageMs;
    public float TimeToFullQualityMs;
    public bool DensityReducedByBudget;

    // Pico transitório e tempo de geração
    public long PeakGenerationMemoryBytes;
    public float LastGenerationTimeMs;

    // Estado de compatibilidade e orçamento
    public bool GeneratedWithColorMap;
    public bool HasLegacyMeshesWithoutUV1;
    public bool BudgetExceeded;
    public bool GenerationAbortedByBudget;
    public string AbortReason;

    public long TotalOwnGeometryAndBuffersBytes =>
        EstimatedMeshMemoryBytes +
        InstanceBufferCapacityBytes +
        ChunkTransformTableBytes +
        VisibilityBufferBytes +
        IndirectArgsBufferBytes +
        CpuStagingBufferBytes +
        PaletteLutMemoryBytes;

    public float EstimatedMeshMemoryMiB => EstimatedMeshMemoryBytes / (1024f * 1024f);
    public float EstimatedUV1MemoryMiB => EstimatedUV1MemoryBytes / (1024f * 1024f);
    public float InstanceBufferCapacityMiB => InstanceBufferCapacityBytes / (1024f * 1024f);
    public float InstanceBufferUsedMiB => InstanceBufferUsedBytes / (1024f * 1024f);
    public float ChunkTransformTableMiB => ChunkTransformTableBytes / (1024f * 1024f);
    public float VisibilityBufferMiB => VisibilityBufferBytes / (1024f * 1024f);
    public float IndirectArgsBufferMiB => IndirectArgsBufferBytes / (1024f * 1024f);
    public float CpuStagingBufferMiB => CpuStagingBufferBytes / (1024f * 1024f);
    public float PaletteLutMemoryMiB => PaletteLutMemoryBytes / (1024f * 1024f);
    public float TextureMapsMemoryMiB => TextureMapsMemoryBytes / (1024f * 1024f);
    public float CoverageMapMemoryMiB => CoverageMapMemoryBytes / (1024f * 1024f);
    public float MeanColorMapMemoryMiB => MeanColorMapMemoryBytes / (1024f * 1024f);
    public float PeakGenerationMemoryMiB => PeakGenerationMemoryBytes / (1024f * 1024f);
    public float TotalOwnGeometryAndBuffersMiB => TotalOwnGeometryAndBuffersBytes / (1024f * 1024f);
}

/// <summary>
/// Representa um bloco ou agrupamento de grama gerado para otimização de Culling e performance.
/// </summary>
public class GrassChunk
{
    public GameObject ChunkGameObject { get; private set; }
    public MeshFilter ChunkMeshFilter { get; private set; }
    public MeshRenderer ChunkRenderer { get; private set; }
    public GrassChunkOwnedMeshTag OwnershipTag { get; private set; }
    public Vector3 CenterPosition { get; private set; }
    public float SqrDistanceToCamera { get; set; }
    public float DistanceToCamera => Mathf.Sqrt(SqrDistanceToCamera);
    public bool IsVisible { get; set; }
    public Bounds ChunkBounds { get; private set; }
    public int VertexCount { get; private set; }
    public int BladeCount { get; private set; }
    public bool HasRootUV1 { get; private set; }
    public int LayoutVersion { get; private set; }

    public GrassChunk(
        GameObject chunkObject,
        MeshRenderer renderer,
        Bounds bounds,
        Vector3 center,
        MeshFilter meshFilter = null,
        int vertexCount = 0,
        bool hasRootUV1 = false,
        int bladeCount = 0,
        int layoutVersion = 0,
        GrassChunkOwnedMeshTag ownershipTag = null)
    {
        ChunkGameObject = chunkObject;
        ChunkRenderer = renderer;
        ChunkMeshFilter = meshFilter != null ? meshFilter : (chunkObject != null ? chunkObject.GetComponent<MeshFilter>() : null);
        OwnershipTag = ownershipTag != null ? ownershipTag : (chunkObject != null ? chunkObject.GetComponent<GrassChunkOwnedMeshTag>() : null);
        CenterPosition = center;
        ChunkBounds = bounds;
        VertexCount = vertexCount;
        BladeCount = bladeCount;
        HasRootUV1 = hasRootUV1;
        LayoutVersion = layoutVersion;
        IsVisible = renderer != null && renderer.enabled;
    }

    /// <summary>
    /// Atualiza os limites em espaço mundial a partir do MeshRenderer atual.
    /// </summary>
    public void RefreshWorldBounds()
    {
        if (ChunkRenderer != null)
        {
            ChunkBounds = ChunkRenderer.bounds;
            CenterPosition = ChunkBounds.center;
        }
    }

    /// <summary>
    /// Define explicitamente os limites do chunk em espaço mundial.
    /// </summary>
    public void UpdateBounds(Bounds worldBounds)
    {
        ChunkBounds = worldBounds;
    }
}