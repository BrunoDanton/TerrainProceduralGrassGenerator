using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// Sistema de mapa de interação dinâmica na GPU com particionamento espacial em tiles (Sprint 12 + Sprint 13).
/// - Ping-pong RenderTexture R16G16B16A16_SFloat em coordenadas mundiais com scroll exato por texel.
/// - Grade de 16×16 (256) tiles com expiração individual e lista compacta de interatores por tile.
/// - Suporta até 128 interatores simultâneos via GraphicsBuffer reutilizado (0 B de alocação GC por frame).
/// - Despacha Compute Shader exclusivamente nos tiles afetados ou em recuperação (in-place quando sem scroll).
/// - Fornece consulta espacial O(1) por tile (IntersectsAnyActiveTile) para o renderizador indireto.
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
    public const int MaxInteractorsPerTile = 16;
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
    private readonly float[] _tileExpiryRemaining = new float[TotalTileCount];
    private readonly float[] _tileExpiryScratch = new float[TotalTileCount];
    private readonly uint[] _activeTileIndicesStaging = new uint[TotalTileCount];
    private readonly TileSpanGpu[] _tileSpansStaging = new TileSpanGpu[TotalTileCount];
    private readonly uint[] _tileInteractorIndicesStaging = new uint[TotalTileCount * MaxInteractorsPerTile];
    private readonly int[] _tileTempCounts = new int[TotalTileCount];
    private readonly Vector4[] _zeroPrevPosBuffer = new Vector4[MaxComputeInteractors];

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
    public float ActiveTrailAreaM2 => _activeTileCount * _tileWorldSize * _tileWorldSize;
    public float SecondsSinceLastStamp => _secondsSinceLastStamp;
    public int StepCount => _stepCount;
    public long EstimatedTrailMapTexturesBytes => _isInitialized ? (long)_resolution * _resolution * 8L * 2L : 0L;
    public long EstimatedGpuBuffersBytes =>
        _isInitialized
            ? (long)MaxComputeInteractors * GpuInteractorData.StrideBytes +
              (long)TotalTileCount * (4L + TileSpanGpu.StrideBytes) +
              (long)(TotalTileCount * MaxInteractorsPerTile) * 4L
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
        _tileInteractorIndicesBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalTileCount * MaxInteractorsPerTile, sizeof(uint));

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

        Array.Clear(_tileExpiryRemaining, 0, TotalTileCount);
        _hasActiveTrails = false;
        _hasActiveTrailBounds = false;
        _secondsSinceLastStamp = 0f;
        _fixedStepAccumulator = 0f;
        _activeTrailWorldBounds = default;
        _activeTileCount = 0;
        _activeContactTileCount = 0;
        _activeRecoveryTileCount = 0;
    }

    /// <summary>
    /// Consulta espacial O(1) por grade de tiles: retorna true somente se a caixa do chunk intersectar
    /// ao menos um tile com rastro ativo ou em recuperação (substitui bounding box única acumulada).
    /// </summary>
    public bool IntersectsAnyActiveTile(in Bounds worldBounds)
    {
        if (!_isInitialized || !_hasActiveTrails || _activeTileCount <= 0)
            return false;

        float invTile = 1f / Mathf.Max(0.01f, _tileWorldSize);
        int minTX = Mathf.FloorToInt((worldBounds.min.x - _worldOriginXZ.x) * invTile);
        int maxTX = Mathf.FloorToInt((worldBounds.max.x - _worldOriginXZ.x) * invTile);
        int minTZ = Mathf.FloorToInt((worldBounds.min.z - _worldOriginXZ.y) * invTile);
        int maxTZ = Mathf.FloorToInt((worldBounds.max.z - _worldOriginXZ.y) * invTile);

        if (maxTX < 0 || minTX >= TileGridSize || maxTZ < 0 || minTZ >= TileGridSize)
            return false;

        minTX = Mathf.Max(0, minTX);
        maxTX = Mathf.Min(TileGridSize - 1, maxTX);
        minTZ = Mathf.Max(0, minTZ);
        maxTZ = Mathf.Min(TileGridSize - 1, maxTZ);

        for (int tz = minTZ; tz <= maxTZ; tz++)
        {
            int row = tz * TileGridSize;
            for (int tx = minTX; tx <= maxTX; tx++)
            {
                if (_tileExpiryRemaining[row + tx] > 0f)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Avança a simulação particionada em tiles (0 B GC/frame, suporta até 128 interatores simultâneos).
    /// </summary>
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
            return;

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

        // 1. Atualiza origem da janela com snap exato a texel e faz scroll se necessário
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
            ScrollTileExpiries(scrollTexels);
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

        RenderTexture activeRt = _readFromA ? _rtA : _rtB;
        int tileGroups = Mathf.Max(1, _tileSizeTexels / 8);

        for (int sub = 0; sub < substeps; sub++)
        {
            // Decrementa expiração por tile
            for (int t = 0; t < TotalTileCount; t++)
            {
                if (_tileExpiryRemaining[t] > 0f)
                    _tileExpiryRemaining[t] = Mathf.Max(0f, _tileExpiryRemaining[t] - stepDt);
                _tileTempCounts[t] = 0;
            }

            // Preenche staging GPU de interatores (com interpolação de subpassos) e distribui pelos tiles intersectados
            float t0 = sub / (float)substeps;
            float t1 = (sub + 1) / (float)substeps;
            float invTileWorld = 1f / Mathf.Max(0.01f, _tileWorldSize);
            int validInterCount = 0;

            for (int k = 0; k < clampedInterCount; k++)
            {
                Vector4 curr = posRadius[k];
                Vector4 vel = velStrength[k];
                if (curr.w <= 0.0001f || vel.w <= 0.0001f)
                    continue;

                Vector4 shp = shapeParams[k];
                Vector4 prv = prevPos != null && k < prevPos.Length ? prevPos[k] : Vector4.zero;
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

                // Calcula AABB XZ do interator (incluindo sweep se ativo) para atribuir apenas aos tiles afetados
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

                int minTX = Mathf.Clamp(Mathf.FloorToInt((minX - _worldOriginXZ.x) * invTileWorld), 0, TileGridSize - 1);
                int maxTX = Mathf.Clamp(Mathf.FloorToInt((maxX - _worldOriginXZ.x) * invTileWorld), 0, TileGridSize - 1);
                int minTZ = Mathf.Clamp(Mathf.FloorToInt((minZ - _worldOriginXZ.y) * invTileWorld), 0, TileGridSize - 1);
                int maxTZ = Mathf.Clamp(Mathf.FloorToInt((maxZ - _worldOriginXZ.y) * invTileWorld), 0, TileGridSize - 1);

                // Verifica se o interator realmente sobrepõe a janela
                if (maxX < _worldOriginXZ.x || minX > _worldOriginXZ.x + _worldSizeMeters ||
                    maxZ < _worldOriginXZ.y || minZ > _worldOriginXZ.y + _worldSizeMeters)
                    continue;

                for (int tz = minTZ; tz <= maxTZ; tz++)
                {
                    int row = tz * TileGridSize;
                    for (int tx = minTX; tx <= maxTX; tx++)
                    {
                        int tIdx = row + tx;
                        int cnt = _tileTempCounts[tIdx];
                        if (cnt < MaxInteractorsPerTile)
                        {
                            _tileInteractorIndicesStaging[tIdx * MaxInteractorsPerTile + cnt] = (uint)gpuIdx;
                            _tileTempCounts[tIdx] = cnt + 1;
                        }
                        _tileExpiryRemaining[tIdx] = _maxExpirySeconds;
                    }
                }
            }

            // Compacta lista de tiles ativos (tiles com interatores OU em recuperação) e calcula bounds exatos
            int activeCount = 0;
            int contactTiles = 0;
            int recoveryTiles = 0;
            bool hasBounds = false;
            Bounds tightBounds = default;

            for (int t = 0; t < TotalTileCount; t++)
            {
                int ic = _tileTempCounts[t];
                _tileSpansStaging[t] = new TileSpanGpu
                {
                    StartOffset = (uint)(t * MaxInteractorsPerTile),
                    Count = (uint)ic
                };

                if (ic > 0 || _tileExpiryRemaining[t] > 0f)
                {
                    _activeTileIndicesStaging[activeCount++] = (uint)t;
                    if (ic > 0) contactTiles++;
                    else recoveryTiles++;

                    int tx = t % TileGridSize;
                    int tz = t / TileGridSize;
                    Vector3 bCenter = new Vector3(
                        _worldOriginXZ.x + (tx + 0.5f) * _tileWorldSize,
                        0f,
                        _worldOriginXZ.y + (tz + 0.5f) * _tileWorldSize);
                    Bounds tb = new Bounds(bCenter, new Vector3(_tileWorldSize, 2000f, _tileWorldSize));
                    if (!hasBounds) { tightBounds = tb; hasBounds = true; }
                    else tightBounds.Encapsulate(tb);
                }
            }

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
            _tileInteractorIndicesBuffer.SetData(_tileInteractorIndicesStaging, 0, 0, TotalTileCount * MaxInteractorsPerTile);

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

        if (_lastStepDispatched && selectedInteractors != null && clampedInterCount > 0)
        {
            int lim = Mathf.Min(clampedInterCount, selectedInteractors.Length);
            for (int k = 0; k < lim; k++)
            {
                if (selectedInteractors[k] != null)
                {
                    Vector4 c = posRadius[k];
                    selectedInteractors[k].CommitTrailSimulatedPosition(new Vector3(c.x, c.y, c.z));
                }
            }
        }
    }

    private void ScrollTileExpiries(Vector2Int scrollTexels)
    {
        float fShiftX = scrollTexels.x / (float)Mathf.Max(1, _tileSizeTexels);
        float fShiftZ = scrollTexels.y / (float)Mathf.Max(1, _tileSizeTexels);
        int minDX = Mathf.FloorToInt(fShiftX);
        int maxDX = Mathf.CeilToInt(fShiftX);
        int minDZ = Mathf.FloorToInt(fShiftZ);
        int maxDZ = Mathf.CeilToInt(fShiftZ);

        Array.Clear(_tileExpiryScratch, 0, TotalTileCount);
        for (int tz = 0; tz < TileGridSize; tz++)
        {
            for (int tx = 0; tx < TileGridSize; tx++)
            {
                float maxExp = 0f;
                for (int dz = minDZ; dz <= maxDZ; dz++)
                {
                    int sz = tz + dz;
                    if (sz < 0 || sz >= TileGridSize) continue;
                    for (int dx = minDX; dx <= maxDX; dx++)
                    {
                        int sx = tx + dx;
                        if (sx < 0 || sx >= TileGridSize) continue;
                        float e = _tileExpiryRemaining[sz * TileGridSize + sx];
                        if (e > maxExp) maxExp = e;
                    }
                }
                _tileExpiryScratch[tz * TileGridSize + tx] = maxExp;
            }
        }
        Array.Copy(_tileExpiryScratch, _tileExpiryRemaining, TotalTileCount);
    }

    /// <summary>
    /// Referência matemática na CPU idêntica ao shader HLSL (GrassIndirectURP.shader):
    /// avalia a recuperação elástica amortecida + retenção de amassamento por espécie.
    /// </summary>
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

    /// <summary>
    /// Lê um texel específico do mapa GPU (uso exclusivo em testes automatizados e diagnóstico).
    /// </summary>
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
