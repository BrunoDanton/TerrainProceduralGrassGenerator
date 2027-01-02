using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// Sistema de mapa de interação dinâmica na GPU com particionamento espacial em tiles (Sprint 12 + 13 + 13.1).
/// - Ping-pong RenderTexture R16G16B16A16_SFloat em coordenadas mundiais com scroll exato por texel.
/// - Lista compacta dinâmica de interatores por tile (prefix sum 2-pass, 16.384 slots = 64 KiB): suporta até
///   128 objetos concentrados em um único tile sem descarte silencioso, com telemetria explícita de saturação.
/// - Histórico de posição independente POR MAPA (indexado por InstanceID), reiniciado ao limpar, desativar
///   ou quando um interator sai da seleção (zero rastros retroativos e zero conflito entre múltiplos terrenos).
/// - Expiração por coordenadas mundiais de tiles (WorldTileKey): elimina expansão artificial em oscilações sub-tile.
/// </summary>
public sealed class GrassTrailMapSystem : IDisposable
{
    public const int DefaultResolution = 512;
    public const float DefaultWorldSizeMeters = 128f;
    public const float DefaultMaxTrailMagnitude = 1.25f;
    public const float DefaultTrampleAccumRate = 0.65f;
    public const float FixedSimulationStepSeconds = 1f / 60f;

    public const int TileGridSize = 16;
    public const int TotalTileCount = TileGridSize * TileGridSize;
    public const int TileIndexBufferCapacity = MaxComputeInteractors * TotalTileCount; // 128 * 256 = 32.768 (128 KiB, acomoda pior caso teórico sem overflow)
    public const int MaxComputeInteractors = GrassInteractionManager.MaxComputeInteractors;

    [StructLayout(LayoutKind.Sequential)]
    private struct GpuInteractorData
    {
        public Vector4 PosRadius;
        public Vector4 VelStrength;
        public Vector4 ShapeParams;
        public Vector4 PrevPos;
        public const int StrideBytes = 64;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TileSpanGpu
    {
        public uint StartOffset;
        public uint Count;
        public const int StrideBytes = 8;
    }

    private struct TrailHistoryEntry
    {
        public Vector3 LastPos;
        public int LastSeenGeneration;
    }

    private struct WorldTileKey : IEquatable<WorldTileKey>
    {
        public int TX;
        public int TZ;
        public bool Equals(WorldTileKey other) => TX == other.TX && TZ == other.TZ;
        public override bool Equals(object obj) => obj is WorldTileKey other && Equals(other);
        public override int GetHashCode() => unchecked((TX * 397) ^ TZ);
    }

    private static readonly int _prevTrailMapId = Shader.PropertyToID("_PrevTrailMap");
    private static readonly int _currTrailMapId = Shader.PropertyToID("_CurrTrailMap");
    private static readonly int _terrainHeightmapId = Shader.PropertyToID("_TerrainHeightmap");
    private static readonly int _interactorsBufferId = Shader.PropertyToID("_InteractorsBuffer");
    private static readonly int _activeTileIndicesId = Shader.PropertyToID("_ActiveTileIndices");
    private static readonly int _tileInteractorSpansId = Shader.PropertyToID("_TileInteractorSpans");
    private static readonly int _tileInteractorIndicesId = Shader.PropertyToID("_TileInteractorIndices");
    private static readonly int _resolutionId = Shader.PropertyToID("_Resolution");
    private static readonly int _scrollTexelsId = Shader.PropertyToID("_ScrollTexels");
    private static readonly int _tileGridSizeId = Shader.PropertyToID("_TileGridSize");
    private static readonly int _tileSizeTexelsId = Shader.PropertyToID("_TileSizeTexels");
    private static readonly int _activeTileCountId = Shader.PropertyToID("_ActiveTileCount");
    private static readonly int _mapWorldParamsId = Shader.PropertyToID("_MapWorldParams");
    private static readonly int _simParamsId = Shader.PropertyToID("_SimParams");
    private static readonly int _terrainHeightParamsId = Shader.PropertyToID("_TerrainHeightParams");
    private static readonly int _terrainYParamsId = Shader.PropertyToID("_TerrainYParams");

    private ComputeShader _computeShader;
    private int _clearKernel = -1;
    private int _scrollKernel = -1;
    private int _stepTilesKernel = -1;

    private RenderTexture _rtA;
    private RenderTexture _rtB;
    private bool _readFromA = true;
    private bool _isInitialized;
    private bool _hasOrigin;

    private int _resolution = DefaultResolution;
    private float _worldSizeMeters = DefaultWorldSizeMeters;
    private float _texelWorldSize = DefaultWorldSizeMeters / DefaultResolution;
    private int _tileSizeTexels = DefaultResolution / TileGridSize;
    private float _tileWorldSize = DefaultWorldSizeMeters / TileGridSize;
    private Vector2Int _originTexel;
    private Vector2 _worldOriginXZ;

    private float _maxTrailMagnitude = DefaultMaxTrailMagnitude;
    private float _trampleAccumRate = DefaultTrampleAccumRate;
    private float _maxExpirySeconds = 30f;

    // Buffers GPU reutilizados (alocados 1 única vez no Initialize -> 0 B GC/frame)
    private GraphicsBuffer _interactorsBuffer;
    private GraphicsBuffer _activeTileIndicesBuffer;
    private GraphicsBuffer _tileSpansBuffer;
    private GraphicsBuffer _tileInteractorIndicesBuffer;

    // Arrays CPU pré-alocados (0 B GC/frame)
    private readonly GpuInteractorData[] _gpuInteractorsStaging = new GpuInteractorData[MaxComputeInteractors];
    private readonly int[] _interactorMinTX = new int[MaxComputeInteractors];
    private readonly int[] _interactorMaxTX = new int[MaxComputeInteractors];
    private readonly int[] _interactorMinTZ = new int[MaxComputeInteractors];
    private readonly int[] _interactorMaxTZ = new int[MaxComputeInteractors];
    private readonly bool[] _interactorInWindow = new bool[MaxComputeInteractors];
    private readonly bool[] _interactorProcessedFlag = new bool[MaxComputeInteractors];

    private readonly bool[] _localTileHasRecovery = new bool[TotalTileCount];
    private readonly uint[] _activeTileBitmask = new uint[8]; // 256 bits (16x16 tiles locais) compartilhado CPU <-> GPU Culling
    private readonly uint[] _activeTileIndicesStaging = new uint[TotalTileCount];
    private readonly TileSpanGpu[] _tileSpansStaging = new TileSpanGpu[TotalTileCount];
    private readonly uint[] _tileInteractorIndicesStaging = new uint[TileIndexBufferCapacity];
    private readonly int[] _tileTempCounts = new int[TotalTileCount];
    private readonly int[] _tileWriteCursors = new int[TotalTileCount];
    private readonly Vector4[] _resolvedPrevPosBuffer = new Vector4[MaxComputeInteractors];

    // Histórico de posição independente POR MAPA (evita conflito entre múltiplos terrenos e rastros retroativos)
    private readonly Dictionary<int, TrailHistoryEntry> _perMapHistory = new Dictionary<int, TrailHistoryEntry>(MaxComputeInteractors);
    private readonly List<int> _staleHistoryKeysScratch = new List<int>(MaxComputeInteractors);
    private int _historyGeneration;

    // Expiração em coordenadas mundiais fixas de tiles (elimina expansão artificial em oscilações sub-tile!)
    private readonly Dictionary<WorldTileKey, float> _worldTileExpiries = new Dictionary<WorldTileKey, float>(256);
    private readonly List<WorldTileKey> _worldTileKeysScratch = new List<WorldTileKey>(256);

    // Telemetria e estado
    private bool _hasActiveTrails;
    private float _secondsSinceLastStamp;
    private Bounds _activeTrailWorldBounds;
    private bool _hasActiveTrailBounds;
    private int _stepCount;
    private bool _lastStepDispatched;
    private bool _lastStepHadInteractors;
    private float _fixedStepAccumulator;
    private int _activeTileCount;
    private int _activeContactTileCount;
    private int _activeRecoveryTileCount;

    public int OverflowTileCount { get; private set; }
    public int DiscardedTileInteractorReferences { get; private set; }
    public int MaxInteractorsInSingleTile { get; private set; }
    public float AverageInteractorsPerActiveTile { get; private set; }
    public int UniqueProcessedInteractorCount { get; private set; }
    public int TotalTileReferences { get; private set; }
    public int HeightmapRebuildCount { get; private set; }

    private Texture2D _terrainHeightTex;
    private Terrain _cachedTerrain;
    private TerrainData _cachedTerrainData;
    private uint _cachedHeightmapVersion;
    private bool _heightmapDirty;
    private Vector4 _terrainHeightParams;
    private Vector4 _terrainYParams;

    public bool IsInitialized => _isInitialized;
    public int Resolution => _resolution;
    public float WorldSizeMeters => _worldSizeMeters;
    public float TexelWorldSize => _texelWorldSize;
    public Vector2 WorldOriginXZ => _worldOriginXZ;
    public RenderTexture CurrentTrailTexture => _isInitialized ? (_readFromA ? _rtA : _rtB) : null;
    public bool HasActiveTrails => _isInitialized && _hasActiveTrails;
    public bool LastStepDispatched => _lastStepDispatched;
    public bool IsRecoveryOnlyActive => _isInitialized && _hasActiveTrails && !_lastStepHadInteractors;
    public Bounds ActiveTrailWorldBounds => _activeTrailWorldBounds;
    public int ActiveTileCount => _activeTileCount;
    public int ActiveContactTileCount => _activeContactTileCount;
    public int ActiveRecoveryTileCount => _activeRecoveryTileCount;
    public int ActiveWorldTileCount => _worldTileExpiries.Count;
    public float ActiveTrailAreaM2 => _activeTileCount * _tileWorldSize * _tileWorldSize;
    public float SecondsSinceLastStamp => _secondsSinceLastStamp;
    public int StepCount => _stepCount;
    public long EstimatedTrailMapTexturesBytes => _isInitialized ? (long)_resolution * _resolution * 8L * 2L : 0L;
    public long EstimatedGpuBuffersBytes =>
        _isInitialized
            ? (long)MaxComputeInteractors * GpuInteractorData.StrideBytes +
              (long)TotalTileCount * (4L + TileSpanGpu.StrideBytes) +
              (long)TileIndexBufferCapacity * 4L
            : 0L;
    public long EstimatedGpuMemoryBytes => EstimatedTrailMapTexturesBytes + EstimatedGpuBuffersBytes;

    public Vector4 GetShaderTrailMapParams(bool enabled, float trailStrength = 1f)
    {
        float effStrength = Mathf.Clamp(trailStrength, 0f, 3f);
        if (!_isInitialized || !enabled || !_hasActiveTrails || effStrength <= 0.001f)
            return new Vector4(0f, 0f, 0f, 0f);
        return new Vector4(_worldOriginXZ.x, _worldOriginXZ.y, 1f / Mathf.Max(1f, _worldSizeMeters), effStrength);
    }

    public static bool IsPlatformSupported()
    {
        return SystemInfo.supportsComputeShaders &&
               SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore);
    }

    public void InvalidateTerrainHeightmap()
    {
        _heightmapDirty = true;
    }

    public void ResetPositionHistory()
    {
        _perMapHistory.Clear();
        _historyGeneration++;
    }

    public void SetTerrainHeightmap(Terrain terrain, float maxGrassHeight = 1.2f, bool forceRebuild = false, uint heightmapVersion = 0u)
    {
        float safeMaxH = Mathf.Clamp(maxGrassHeight, 0.1f, 6f);
        if (terrain == null || terrain.terrainData == null)
        {
            _terrainYParams = new Vector4(0f, 1f, safeMaxH, 0f);
            return;
        }

        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.GetPosition();
        Vector3 tSize = td.size;
        _terrainHeightParams = new Vector4(tPos.x, tPos.z, 1f / Mathf.Max(0.01f, tSize.x), 1f / Mathf.Max(0.01f, tSize.z));
        _terrainYParams = new Vector4(tPos.y, tSize.y, safeMaxH, 1f);

        bool versionChanged = heightmapVersion != 0u && heightmapVersion != _cachedHeightmapVersion;
        if (!forceRebuild && !_heightmapDirty && !versionChanged && _terrainHeightTex != null && _cachedTerrain == terrain && _cachedTerrainData == td)
            return;

        _cachedTerrain = terrain;
        _cachedTerrainData = td;
        _cachedHeightmapVersion = heightmapVersion;
        _heightmapDirty = false;
        ReleaseHeightmapTexture();

        int srcRes = td.heightmapResolution;
        int res = Mathf.Min(256, srcRes);
        _terrainHeightTex = new Texture2D(res, res, TextureFormat.RFloat, mipChain: false, linear: true)
        {
            name = "GrassTrailTerrainHeightmap",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        float[,] heights = td.GetHeights(0, 0, srcRes, srcRes);
        Color[] pixels = new Color[res * res];
        for (int z = 0; z < res; z++)
        {
            int sz = Mathf.Clamp(Mathf.RoundToInt(z * (srcRes - 1f) / Mathf.Max(1, res - 1)), 0, srcRes - 1);
            for (int x = 0; x < res; x++)
            {
                int sx = Mathf.Clamp(Mathf.RoundToInt(x * (srcRes - 1f) / Mathf.Max(1, res - 1)), 0, srcRes - 1);
                pixels[z * res + x] = new Color(heights[sz, sx], 0f, 0f, 1f);
            }
        }
        _terrainHeightTex.SetPixels(pixels);
        _terrainHeightTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        HeightmapRebuildCount++;
    }

    private void ReleaseHeightmapTexture()
    {
        if (_terrainHeightTex != null)
        {
            UnityEngine.Object.DestroyImmediate(_terrainHeightTex);
            _terrainHeightTex = null;
        }
    }

    public bool Initialize(
        int resolution = DefaultResolution,
        float worldSizeMeters = DefaultWorldSizeMeters,
        float maxTrailMagnitude = DefaultMaxTrailMagnitude,
        float trampleAccumRate = DefaultTrampleAccumRate,
        float maxSpeciesRecoveryTime = 14f)
    {
        int clampedRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(128, resolution)), 128, 1024);
        float clampedWorld = Mathf.Clamp(worldSizeMeters, 32f, 512f);

        _maxTrailMagnitude = Mathf.Clamp(maxTrailMagnitude, 0.2f, 3.0f);
        _trampleAccumRate = Mathf.Clamp(trampleAccumRate, 0f, 3.0f);
        _maxExpirySeconds = Mathf.Clamp(maxSpeciesRecoveryTime * 3.5f, 8f, 120f);

        if (_isInitialized && _resolution == clampedRes && Mathf.Abs(_worldSizeMeters - clampedWorld) < 0.01f && _rtA != null && _rtB != null)
            return true;

        Dispose();

        if (!IsPlatformSupported())
            return false;

        _computeShader = Resources.Load<ComputeShader>("GrassTrailSimulation");
        if (_computeShader == null)
            return false;

        _clearKernel = _computeShader.FindKernel("ClearTrailMap");
        _scrollKernel = _computeShader.FindKernel("ScrollTrailMap");
        _stepTilesKernel = _computeShader.FindKernel("StepActiveTilesInPlace");

        _resolution = clampedRes;
        _worldSizeMeters = clampedWorld;
        _texelWorldSize = _worldSizeMeters / _resolution;
        _tileSizeTexels = _resolution / TileGridSize;
        _tileWorldSize = _worldSizeMeters / TileGridSize;

        _rtA = CreateTrailRenderTexture(_resolution, "GrassTrailMap_A");
        _rtB = CreateTrailRenderTexture(_resolution, "GrassTrailMap_B");
        _interactorsBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxComputeInteractors, GpuInteractorData.StrideBytes);
        _activeTileIndicesBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalTileCount, sizeof(uint));
        _tileSpansBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalTileCount, TileSpanGpu.StrideBytes);
        _tileInteractorIndicesBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TileIndexBufferCapacity, sizeof(uint));

        _readFromA = true;
        _hasOrigin = false;
        _isInitialized = true;

        ClearTrails();
        return true;
    }

    public void UpdateTuningParameters(float maxTrailMagnitude, float trampleAccumRate, float maxSpeciesRecoveryTime)
    {
        _maxTrailMagnitude = Mathf.Clamp(maxTrailMagnitude, 0.2f, 3.0f);
        _trampleAccumRate = Mathf.Clamp(trampleAccumRate, 0f, 3.0f);
        _maxExpirySeconds = Mathf.Clamp(maxSpeciesRecoveryTime * 3.5f, 8f, 120f);
    }

    private static RenderTexture CreateTrailRenderTexture(int res, string name)
    {
        var desc = new RenderTextureDescriptor(res, res)
        {
            graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat,
            depthBufferBits = 0,
            msaaSamples = 1,
            enableRandomWrite = true,
            useMipMap = false,
            autoGenerateMips = false,
            sRGB = false
        };
        RenderTexture rt = new RenderTexture(desc)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        rt.Create();
        return rt;
    }

    public void ClearTrails()
    {
        if (!_isInitialized || _computeShader == null || _rtA == null || _rtB == null)
            return;

        int groups = Mathf.CeilToInt(_resolution / 8f);
        _computeShader.SetInts(_resolutionId, _resolution, _resolution);

        _computeShader.SetTexture(_clearKernel, _currTrailMapId, _rtA);
        _computeShader.Dispatch(_clearKernel, groups, groups, 1);

        _computeShader.SetTexture(_clearKernel, _currTrailMapId, _rtB);
        _computeShader.Dispatch(_clearKernel, groups, groups, 1);

        _worldTileExpiries.Clear();
        _perMapHistory.Clear();
        Array.Clear(_activeTileBitmask, 0, 8);
        _historyGeneration++;
        Array.Clear(_localTileHasRecovery, 0, TotalTileCount);
        Array.Clear(_activeTileBitmask, 0, 8);
        _hasActiveTrails = false;
        _hasActiveTrailBounds = false;
        _secondsSinceLastStamp = 0f;
        _fixedStepAccumulator = 0f;
        _activeTrailWorldBounds = default;
        _activeTileCount = 0;
        _activeContactTileCount = 0;
        _activeRecoveryTileCount = 0;
        OverflowTileCount = 0;
        DiscardedTileInteractorReferences = 0;
        MaxInteractorsInSingleTile = 0;
        AverageInteractorsPerActiveTile = 0f;
        UniqueProcessedInteractorCount = 0;
        TotalTileReferences = 0;
    }

    /// <summary>
    /// Copia o bitmask 16x16 (256 bits) de tiles ativos na janela corrente para o GPU Compute Culling
    /// (zero alocação GC, garante paridade exata por tile entre CPU e GPU inclusive em rastros separados).
    /// </summary>
    public void CopyActiveTileMaskForGpu(int[] mask0, int[] mask1, out Vector4 tileGridParams)
    {
        if (!_isInitialized || !_hasActiveTrails || _activeTileCount <= 0)
        {
            for (int i = 0; i < 4; i++) { mask0[i] = 0; mask1[i] = 0; }
            tileGridParams = Vector4.zero;
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            mask0[i] = unchecked((int)_activeTileBitmask[i]);
            mask1[i] = unchecked((int)_activeTileBitmask[i + 4]);
        }
        tileGridParams = new Vector4(_worldOriginXZ.x, _worldOriginXZ.y, 1f / Mathf.Max(0.01f, _tileWorldSize), 1f);
    }

    /// <summary>
    /// Consulta espacial O(1) pelo bitmask 16x16 de tiles ativos na janela corrente:
    /// retorna true somente se worldBounds intersectar ao menos um tile com rastro ativo.
    /// Usa exatamente a mesma aritmética que GrassGpuCulling.compute (paridade CPU/GPU 100%).
    /// </summary>
    public bool IntersectsAnyActiveTile(in Bounds worldBounds)
    {
        if (!_isInitialized || !_hasActiveTrails || _activeTileCount <= 0)
            return false;

        float winMinX = _worldOriginXZ.x;
        float winMinZ = _worldOriginXZ.y;
        float winMaxX = winMinX + _worldSizeMeters;
        float winMaxZ = winMinZ + _worldSizeMeters;
        if (worldBounds.max.x < winMinX || worldBounds.min.x > winMaxX ||
            worldBounds.max.z < winMinZ || worldBounds.min.z > winMaxZ)
            return false;

        float invTile = 1f / Mathf.Max(0.01f, _tileWorldSize);
        int minTX = Mathf.Clamp(Mathf.FloorToInt((worldBounds.min.x - winMinX) * invTile), 0, TileGridSize - 1);
        int maxTX = Mathf.Clamp(Mathf.FloorToInt((worldBounds.max.x - winMinX) * invTile), 0, TileGridSize - 1);
        int minTZ = Mathf.Clamp(Mathf.FloorToInt((worldBounds.min.z - winMinZ) * invTile), 0, TileGridSize - 1);
        int maxTZ = Mathf.Clamp(Mathf.FloorToInt((worldBounds.max.z - winMinZ) * invTile), 0, TileGridSize - 1);

        for (int tz = minTZ; tz <= maxTZ; tz++)
        {
            int row = tz * TileGridSize;
            for (int tx = minTX; tx <= maxTX; tx++)
            {
                int bitIdx = row + tx;
                if ((_activeTileBitmask[bitIdx >> 5] & (1u << (bitIdx & 31))) != 0u)
                    return true;
            }
        }
        return false;
    }

    public void StepSimulation(
        Vector3 centerWorldPos,
        float dt,
        int interactorCount,
        Vector4[] posRadius,
        Vector4[] velStrength,
        Vector4[] shapeParams,
        Vector4[] prevPos = null,
        GrassInteractor[] selectedInteractors = null)
    {
        _lastStepDispatched = false;
        _lastStepHadInteractors = false;
        if (!_isInitialized || _computeShader == null || _rtA == null || _rtB == null)
            return;

        if (dt <= 1e-6f)
            return;

        float safeDt = Mathf.Clamp(dt, 0f, 0.5f);
        int clampedInterCount = (posRadius != null && velStrength != null && shapeParams != null)
            ? Mathf.Clamp(interactorCount, 0, Mathf.Min(MaxComputeInteractors, posRadius.Length))
            : 0;

        bool anyActiveInteractor = false;
        for (int i = 0; i < clampedInterCount; i++)
        {
            if (posRadius[i].w > 0.0001f && velStrength[i].w > 0.0001f)
            {
                anyActiveInteractor = true;
                break;
            }
        }

        _lastStepHadInteractors = anyActiveInteractor;
        if (!anyActiveInteractor && !_hasActiveTrails)
        {
            if (_perMapHistory.Count > 0) _perMapHistory.Clear();
            return;
        }

        _fixedStepAccumulator += safeDt;
        const float eps = 1e-5f;
        if (_fixedStepAccumulator + eps < FixedSimulationStepSeconds)
            return;

        int substeps = Mathf.FloorToInt((_fixedStepAccumulator + eps) / FixedSimulationStepSeconds);
        float stepDt;
        if (substeps > 4)
        {
            stepDt = _fixedStepAccumulator;
            substeps = 1;
        }
        else
        {
            stepDt = _fixedStepAccumulator / substeps;
        }
        _fixedStepAccumulator = 0f;

        // 1. Atualiza origem da janela com snap exato a texel e faz scroll da textura GPU se necessário
        float halfWorld = _worldSizeMeters * 0.5f;
        int targetOriginX = Mathf.FloorToInt((centerWorldPos.x - halfWorld) / _texelWorldSize);
        int targetOriginZ = Mathf.FloorToInt((centerWorldPos.z - halfWorld) / _texelWorldSize);
        Vector2Int targetOriginTexel = new Vector2Int(targetOriginX, targetOriginZ);

        Vector2Int scrollTexels;
        if (!_hasOrigin)
        {
            _originTexel = targetOriginTexel;
            scrollTexels = Vector2Int.zero;
            _hasOrigin = true;
        }
        else
        {
            scrollTexels = targetOriginTexel - _originTexel;
            _originTexel = targetOriginTexel;
        }
        _worldOriginXZ = new Vector2(_originTexel.x * _texelWorldSize, _originTexel.y * _texelWorldSize);

        if (scrollTexels.x != 0 || scrollTexels.y != 0)
        {
            RenderTexture prevRt = _readFromA ? _rtA : _rtB;
            RenderTexture currRt = _readFromA ? _rtB : _rtA;
            _computeShader.SetTexture(_scrollKernel, _prevTrailMapId, prevRt);
            _computeShader.SetTexture(_scrollKernel, _currTrailMapId, currRt);
            _computeShader.SetInts(_resolutionId, _resolution, _resolution);
            _computeShader.SetInts(_scrollTexelsId, scrollTexels.x, scrollTexels.y);
            int fullGroups = Mathf.CeilToInt(_resolution / 8f);
            _computeShader.Dispatch(_scrollKernel, fullGroups, fullGroups, 1);
            _readFromA = !_readFromA;
        }

        // 2. Resolve histórico independente POR MAPA (ignora histórico compartilhado quando selectedInteractors é fornecido)
        int prevGen = _historyGeneration;
        int currGen = ++_historyGeneration;
        for (int k = 0; k < clampedInterCount; k++)
        {
            if (selectedInteractors != null && k < selectedInteractors.Length && selectedInteractors[k] != null)
            {
                int id = selectedInteractors[k].GetInstanceID();
                if (_perMapHistory.TryGetValue(id, out TrailHistoryEntry entry) && entry.LastSeenGeneration == prevGen)
                {
                    _resolvedPrevPosBuffer[k] = new Vector4(entry.LastPos.x, entry.LastPos.y, entry.LastPos.z, 1f);
                }
                else
                {
                    _resolvedPrevPosBuffer[k] = Vector4.zero;
                }
            }
            else if (prevPos != null && k < prevPos.Length)
            {
                _resolvedPrevPosBuffer[k] = prevPos[k];
            }
            else
            {
                _resolvedPrevPosBuffer[k] = Vector4.zero;
            }
        }

        RenderTexture activeRt = _readFromA ? _rtA : _rtB;
        int tileGroups = Mathf.Max(1, _tileSizeTexels / 8);
        float invTileWorld = 1f / Mathf.Max(0.01f, _tileWorldSize);
        float winMinX = _worldOriginXZ.x;
        float winMaxX = _worldOriginXZ.x + _worldSizeMeters;
        float winMinZ = _worldOriginXZ.y;
        float winMaxZ = _worldOriginXZ.y + _worldSizeMeters;

        for (int sub = 0; sub < substeps; sub++)
        {
            // 2a. Decrementa expiração em coordenadas mundiais fixas de tiles (zero expansão artificial sub-tile!)
            _worldTileKeysScratch.Clear();
            foreach (var kv in _worldTileExpiries)
                _worldTileKeysScratch.Add(kv.Key);

            for (int i = 0; i < _worldTileKeysScratch.Count; i++)
            {
                WorldTileKey key = _worldTileKeysScratch[i];
                float rem = _worldTileExpiries[key] - stepDt;
                float tMinX = key.TX * _tileWorldSize;
                float tMaxX = tMinX + _tileWorldSize;
                float tMinZ = key.TZ * _tileWorldSize;
                float tMaxZ = tMinZ + _tileWorldSize;
                bool outOfWindow = tMaxX <= winMinX || tMinX >= winMaxX || tMaxZ <= winMinZ || tMinZ >= winMaxZ;
                if (rem <= 0f || outOfWindow)
                    _worldTileExpiries.Remove(key);
                else
                    _worldTileExpiries[key] = rem;
            }

            Array.Clear(_tileTempCounts, 0, TotalTileCount);
            Array.Clear(_localTileHasRecovery, 0, TotalTileCount);

            // 2b. Passe 1: prepara interatores e conta referências por tile local (SEM limite de 16/tile!)
            float t0 = sub / (float)substeps;
            float t1 = (sub + 1) / (float)substeps;
            int validInterCount = 0;

            for (int k = 0; k < clampedInterCount; k++)
            {
                Vector4 curr = posRadius[k];
                Vector4 vel = velStrength[k];
                if (curr.w <= 0.0001f || vel.w <= 0.0001f)
                    continue;

                Vector4 shp = shapeParams[k];
                Vector4 prv = _resolvedPrevPosBuffer[k];
                Vector4 effCurr = curr;
                Vector4 effPrev = prv;

                if (substeps > 1 && prv.w > 0.5f)
                {
                    Vector3 p0 = new Vector3(prv.x, prv.y, prv.z);
                    Vector3 p1 = new Vector3(curr.x, curr.y, curr.z);
                    if ((p1 - p0).sqrMagnitude <= 225f)
                    {
                        Vector3 s0 = Vector3.Lerp(p0, p1, t0);
                        Vector3 s1 = Vector3.Lerp(p0, p1, t1);
                        effPrev = new Vector4(s0.x, s0.y, s0.z, 1f);
                        effCurr = new Vector4(s1.x, s1.y, s1.z, curr.w);
                    }
                    else if (sub > 0)
                    {
                        effPrev = Vector4.zero;
                    }
                }

                int gpuIdx = validInterCount++;
                _gpuInteractorsStaging[gpuIdx] = new GpuInteractorData
                {
                    PosRadius = effCurr,
                    VelStrength = vel,
                    ShapeParams = shp,
                    PrevPos = effPrev
                };
                _interactorProcessedFlag[gpuIdx] = false;

                float r = effCurr.w;
                if (shp.x >= 1.5f) r += Mathf.Max(shp.y, shp.w);
                else if (shp.x > 0.5f) r += shp.y;

                float minX = effCurr.x - r;
                float maxX = effCurr.x + r;
                float minZ = effCurr.z - r;
                float maxZ = effCurr.z + r;
                if (effPrev.w > 0.5f)
                {
                    float dx = effCurr.x - effPrev.x;
                    float dz = effCurr.z - effPrev.z;
                    if (dx * dx + dz * dz <= 225f)
                    {
                        minX = Mathf.Min(minX, effPrev.x - r);
                        maxX = Mathf.Max(maxX, effPrev.x + r);
                        minZ = Mathf.Min(minZ, effPrev.z - r);
                        maxZ = Mathf.Max(maxZ, effPrev.z + r);
                    }
                }

                if (maxX <= winMinX || minX >= winMaxX || maxZ <= winMinZ || minZ >= winMaxZ)
                {
                    _interactorInWindow[gpuIdx] = false;
                    continue;
                }

                _interactorInWindow[gpuIdx] = true;
                int minLTX = Mathf.Clamp(Mathf.FloorToInt((minX - winMinX) * invTileWorld), 0, TileGridSize - 1);
                int maxLTX = Mathf.Clamp(Mathf.FloorToInt((maxX - winMinX) * invTileWorld), 0, TileGridSize - 1);
                int minLTZ = Mathf.Clamp(Mathf.FloorToInt((minZ - winMinZ) * invTileWorld), 0, TileGridSize - 1);
                int maxLTZ = Mathf.Clamp(Mathf.FloorToInt((maxZ - winMinZ) * invTileWorld), 0, TileGridSize - 1);
                _interactorMinTX[gpuIdx] = minLTX;
                _interactorMaxTX[gpuIdx] = maxLTX;
                _interactorMinTZ[gpuIdx] = minLTZ;
                _interactorMaxTZ[gpuIdx] = maxLTZ;

                for (int tz = minLTZ; tz <= maxLTZ; tz++)
                {
                    int row = tz * TileGridSize;
                    for (int tx = minLTX; tx <= maxLTX; tx++)
                        _tileTempCounts[row + tx]++;
                }

                // Registra expiração nos tiles MUNDIAIS fixos tocados pelo interator
                int wMinTX = Mathf.FloorToInt(minX * invTileWorld);
                int wMaxTX = Mathf.FloorToInt(maxX * invTileWorld);
                int wMinTZ = Mathf.FloorToInt(minZ * invTileWorld);
                int wMaxTZ = Mathf.FloorToInt(maxZ * invTileWorld);
                for (int wz = wMinTZ; wz <= wMaxTZ; wz++)
                    for (int wx = wMinTX; wx <= wMaxTX; wx++)
                        _worldTileExpiries[new WorldTileKey { TX = wx, TZ = wz }] = _maxExpirySeconds;
            }

            // 2c. Projeta tiles mundiais em recuperação para os tiles locais correspondentes
            foreach (var kv in _worldTileExpiries)
            {
                float tMinX = kv.Key.TX * _tileWorldSize;
                float tMaxX = tMinX + _tileWorldSize;
                float tMinZ = kv.Key.TZ * _tileWorldSize;
                float tMaxZ = tMinZ + _tileWorldSize;
                if (tMaxX <= winMinX || tMinX >= winMaxX || tMaxZ <= winMinZ || tMinZ >= winMaxZ)
                    continue;
                int lMinX = Mathf.Clamp(Mathf.FloorToInt((tMinX - winMinX) * invTileWorld), 0, TileGridSize - 1);
                int lMaxX = Mathf.Clamp(Mathf.FloorToInt((tMaxX - 1e-4f - winMinX) * invTileWorld), 0, TileGridSize - 1);
                int lMinZ = Mathf.Clamp(Mathf.FloorToInt((tMinZ - winMinZ) * invTileWorld), 0, TileGridSize - 1);
                int lMaxZ = Mathf.Clamp(Mathf.FloorToInt((tMaxZ - 1e-4f - winMinZ) * invTileWorld), 0, TileGridSize - 1);
                for (int lz = lMinZ; lz <= lMaxZ; lz++)
                    for (int lx = lMinX; lx <= lMaxX; lx++)
                        _localTileHasRecovery[lz * TileGridSize + lx] = true;
            }

            // 2d. Prefix Sum dinâmico (aloca exatamente o espaço necessário por tile -> suporta 128 no mesmo tile!)
            int runningOffset = 0;
            int overflowTiles = 0;
            int discardedRefs = 0;
            int maxInSingleTile = 0;
            int totalRefsInActive = 0;
            int activeCount = 0;
            int contactTiles = 0;
            int recoveryTiles = 0;
            bool hasBounds = false;
            Bounds tightBounds = default;
            Array.Clear(_activeTileBitmask, 0, 8);

            for (int t = 0; t < TotalTileCount; t++)
            {
                int wanted = _tileTempCounts[t];
                int avail = Math.Max(0, TileIndexBufferCapacity - runningOffset);
                int granted = Math.Min(wanted, avail);
                if (granted < wanted)
                {
                    overflowTiles++;
                    discardedRefs += (wanted - granted);
                }

                _tileSpansStaging[t] = new TileSpanGpu
                {
                    StartOffset = (uint)runningOffset,
                    Count = (uint)granted
                };
                _tileWriteCursors[t] = runningOffset;
                runningOffset += granted;

                if (granted > maxInSingleTile) maxInSingleTile = granted;
                totalRefsInActive += granted;

                if (granted > 0 || _localTileHasRecovery[t])
                {
                    _activeTileBitmask[t >> 5] |= (1u << (t & 31));
                    _activeTileIndicesStaging[activeCount++] = (uint)t;
                    if (granted > 0) contactTiles++;
                    else recoveryTiles++;

                    int tx = t % TileGridSize;
                    int tz = t / TileGridSize;
                    Vector3 bCenter = new Vector3(
                        winMinX + (tx + 0.5f) * _tileWorldSize,
                        0f,
                        winMinZ + (tz + 0.5f) * _tileWorldSize);
                    Bounds tb = new Bounds(bCenter, new Vector3(_tileWorldSize, 2000f, _tileWorldSize));
                    if (!hasBounds) { tightBounds = tb; hasBounds = true; }
                    else tightBounds.Encapsulate(tb);
                }
            }

            // 2e. Passe 2: preenche lista compacta de índices por tile
            int uniqueProcessed = 0;
            for (int gpuIdx = 0; gpuIdx < validInterCount; gpuIdx++)
            {
                if (!_interactorInWindow[gpuIdx]) continue;
                int minLTX = _interactorMinTX[gpuIdx];
                int maxLTX = _interactorMaxTX[gpuIdx];
                int minLTZ = _interactorMinTZ[gpuIdx];
                int maxLTZ = _interactorMaxTZ[gpuIdx];
                for (int tz = minLTZ; tz <= maxLTZ; tz++)
                {
                    int row = tz * TileGridSize;
                    for (int tx = minLTX; tx <= maxLTX; tx++)
                    {
                        int tIdx = row + tx;
                        uint spanEnd = _tileSpansStaging[tIdx].StartOffset + _tileSpansStaging[tIdx].Count;
                        int cursor = _tileWriteCursors[tIdx];
                        if (cursor < spanEnd)
                        {
                            _tileInteractorIndicesStaging[cursor] = (uint)gpuIdx;
                            _tileWriteCursors[tIdx] = cursor + 1;
                            if (!_interactorProcessedFlag[gpuIdx])
                            {
                                _interactorProcessedFlag[gpuIdx] = true;
                                uniqueProcessed++;
                            }
                        }
                    }
                }
            }

            OverflowTileCount = overflowTiles;
            DiscardedTileInteractorReferences = discardedRefs;
            MaxInteractorsInSingleTile = maxInSingleTile;
            AverageInteractorsPerActiveTile = activeCount > 0 ? (totalRefsInActive / (float)activeCount) : 0f;
            UniqueProcessedInteractorCount = uniqueProcessed;
            TotalTileReferences = runningOffset;

            _activeTileCount = activeCount;
            _activeContactTileCount = contactTiles;
            _activeRecoveryTileCount = recoveryTiles;
            _hasActiveTrailBounds = hasBounds;
            _activeTrailWorldBounds = tightBounds;

            if (activeCount == 0)
            {
                _hasActiveTrails = false;
                _secondsSinceLastStamp = 0f;
                return;
            }

            _hasActiveTrails = true;
            if (contactTiles > 0) _secondsSinceLastStamp = 0f;
            else _secondsSinceLastStamp += stepDt;

            if (validInterCount > 0)
                _interactorsBuffer.SetData(_gpuInteractorsStaging, 0, 0, validInterCount);
            _activeTileIndicesBuffer.SetData(_activeTileIndicesStaging, 0, 0, activeCount);
            _tileSpansBuffer.SetData(_tileSpansStaging, 0, 0, TotalTileCount);
            if (runningOffset > 0)
                _tileInteractorIndicesBuffer.SetData(_tileInteractorIndicesStaging, 0, 0, runningOffset);

            _computeShader.SetTexture(_stepTilesKernel, _currTrailMapId, activeRt);
            _computeShader.SetTexture(_stepTilesKernel, _terrainHeightmapId, _terrainHeightTex != null ? (Texture)_terrainHeightTex : Texture2D.blackTexture);
            _computeShader.SetBuffer(_stepTilesKernel, _interactorsBufferId, _interactorsBuffer);
            _computeShader.SetBuffer(_stepTilesKernel, _activeTileIndicesId, _activeTileIndicesBuffer);
            _computeShader.SetBuffer(_stepTilesKernel, _tileInteractorSpansId, _tileSpansBuffer);
            _computeShader.SetBuffer(_stepTilesKernel, _tileInteractorIndicesId, _tileInteractorIndicesBuffer);
            _computeShader.SetInts(_resolutionId, _resolution, _resolution);
            _computeShader.SetInt(_tileGridSizeId, TileGridSize);
            _computeShader.SetInt(_tileSizeTexelsId, _tileSizeTexels);
            _computeShader.SetInt(_activeTileCountId, activeCount);
            _computeShader.SetVector(_mapWorldParamsId, new Vector4(_worldOriginXZ.x, _worldOriginXZ.y, _worldSizeMeters, _texelWorldSize));
            _computeShader.SetVector(_simParamsId, new Vector4(stepDt, _maxTrailMagnitude, _trampleAccumRate, _maxExpirySeconds));
            _computeShader.SetVector(_terrainHeightParamsId, _terrainHeightParams);
            _computeShader.SetVector(_terrainYParamsId, _terrainHeightTex != null ? _terrainYParams : new Vector4(0f, 1f, 1.2f, 0f));

            _computeShader.Dispatch(_stepTilesKernel, tileGroups, tileGroups, activeCount);
            _stepCount++;
            _lastStepDispatched = true;
        }

        // 3. Atualiza histórico independente deste mapa e remove interatores que saíram da seleção
        if (_lastStepDispatched && selectedInteractors != null)
        {
            int lim = Mathf.Min(clampedInterCount, selectedInteractors.Length);
            for (int k = 0; k < lim; k++)
            {
                if (selectedInteractors[k] != null)
                {
                    Vector4 c = posRadius[k];
                    Vector3 currPos = new Vector3(c.x, c.y, c.z);
                    _perMapHistory[selectedInteractors[k].GetInstanceID()] = new TrailHistoryEntry
                    {
                        LastPos = currPos,
                        LastSeenGeneration = currGen
                    };
                    selectedInteractors[k].CommitTrailSimulatedPosition(currPos);
                }
            }

            // Pruning sem alocação de objetos que saíram da seleção (evita rastros retroativos ao retornarem)
            _staleHistoryKeysScratch.Clear();
            foreach (var kv in _perMapHistory)
            {
                if (kv.Value.LastSeenGeneration != currGen)
                    _staleHistoryKeysScratch.Add(kv.Key);
            }
            for (int i = 0; i < _staleHistoryKeysScratch.Count; i++)
                _perMapHistory.Remove(_staleHistoryKeysScratch[i]);
        }
    }

    public static Vector2 EvaluateElasticRecoveryCpu(
        Vector4 trailSample,
        float recoveryTimeSeconds,
        float elasticity,
        float damping,
        float trampleRetention,
        out float effectiveTrample)
    {
        Vector2 peakBend = new Vector2(trailSample.x, trailSample.y);
        float peakMag = peakBend.magnitude;
        float trample = Mathf.Clamp01(trailSample.z);
        float elapsed = Mathf.Max(0f, trailSample.w);
        effectiveTrample = 0f;

        if (peakMag <= 1e-4f && trample <= 1e-4f)
            return Vector2.zero;

        float recTime = Mathf.Max(0.25f, recoveryTimeSeconds);
        float elast = Mathf.Clamp01(elasticity);
        float damp = Mathf.Clamp(damping, 0.1f, 1.0f);
        float trampleRet = Mathf.Clamp(trampleRetention, 0f, 0.85f);

        float effRecTime = recTime * (1f + trample * trampleRet * 2.0f);
        float u = elapsed / effRecTime;

        float decayRate = Mathf.Lerp(2.2f, 4.2f, damp);
        float env = Mathf.Exp(-u * decayRate);

        float underdamped = (1f - damp) * elast;
        float omega = Mathf.Lerp(2.5f, 8.5f, elast);
        float osc = Mathf.Cos(omega * u * underdamped * 2.0f) + underdamped * 0.45f * Mathf.Sin(omega * u);
        float elasticFactor = env * Mathf.Lerp(1f, osc, Mathf.Clamp01(underdamped * 1.4f));

        float trampleEnv = Mathf.Exp(-elapsed / Mathf.Max(0.5f, effRecTime * 2.5f));
        float trampleResidual = trample * trampleRet * trampleEnv;
        effectiveTrample = trampleResidual;

        float totalFactor = elasticFactor + trampleResidual * (1f - Mathf.Clamp01(env));
        if (Mathf.Abs(totalFactor) < 0.002f)
            return Vector2.zero;

        return peakBend * totalFactor;
    }

    public Color ReadTrailPixelForTesting(Vector3 worldPos)
    {
        RenderTexture src = CurrentTrailTexture;
        if (!_isInitialized || src == null)
            return Color.clear;

        float u = (worldPos.x - _worldOriginXZ.x) / Mathf.Max(1f, _worldSizeMeters);
        float v = (worldPos.z - _worldOriginXZ.y) / Mathf.Max(1f, _worldSizeMeters);
        if (u < 0f || u >= 1f || v < 0f || v >= 1f)
            return Color.clear;

        int px = Mathf.Clamp(Mathf.FloorToInt(u * _resolution), 0, _resolution - 1);
        int py = Mathf.Clamp(Mathf.FloorToInt(v * _resolution), 0, _resolution - 1);

        RenderTexture prevActive = RenderTexture.active;
        Texture2D readTex = new Texture2D(1, 1, GraphicsFormat.R16G16B16A16_SFloat, TextureCreationFlags.None);
        try
        {
            RenderTexture.active = src;
            readTex.ReadPixels(new Rect(px, py, 1, 1), 0, 0, false);
            readTex.Apply(false, false);
            return readTex.GetPixel(0, 0);
        }
        finally
        {
            RenderTexture.active = prevActive;
            UnityEngine.Object.DestroyImmediate(readTex);
        }
    }

    public void Dispose()
    {
        if (_rtA != null)
        {
            _rtA.Release();
            UnityEngine.Object.DestroyImmediate(_rtA);
            _rtA = null;
        }
        if (_rtB != null)
        {
            _rtB.Release();
            UnityEngine.Object.DestroyImmediate(_rtB);
            _rtB = null;
        }
        _interactorsBuffer?.Dispose(); _interactorsBuffer = null;
        _activeTileIndicesBuffer?.Dispose(); _activeTileIndicesBuffer = null;
        _tileSpansBuffer?.Dispose(); _tileSpansBuffer = null;
        _tileInteractorIndicesBuffer?.Dispose(); _tileInteractorIndicesBuffer = null;
        ReleaseHeightmapTexture();
        _worldTileExpiries.Clear();
        _perMapHistory.Clear();
        Array.Clear(_activeTileBitmask, 0, 8);
        _cachedTerrain = null;
        _cachedTerrainData = null;
        _cachedHeightmapVersion = 0u;
        _heightmapDirty = false;
        _isInitialized = false;
        _hasActiveTrails = false;
        _hasActiveTrailBounds = false;
        _hasOrigin = false;
        _lastStepDispatched = false;
        _lastStepHadInteractors = false;
        _activeTileCount = 0;
        _activeContactTileCount = 0;
        _activeRecoveryTileCount = 0;
    }
}
