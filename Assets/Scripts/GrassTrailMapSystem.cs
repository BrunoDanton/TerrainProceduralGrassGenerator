using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// Sistema de mapa de interação dinâmica na GPU para rastros temporários e recuperação elástica (Sprint 12).
/// Mantém um ping-pong RenderTexture R16G16B16A16_SFloat em coordenadas mundiais com scroll exato por texel
/// (preserva rastros mesmo quando chunks de grama são descarregados/recarregados), 0 B de alocação GC por frame,
/// e fornece função de referência CPU idêntica ao shader HLSL para validação automatizada.
/// </summary>
public sealed class GrassTrailMapSystem : IDisposable
{
    public const int DefaultResolution = 512;
    public const float DefaultWorldSizeMeters = 128f;
    public const float DefaultMaxTrailMagnitude = 1.25f;
    public const float DefaultTrampleAccumRate = 0.65f;
    public const float FixedSimulationStepSeconds = 1f / 60f;

    private static readonly int _prevTrailMapId = Shader.PropertyToID("_PrevTrailMap");
    private static readonly int _currTrailMapId = Shader.PropertyToID("_CurrTrailMap");
    private static readonly int _terrainHeightmapId = Shader.PropertyToID("_TerrainHeightmap");
    private static readonly int _resolutionId = Shader.PropertyToID("_Resolution");
    private static readonly int _scrollTexelsId = Shader.PropertyToID("_ScrollTexels");
    private static readonly int _mapWorldParamsId = Shader.PropertyToID("_MapWorldParams");
    private static readonly int _simParamsId = Shader.PropertyToID("_SimParams");
    private static readonly int _terrainHeightParamsId = Shader.PropertyToID("_TerrainHeightParams");
    private static readonly int _terrainYParamsId = Shader.PropertyToID("_TerrainYParams");
    private static readonly int _interactorCountId = Shader.PropertyToID("_InteractorCount");
    private static readonly int _interactorPosRadiusId = Shader.PropertyToID("_InteractorPosRadius");
    private static readonly int _interactorVelStrengthId = Shader.PropertyToID("_InteractorVelStrength");
    private static readonly int _interactorShapeParamsId = Shader.PropertyToID("_InteractorShapeParams");
    private static readonly int _interactorPrevPosId = Shader.PropertyToID("_InteractorPrevPos");

    private ComputeShader _computeShader;
    private int _clearKernel = -1;
    private int _stepKernel = -1;

    private RenderTexture _rtA;
    private RenderTexture _rtB;
    private bool _readFromA = true;
    private bool _isInitialized;
    private bool _hasOrigin;

    private int _resolution = DefaultResolution;
    private float _worldSizeMeters = DefaultWorldSizeMeters;
    private float _texelWorldSize = DefaultWorldSizeMeters / DefaultResolution;
    private Vector2Int _originTexel;
    private Vector2 _worldOriginXZ;

    private float _maxTrailMagnitude = DefaultMaxTrailMagnitude;
    private float _trampleAccumRate = DefaultTrampleAccumRate;
    private float _maxExpirySeconds = 30f;

    // Rastreamento leve de atividade para zero overhead GPU quando não há rastros ativos
    private bool _hasActiveTrails;
    private float _secondsSinceLastStamp;
    private Bounds _activeTrailWorldBounds;
    private bool _hasActiveTrailBounds;
    private int _stepCount;
    private bool _lastStepDispatched;
    private bool _lastStepHadInteractors;
    private float _fixedStepAccumulator;

    private Texture2D _terrainHeightTex;
    private Terrain _cachedTerrain;
    private TerrainData _cachedTerrainData;
    private uint _cachedHeightmapVersion;
    private bool _heightmapDirty;
    private Vector4 _terrainHeightParams;
    private Vector4 _terrainYParams;
    private readonly Vector4[] _zeroPrevPosBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];
    private readonly Vector4[] _substepPosRadiusBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];
    private readonly Vector4[] _substepPrevPosBuffer = new Vector4[GrassInteractionManager.MaxGpuInteractors];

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
    public float ActiveTrailAreaM2 => _hasActiveTrailBounds ? (_activeTrailWorldBounds.size.x * _activeTrailWorldBounds.size.z) : 0f;
    public float SecondsSinceLastStamp => _secondsSinceLastStamp;
    public int StepCount => _stepCount;
    public long EstimatedGpuMemoryBytes => _isInitialized ? (long)_resolution * _resolution * 8L * 2L : 0L;

    /// <summary>
    /// Sinaliza que o relevo do terreno foi editado para reconstrução do heightmap no próximo passo de simulação.
    /// </summary>
    public void InvalidateTerrainHeightmap()
    {
        _heightmapDirty = true;
    }

    /// <summary>
    /// Vincula o heightmap do terreno para cálculo de contato vertical 3D exato (impede rastros de objetos suspensos).
    /// Atualiza automaticamente quando TerrainData muda, heightmapVersion avança ou InvalidateTerrainHeightmap() é chamado.
    /// </summary>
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

    /// <summary>
    /// Retorna o vetor _GrassTrailMapParams = (originX, originZ, invWorldSize, trailStrengthOrZero).
    /// </summary>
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

    public bool Initialize(
        int resolution = DefaultResolution,
        float worldSizeMeters = DefaultWorldSizeMeters,
        float maxTrailMagnitude = DefaultMaxTrailMagnitude,
        float trampleAccumRate = DefaultTrampleAccumRate,
        float maxSpeciesRecoveryTime = 14f)
    {
        int clampedRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, resolution)), 64, 1024);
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
        _stepKernel = _computeShader.FindKernel("StepTrailMap");

        _resolution = clampedRes;
        _worldSizeMeters = clampedWorld;
        _texelWorldSize = _worldSizeMeters / _resolution;

        _rtA = CreateTrailRenderTexture(_resolution, "GrassTrailMap_A");
        _rtB = CreateTrailRenderTexture(_resolution, "GrassTrailMap_B");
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

        _hasActiveTrails = false;
        _hasActiveTrailBounds = false;
        _secondsSinceLastStamp = 0f;
        _fixedStepAccumulator = 0f;
        _activeTrailWorldBounds = default;
    }

    /// <summary>
    /// Avança a simulação de rastros em 1 passo (0 B de alocação GC).
    /// Se dt <= 0 (pausa) ou não há interatores ativos nem rastros em recuperação, não despacha trabalho na GPU.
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

        // Simulação pausada (dt <= 0): 0 alterações e 0 trabalho GPU!
        if (dt <= 1e-6f)
            return;

        float safeDt = Mathf.Clamp(dt, 0f, 0.5f);
        int clampedInterCount = (posRadius != null && velStrength != null && shapeParams != null)
            ? Mathf.Clamp(interactorCount, 0, GrassInteractionManager.MaxGpuInteractors)
            : 0;

        // Verifica se algum interator efetivamente tem força e raio > 0
        bool anyActiveInteractor = false;
        for (int i = 0; i < clampedInterCount; i++)
        {
            if (posRadius[i].w > 0.0001f && velStrength[i].w > 0.0001f)
            {
                anyActiveInteractor = true;
                float r = posRadius[i].w;
                if (shapeParams[i].x >= 1.5f)
                    r += Mathf.Max(shapeParams[i].y, shapeParams[i].w);
                else if (shapeParams[i].x > 0.5f)
                    r += shapeParams[i].y;

                Vector3 c = new Vector3(posRadius[i].x, posRadius[i].y, posRadius[i].z);
                Bounds ib = new Bounds(c, new Vector3(r * 2f + 2f, 2000f, r * 2f + 2f));
                if (!_hasActiveTrailBounds)
                {
                    _activeTrailWorldBounds = ib;
                    _hasActiveTrailBounds = true;
                }
                else
                {
                    _activeTrailWorldBounds.Encapsulate(ib);
                }
            }
        }

        _lastStepHadInteractors = anyActiveInteractor;
        // Nenhum interator ativo e nenhum rastro em recuperação: 0 custo GPU!
        if (!anyActiveInteractor && !_hasActiveTrails)
            return;

        // Acumulador de passo fixo (60 Hz): elimina drift de quantização FP16 entre 30 e 240 FPS
        // e evita despachos redundantes em taxas altas (120/144/240 FPS).
        _fixedStepAccumulator += safeDt;
        const float eps = 1e-5f;
        if (_fixedStepAccumulator + eps < FixedSimulationStepSeconds)
            return;

        int substeps = Mathf.FloorToInt((_fixedStepAccumulator + eps) / FixedSimulationStepSeconds);
        float stepDt;
        if (substeps > 4)
        {
            // Passos largos (ex.: testes acelerados com dt=0.3..0.5s): executa em 1 passo contínuo
            stepDt = _fixedStepAccumulator;
            substeps = 1;
        }
        else
        {
            // Consome exatamente todo o tempo acumulado em subpassos >= 16.67ms (elimina drift FP16 E
            // mantém correspondência exata tempo-espaço em taxas não-múltiplas como 90/144/165 Hz e VRR!)
            stepDt = _fixedStepAccumulator / substeps;
        }
        _fixedStepAccumulator = 0f;

        for (int sub = 0; sub < substeps; sub++)
        {
            if (anyActiveInteractor)
            {
                _hasActiveTrails = true;
                _secondsSinceLastStamp = 0f;
            }
            else if (_hasActiveTrails)
            {
                _secondsSinceLastStamp += stepDt;
                if (_secondsSinceLastStamp >= _maxExpirySeconds)
                {
                    ClearTrails();
                    return;
                }
            }

            // Calcula origem da janela com snap exato a texel para evitar reamostragem/blur ao mover a câmera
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

            RenderTexture prevRt = _readFromA ? _rtA : _rtB;
            RenderTexture currRt = _readFromA ? _rtB : _rtA;

            _computeShader.SetTexture(_stepKernel, _prevTrailMapId, prevRt);
            _computeShader.SetTexture(_stepKernel, _currTrailMapId, currRt);
            _computeShader.SetTexture(_stepKernel, _terrainHeightmapId, _terrainHeightTex != null ? (Texture)_terrainHeightTex : Texture2D.blackTexture);
            _computeShader.SetInts(_resolutionId, _resolution, _resolution);
            _computeShader.SetInts(_scrollTexelsId, scrollTexels.x, scrollTexels.y);
            _computeShader.SetVector(_mapWorldParamsId, new Vector4(_worldOriginXZ.x, _worldOriginXZ.y, _worldSizeMeters, _texelWorldSize));
            _computeShader.SetVector(_simParamsId, new Vector4(stepDt, _maxTrailMagnitude, _trampleAccumRate, _maxExpirySeconds));
            _computeShader.SetVector(_terrainHeightParamsId, _terrainHeightParams);
            _computeShader.SetVector(_terrainYParamsId, _terrainHeightTex != null ? _terrainYParams : new Vector4(0f, 1f, 1.2f, 0f));
            _computeShader.SetInt(_interactorCountId, clampedInterCount);
            if (clampedInterCount > 0)
            {
                if (substeps > 1 && prevPos != null)
                {
                    // Interpola a trajetória entre os subpassos de 60 Hz (ex.: 30 FPS -> 2 subpassos) para continuidade e equivalência exatas
                    float t0 = sub / (float)substeps;
                    float t1 = (sub + 1) / (float)substeps;
                    for (int k = 0; k < clampedInterCount; k++)
                    {
                        Vector4 curr = posRadius[k];
                        Vector4 prev = prevPos[k];
                        if (prev.w > 0.5f)
                        {
                            Vector3 p0 = new Vector3(prev.x, prev.y, prev.z);
                            Vector3 p1 = new Vector3(curr.x, curr.y, curr.z);
                            if ((p1 - p0).sqrMagnitude <= 225f)
                            {
                                Vector3 s0 = Vector3.Lerp(p0, p1, t0);
                                Vector3 s1 = Vector3.Lerp(p0, p1, t1);
                                _substepPrevPosBuffer[k] = new Vector4(s0.x, s0.y, s0.z, 1f);
                                _substepPosRadiusBuffer[k] = new Vector4(s1.x, s1.y, s1.z, curr.w);
                                continue;
                            }
                        }
                        _substepPrevPosBuffer[k] = sub == 0 ? prev : Vector4.zero;
                        _substepPosRadiusBuffer[k] = curr;
                    }
                    _computeShader.SetVectorArray(_interactorPosRadiusId, _substepPosRadiusBuffer);
                    _computeShader.SetVectorArray(_interactorPrevPosId, _substepPrevPosBuffer);
                }
                else
                {
                    _computeShader.SetVectorArray(_interactorPosRadiusId, posRadius);
                    _computeShader.SetVectorArray(_interactorPrevPosId, prevPos != null ? prevPos : _zeroPrevPosBuffer);
                }
                _computeShader.SetVectorArray(_interactorVelStrengthId, velStrength);
                _computeShader.SetVectorArray(_interactorShapeParamsId, shapeParams);
            }

            int groups = Mathf.CeilToInt(_resolution / 8f);
            _computeShader.Dispatch(_stepKernel, groups, groups, 1);

            _readFromA = !_readFromA;
            _stepCount++;
            _lastStepDispatched = true;
        }

        // Atualiza o histórico de posição dos interatores SOMENTE quando um passo efetivo de simulação foi despachado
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
    }
}
