using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// Parâmetros imutáveis da distribuição determinística de grama (modo individual legado ou por tufos).
/// </summary>
public struct GrassDistributionSettings
{
    public int ChunkSize;
    public int GrassDensity;
    public float TargetBladesPerSquareMeter;
    public GrassDistributionMode DistributionMode;
    public GrassDistributionVersion DistributionVersion;
    public float LeafDispersion;
    public float MinTextureWeight;
    public float PerlinNoiseScale;
    public float ClumpingScale;
    public GrassNoiseSpaceMode NoiseSpaceMode;
    public float PerlinWorldScaleMeters;
    public float ClumpingWorldScaleMeters;
    public Texture2D DensityMap;
    public float MinimumAcceptableNoise;
    public float TerrainNormalBlend;
    public float MinScaleMultiplier;
    public float MaxScaleMultiplier;
    public bool HasTerrainColorMap;
    public int Seed;
}

/// <summary>
/// Registro de uma unidade amostrada (folha individual no modo legado ou pivô de tufo no modo Clumps).
/// Consumível tanto por GrassMeshBuilder quanto por GrassIndirectRenderer.
/// </summary>
public struct GrassBladeSample
{
    public Vector3 RootWorldPosition;
    public Vector3 TerrainNormal;
    public Quaternion FinalRotation;
    public float YawRadians;
    public float Scale;
    public float BladeRandom01;
    public float LodPriority01;
    public Color BaseColor;
    public int BladeTypeIndex;
    public int ClumpBladeCount;
    public float EffectiveClumpRadius;
    public int SourceCellX;
    public int SourceCellZ;
    public int SourceAttemptIndex;
}

/// <summary>
/// Descritor determinístico de uma folha local dentro de um tufo (compartilhado entre MeshBuilder e ReferenceMesh).
/// </summary>
public struct ClumpBladeLayout
{
    public Vector3 LocalRootOffset;
    public Quaternion LocalRotation;
    public float LocalScale;
    public float WidthScale;
    public float LocalRandom01;
    public bool IsRootFill;
    public float WindResponseScale;
}

/// <summary>
/// Amostrador determinístico de células, tufos e espécies desacoplado da representação geométrica.
/// Deriva todos os sorteios de (seed, cellX, cellZ, attempt, attributeId), garantindo independência
/// da ordem de geração, tamanho de lote/chunk, descarregamento de vizinhos e troca de LOD.
/// </summary>
public class GrassDistributionSampler
{
    private const uint AttrPlantRoll = 1u;
    private const uint AttrOffsetX = 2u;
    private const uint AttrOffsetZ = 3u;
    private const uint AttrYaw = 4u;
    private const uint AttrScale = 5u;
    private const uint AttrBladeRandom = 6u;
    private const uint AttrProfileRoll = 7u;
    private const uint AttrLodPriority = 8u;
    private const uint AttrClumpFraction = 9u;
    private const uint AttrFillAngle = 21u;
    private const uint AttrFillRadius = 22u;
    private const uint AttrFillScale = 23u;
    private const uint AttrFillTilt = 24u;
    private const uint AttrFillRandom = 25u;
    private const uint AttrFillWidth = 26u;

    private static readonly Comparison<GrassBladeSample> _lodPriorityComparison = CompareByLodPriority;
    private static readonly Comparison<GrassBladeSample> _speciesAndLodComparison = CompareBySpeciesAndLodPriority;
    private static readonly Comparison<GrassBladeSample> _cellAndAttemptComparison = CompareByCellAndAttempt;

    private const int HabitatCurveLutSize = 65;

    private struct CompiledHabitatRule
    {
        public bool Valid;
        public float BaseWeight;
        public bool HasLayerRules;
        public int[] LayerIndices;
        public float[] LayerWeights;
        public bool UseAltitude;
        public float MinAlt;
        public float MaxAlt;
        public float InvAltSpan;
        public bool HasNonConstantAltCurve;
        public float AltConstantValue;
        public float[] AltCurveLut;
        public bool UseSlope;
        public float CosMaxSlope;
        public float CosMinSlope;
        public float MinSlopeDeg;
        public float InvSlopeSpan;
        public bool HasNonConstantSlopeCurve;
        public float SlopeConstantValue;
        public float[] SlopeCurveLut;
    }

    private readonly TerrainDataProcessor _terrainProcessor;
    private readonly List<BladeType> _bladeTypes;
    private readonly GrassDistributionSettings _settings;
    private readonly uint _seedUInt;
    private readonly float _totalSpeciesWeight;
    private readonly float _weightedAverageBladesPerClump;
    private readonly bool _hasAnyHabitatRules;
    private readonly bool _anySpeciesUsesLayerRules;
    private readonly bool _anySpeciesNeedsSlopeAcos;
    private readonly CompiledHabitatRule[] _compiledHabitatRules;
    private readonly float[] _habitatWeightsScratch;
    private readonly float[] _alphamapWeightsScratch;
    private byte[] _densityMapR;
    private int _densityMapWidth;
    private int _densityMapHeight;
    private int _lastDensityRegionUpdatedTexels;

    public TerrainDataProcessor TerrainProcessor => _terrainProcessor;
    public GrassDistributionSettings Settings => _settings;
    public float WeightedAverageBladesPerClump => _weightedAverageBladesPerClump;
    public bool HasAnyHabitatRules => _hasAnyHabitatRules;
    public bool AnySpeciesNeedsSlopeAcos => _anySpeciesNeedsSlopeAcos;
    public int DensityMapCacheBytes => _densityMapR != null ? _densityMapR.Length : 0;
    public byte[] DensityMapR => _densityMapR;
    public int DensityMapWidth => _densityMapWidth;
    public int DensityMapHeight => _densityMapHeight;
    public int LastDensityRegionUpdatedTexels => _lastDensityRegionUpdatedTexels;
    public long TotalCandidatesEvaluated { get; private set; }
    public float BaseClumpsPerSquareMeter => _settings.DistributionMode == GrassDistributionMode.Clumps
        ? Mathf.Max(0f, _settings.TargetBladesPerSquareMeter) / _weightedAverageBladesPerClump
        : Mathf.Max(1, _settings.GrassDensity);

    public void ResetCandidateStats()
    {
        TotalCandidatesEvaluated = 0L;
    }

    public GrassDistributionSampler(
        TerrainDataProcessor terrainProcessor,
        List<GrassLayerConfig> grassLayersList,
        List<BladeType> bladeTypesList,
        GrassDistributionSettings settings)
    {
        _terrainProcessor = terrainProcessor;
        _bladeTypes = bladeTypesList;
        _settings = settings;
        _seedUInt = unchecked((uint)settings.Seed);

        if (_terrainProcessor != null)
        {
            _terrainProcessor.ConfigureAllowedLayers(grassLayersList);
        }

        float weightSum = 0f;
        float weightedBlades = 0f;
        bool anyHabitat = false;
        int alphamapLayerCount = _terrainProcessor != null ? _terrainProcessor.AlphamapLayers : 0;
        int speciesCount = _bladeTypes != null ? _bladeTypes.Count : 0;
        _compiledHabitatRules = new CompiledHabitatRule[speciesCount];
        bool anyLayerRules = false;
        bool anyNeedsSlopeAcos = false;

        if (_bladeTypes != null && speciesCount > 0)
        {
            for (int i = 0; i < speciesCount; i++)
            {
                BladeType bt = _bladeTypes[i];
                if (bt == null) continue;
                float w = Mathf.Max(0.05f, bt.SpeciesWeight);
                int bpc = _settings.DistributionMode == GrassDistributionMode.Clumps
                    ? bt.ClumpSettings.BladesPerClump
                    : 1;
                weightSum += w;
                weightedBlades += w * bpc;

                GrassSpeciesHabitatSettings hab = bt.HabitatSettings;
                if (hab.HasActiveRules)
                    anyHabitat = true;

                CompiledHabitatRule compiled = CompileHabitatRule(w, hab, alphamapLayerCount);
                _compiledHabitatRules[i] = compiled;
                if (compiled.HasLayerRules) anyLayerRules = true;
                if (compiled.UseSlope && compiled.HasNonConstantSlopeCurve) anyNeedsSlopeAcos = true;
            }
        }

        _totalSpeciesWeight = Mathf.Max(0.05f, weightSum);
        _weightedAverageBladesPerClump = Mathf.Max(1f, weightedBlades / _totalSpeciesWeight);
        _hasAnyHabitatRules = anyHabitat;
        _anySpeciesUsesLayerRules = anyLayerRules;
        _anySpeciesNeedsSlopeAcos = anyNeedsSlopeAcos;
        _habitatWeightsScratch = new float[Mathf.Max(1, speciesCount)];
        _alphamapWeightsScratch = new float[Mathf.Max(1, alphamapLayerCount)];
        RefreshDensityMapCache();
    }

    /// <summary>
    /// Atualiza integralmente o cache CPU de canal único (byte[], 1 byte/texel, reutilizável e compatível com NativeArray)
    /// da textura opcional de mapa de densidade (valor neutro 1 quando ausente).
    /// </summary>
    public void RefreshDensityMapCache()
    {
        Texture2D tex = _settings.DensityMap;
        if (tex == null)
        {
            _densityMapR = null;
            _densityMapWidth = 0;
            _densityMapHeight = 0;
            _lastDensityRegionUpdatedTexels = 0;
            return;
        }

        if (!tex.isReadable)
        {
            UnityEngine.Debug.LogWarning($"GrassDistributionSampler: Mapa de densidade '{tex.name}' não está marcado como Read/Write Enabled. Usando valor neutro 1,0.");
            _densityMapR = null;
            _densityMapWidth = 0;
            _densityMapHeight = 0;
            _lastDensityRegionUpdatedTexels = 0;
            return;
        }

        int w = tex.width;
        int h = tex.height;
        int total = w * h;
        if (_densityMapR == null || _densityMapR.Length != total)
        {
            _densityMapR = new byte[total];
        }

        _densityMapWidth = w;
        _densityMapHeight = h;
        CopyDensityMapRectZeroAlloc(tex, 0, w - 1, 0, h - 1);
        _lastDensityRegionUpdatedTexels = total;
    }

    /// <summary>
    /// Atualiza exclusivamente os texels afetados por worldBounds no cache de canal único (_densityMapR),
    /// reutilizando o buffer existente com zero alocação de GC via GetRawTextureData (RGBA32 / R8 / Alpha8 / RGB24).
    /// </summary>
    public int RefreshDensityMapRegion(Bounds worldBounds)
    {
        Texture2D tex = _settings.DensityMap;
        if (tex == null || !tex.isReadable || _terrainProcessor == null)
        {
            _lastDensityRegionUpdatedTexels = 0;
            return 0;
        }

        int w = tex.width;
        int h = tex.height;
        if (_densityMapR == null || _densityMapWidth != w || _densityMapHeight != h)
        {
            RefreshDensityMapCache();
            return _lastDensityRegionUpdatedTexels;
        }

        Vector2 minUV = _terrainProcessor.WorldToNormalized(worldBounds.min);
        Vector2 maxUV = _terrainProcessor.WorldToNormalized(worldBounds.max);

        int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(minUV.x, maxUV.x) * (w - 1)) - 1, 0, w - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(minUV.x, maxUV.x) * (w - 1)) + 1, x0, w - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(minUV.y, maxUV.y) * (h - 1)) - 1, 0, h - 1);
        int z1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(minUV.y, maxUV.y) * (h - 1)) + 1, z0, h - 1);

        CopyDensityMapRectZeroAlloc(tex, x0, x1, z0, z1);
        _lastDensityRegionUpdatedTexels = (x1 - x0 + 1) * (z1 - z0 + 1);
        return _lastDensityRegionUpdatedTexels;
    }

    private void CopyDensityMapRectZeroAlloc(Texture2D tex, int x0, int x1, int z0, int z1)
    {
        int w = _densityMapWidth;
        TextureFormat fmt = tex.format;

        if (fmt == TextureFormat.RGBA32)
        {
            NativeArray<Color32> raw = tex.GetRawTextureData<Color32>();
            for (int z = z0; z <= z1; z++)
            {
                int row = z * w;
                for (int x = x0; x <= x1; x++)
                    _densityMapR[row + x] = raw[row + x].r;
            }
            return;
        }

        if (fmt == TextureFormat.R8 || fmt == TextureFormat.Alpha8)
        {
            NativeArray<byte> raw = tex.GetRawTextureData<byte>();
            for (int z = z0; z <= z1; z++)
            {
                int row = z * w;
                for (int x = x0; x <= x1; x++)
                    _densityMapR[row + x] = raw[row + x];
            }
            return;
        }

        if (fmt == TextureFormat.RGB24)
        {
            NativeArray<byte> raw = tex.GetRawTextureData<byte>();
            for (int z = z0; z <= z1; z++)
            {
                int row = z * w;
                for (int x = x0; x <= x1; x++)
                    _densityMapR[row + x] = raw[(row + x) * 3];
            }
            return;
        }

        // Fallback seguro para formatos comprimidos ou ARGB32/BGRA32 sem copiar a textura inteira
        for (int z = z0; z <= z1; z++)
        {
            int row = z * w;
            for (int x = x0; x <= x1; x++)
                _densityMapR[row + x] = (byte)Mathf.RoundToInt(Mathf.Clamp01(tex.GetPixel(x, z).r) * 255f);
        }
    }

    /// <summary>
    /// Amostra o mapa de densidade opcional em UV normalizado [0..1] com interpolação bilinear no canal R.
    /// Retorna valor neutro 1,0 quando nenhum mapa de densidade está configurado.
    /// </summary>
    public float SampleDensityMaskNormalized(float normalizedX, float normalizedZ)
    {
        if (_densityMapR == null || _densityMapWidth <= 0 || _densityMapHeight <= 0)
            return 1f;

        float fx = Mathf.Clamp01(normalizedX) * (_densityMapWidth - 1);
        float fz = Mathf.Clamp01(normalizedZ) * (_densityMapHeight - 1);

        int x0 = Mathf.FloorToInt(fx);
        int z0 = Mathf.FloorToInt(fz);
        int x1 = Mathf.Min(x0 + 1, _densityMapWidth - 1);
        int z1 = Mathf.Min(z0 + 1, _densityMapHeight - 1);

        float tx = fx - x0;
        float tz = fz - z0;

        float c00 = _densityMapR[z0 * _densityMapWidth + x0] * (1f / 255f);
        float c10 = _densityMapR[z0 * _densityMapWidth + x1] * (1f / 255f);
        float c01 = _densityMapR[z1 * _densityMapWidth + x0] * (1f / 255f);
        float c11 = _densityMapR[z1 * _densityMapWidth + x1] * (1f / 255f);

        return Mathf.Lerp(Mathf.Lerp(c00, c10, tx), Mathf.Lerp(c01, c11, tx), tz);
    }

    public void GetChunkGridDimensions(int chunkSize, out int chunkCountX, out int chunkCountZ)
    {
        int safeChunkSize = Mathf.Max(1, chunkSize);
        chunkCountX = Mathf.CeilToInt((float)_terrainProcessor.TerrainWidth / safeChunkSize);
        chunkCountZ = Mathf.CeilToInt((float)_terrainProcessor.TerrainHeight / safeChunkSize);
    }

    public Bounds EstimateChunkWorldBounds(int chunkX, int chunkZ, int chunkSize, float maxBladeHeight, float extraMargin)
    {
        int safeChunkSize = Mathf.Max(1, chunkSize);
        int xStart = chunkX * safeChunkSize;
        int xEnd = Mathf.Min(xStart + safeChunkSize, _terrainProcessor.TerrainWidth);
        int zStart = chunkZ * safeChunkSize;
        int zEnd = Mathf.Min(zStart + safeChunkSize, _terrainProcessor.TerrainHeight);

        Vector3 terrainPos = _terrainProcessor.TerrainPosition;
        Vector3 terrainSize = _terrainProcessor.TerrainSize;
        float invW = _terrainProcessor.TerrainWidth > 0 ? terrainSize.x / _terrainProcessor.TerrainWidth : 1f;
        float invH = _terrainProcessor.TerrainHeight > 0 ? terrainSize.z / _terrainProcessor.TerrainHeight : 1f;

        float minX = terrainPos.x + xStart * invW;
        float maxX = terrainPos.x + xEnd * invW;
        float minZ = terrainPos.z + zStart * invH;
        float maxZ = terrainPos.z + zEnd * invH;

        float h0 = _terrainProcessor.GetSampledHeight(new Vector3(minX, 0f, minZ));
        float h1 = _terrainProcessor.GetSampledHeight(new Vector3(maxX, 0f, minZ));
        float h2 = _terrainProcessor.GetSampledHeight(new Vector3(minX, 0f, maxZ));
        float h3 = _terrainProcessor.GetSampledHeight(new Vector3(maxX, 0f, maxZ));
        float hc = _terrainProcessor.GetSampledHeight(new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f));

        float minY = Mathf.Min(Mathf.Min(Mathf.Min(h0, h1), Mathf.Min(h2, h3)), hc);
        float maxY = Mathf.Max(Mathf.Max(Mathf.Max(h0, h1), Mathf.Max(h2, h3)), hc);

        float maxClumpRadius = 0f;
        if (_settings.DistributionMode == GrassDistributionMode.Clumps && _bladeTypes != null)
        {
            for (int i = 0; i < _bladeTypes.Count; i++)
            {
                if (_bladeTypes[i] != null)
                    maxClumpRadius = Mathf.Max(maxClumpRadius, _bladeTypes[i].ClumpSettings.MaxLateralReach * _settings.MaxScaleMultiplier);
            }
        }

        float horizPad = Mathf.Max(0f, _settings.LeafDispersion) + maxClumpRadius + Mathf.Max(0f, extraMargin);
        float vertPad = Mathf.Max(0.5f, maxBladeHeight) + Mathf.Max(0f, extraMargin);

        Bounds b = new Bounds();
        b.SetMinMax(
            new Vector3(minX - horizPad, minY - extraMargin, minZ - horizPad),
            new Vector3(maxX + horizPad, maxY + vertPad, maxZ + horizPad)
        );
        return b;
    }

    public int SampleChunk(
        int chunkX,
        int chunkZ,
        int chunkSize,
        List<GrassBladeSample> outputBatch,
        out Bounds samplesWorldBounds)
    {
        int safeChunkSize = Mathf.Max(1, chunkSize);
        int xStart = chunkX * safeChunkSize;
        int xEnd = Mathf.Min(xStart + safeChunkSize, _terrainProcessor.TerrainWidth);
        int zStart = chunkZ * safeChunkSize;
        int zEnd = Mathf.Min(zStart + safeChunkSize, _terrainProcessor.TerrainHeight);

        return SampleCellRange(xStart, xEnd, zStart, zEnd, outputBatch, out samplesWorldBounds);
    }

    public int SampleCellRange(
        int xStart,
        int xEnd,
        int zStart,
        int zEnd,
        List<GrassBladeSample> outputBatch,
        out Bounds samplesWorldBounds)
    {
        outputBatch.Clear();
        samplesWorldBounds = default;

        bool hasAnySample = false;
        Vector3 minPos = Vector3.zero;
        Vector3 maxPos = Vector3.zero;

        AppendCellRange(xStart, xEnd, zStart, zEnd, outputBatch, ref hasAnySample, ref minPos, ref maxPos);

        if (hasAnySample)
        {
            samplesWorldBounds.SetMinMax(minPos, maxPos);
        }

        return outputBatch.Count;
    }

    /// <summary>
    /// Amostra diretamente a densidade residente em um chunk no caminho progressivo V2,
    /// gerando somente os índices de candidato em [floor(q*minMult + u), floor(q*maxMult + u))
    /// sem avaliar candidatos excedentes nem recortar uma população completa.
    /// </summary>
    public int SampleChunkProgressive(
        int chunkX,
        int chunkZ,
        int chunkSize,
        float minMultiplierInclusive,
        float maxMultiplierExclusive,
        List<GrassBladeSample> outputBatch,
        out Bounds samplesWorldBounds,
        out long candidatesEvaluated)
    {
        int safeChunkSize = Mathf.Max(1, chunkSize);
        int xStart = chunkX * safeChunkSize;
        int xEnd = Mathf.Min(xStart + safeChunkSize, _terrainProcessor.TerrainWidth);
        int zStart = chunkZ * safeChunkSize;
        int zEnd = Mathf.Min(zStart + safeChunkSize, _terrainProcessor.TerrainHeight);

        return SampleCellRangeProgressive(
            xStart, xEnd, zStart, zEnd,
            minMultiplierInclusive, maxMultiplierExclusive,
            outputBatch, out samplesWorldBounds, out candidatesEvaluated);
    }

    /// <summary>
    /// Amostra diretamente uma janela semiaberta [xStart, xEnd) × [zStart, zEnd) para a camada de densidade
    /// (minMultiplierInclusive, maxMultiplierExclusive].
    /// </summary>
    public int SampleCellRangeProgressive(
        int xStart,
        int xEnd,
        int zStart,
        int zEnd,
        float minMultiplierInclusive,
        float maxMultiplierExclusive,
        List<GrassBladeSample> outputBatch,
        out Bounds samplesWorldBounds,
        out long candidatesEvaluated)
    {
        outputBatch.Clear();
        samplesWorldBounds = default;
        candidatesEvaluated = 0L;

        bool hasAnySample = false;
        Vector3 minPos = Vector3.zero;
        Vector3 maxPos = Vector3.zero;

        AppendCellRangeProgressive(
            xStart, xEnd, zStart, zEnd,
            minMultiplierInclusive, maxMultiplierExclusive,
            outputBatch, ref hasAnySample, ref minPos, ref maxPos, ref candidatesEvaluated);

        if (hasAnySample)
        {
            samplesWorldBounds.SetMinMax(minPos, maxPos);
        }

        return outputBatch.Count;
    }

    /// <summary>
    /// Calcula a quantidade determinística de candidatos em uma célula para o multiplicador informado:
    /// floor(densidadeBaseDeTufos × áreaDaCélula × multiplicador + u), com um único u em [0, 1) por célula.
    /// </summary>
    public int ComputeProgressiveCandidateCountForCell(int x, int z, float cellAreaM2, float multiplier)
    {
        if (multiplier <= 0f)
            return 0;

        float baseRate = _settings.DistributionMode == GrassDistributionMode.Clumps
            ? Mathf.Max(0f, _settings.TargetBladesPerSquareMeter) * cellAreaM2 / _weightedAverageBladesPerClump
            : Mathf.Max(1, _settings.GrassDensity);

        float q = baseRate * Mathf.Clamp(multiplier, 0f, GrassLodBand.MaxResidentMultiplier);
        float u = DeterministicHash01(_seedUInt, x, z, 0, AttrClumpFraction);
        return Mathf.Max(0, Mathf.FloorToInt(q + u));
    }

    /// <summary>
    /// Amostra diretamente apenas os índices [startIdx, endIdx) determinados por (minMultiplierInclusive, maxMultiplierExclusive]
    /// em cada célula apta do intervalo semiaberto [xStart, xEnd) × [zStart, zEnd).
    /// Interrompe imediatamente em endIdx antes de qualquer consulta cara de altura/normal/cor para candidatos excedentes.
    /// A identidade de cada candidato depende exclusivamente de (seed, x, z, candidateIdx, atributo).
    /// </summary>
    public int AppendCellRangeProgressive(
        int xStart,
        int xEnd,
        int zStart,
        int zEnd,
        float minMultiplierInclusive,
        float maxMultiplierExclusive,
        List<GrassBladeSample> outputBatch,
        ref bool hasAnySample,
        ref Vector3 minPos,
        ref Vector3 maxPos,
        ref long candidatesEvaluated,
        bool computeFullRotation = true)
    {
        if (_terrainProcessor == null || _bladeTypes == null || _bladeTypes.Count == 0)
            return 0;

        float clampedMax = Mathf.Clamp(maxMultiplierExclusive, 0f, GrassLodBand.MaxResidentMultiplier);
        float clampedMin = Mathf.Clamp(minMultiplierInclusive, 0f, clampedMax);
        if (clampedMax <= clampedMin + 1e-6f)
            return 0;

        int terrainWidth = _terrainProcessor.TerrainWidth;
        int terrainHeight = _terrainProcessor.TerrainHeight;
        if (terrainWidth <= 0 || terrainHeight <= 0)
            return 0;

        int startCount = outputBatch.Count;
        xStart = Mathf.Clamp(xStart, 0, terrainWidth);
        xEnd = Mathf.Clamp(xEnd, xStart, terrainWidth);
        zStart = Mathf.Clamp(zStart, 0, terrainHeight);
        zEnd = Mathf.Clamp(zEnd, zStart, terrainHeight);

        Vector3 terrainPos = _terrainProcessor.TerrainPosition;
        Vector3 terrainSize = _terrainProcessor.TerrainSize;
        float invWidth = 1f / terrainWidth;
        float invHeight = 1f / terrainHeight;
        float cellStepX = Mathf.Max(0.0001f, terrainSize.x * invWidth);
        float cellStepZ = Mathf.Max(0.0001f, terrainSize.z * invHeight);
        float cellAreaM2 = cellStepX * cellStepZ;
        bool useWorldCellCoords = _settings.NoiseSpaceMode == GrassNoiseSpaceMode.WorldMeters;

        bool isClumpMode = _settings.DistributionMode == GrassDistributionMode.Clumps;
        float baseClumpsPerCell = isClumpMode
            ? Mathf.Max(0f, _settings.TargetBladesPerSquareMeter) * cellAreaM2 / _weightedAverageBladesPerClump
            : Mathf.Max(1, _settings.GrassDensity);

        float dispersion = Mathf.Max(0f, _settings.LeafDispersion);
        float minScale = _settings.MinScaleMultiplier;
        float maxScale = _settings.MaxScaleMultiplier;
        float normalBlend = _settings.TerrainNormalBlend;
        bool hasColorMap = _settings.HasTerrainColorMap;

        BladeType defaultBlade = _bladeTypes[0];
        float defaultPlantChance = Mathf.Clamp01(defaultBlade.DensityMultiplier / 5f);

        for (int x = xStart; x < xEnd; x++)
        {
            float normalizedX = (useWorldCellCoords ? (x + 0.5f) : x) * invWidth;
            float baseWorldX = terrainPos.x + normalizedX * terrainSize.x;
            int hashCellX = useWorldCellCoords ? Mathf.FloorToInt(baseWorldX / cellStepX) : x;

            for (int z = zStart; z < zEnd; z++)
            {
                float normalizedZ = (useWorldCellCoords ? (z + 0.5f) : z) * invHeight;
                float baseWorldZ = terrainPos.z + normalizedZ * terrainSize.z;

                if (!PassesNoiseFilter(normalizedX, normalizedZ, baseWorldX, baseWorldZ))
                    continue;

                if (!_terrainProcessor.CanGenerateGrassNormalized(normalizedX, normalizedZ, _settings.MinTextureWeight))
                    continue;

                float densityMask = SampleDensityMaskNormalized(normalizedX, normalizedZ);
                if (densityMask <= 0.0001f)
                    continue;

                int hashCellZ = useWorldCellCoords ? Mathf.FloorToInt(baseWorldZ / cellStepZ) : z;
                float effectiveBaseRate = baseClumpsPerCell * densityMask;

                // Um único u determinístico em [0, 1) por célula garante conjuntos estritamente aninhados entre multiplicadores
                float u = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, 0, AttrClumpFraction);
                int startIdx = clampedMin <= 0f ? 0 : Mathf.Max(0, Mathf.FloorToInt(effectiveBaseRate * clampedMin + u));
                int endIdx = Mathf.Max(startIdx, Mathf.FloorToInt(effectiveBaseRate * clampedMax + u));
                if (endIdx <= startIdx)
                    continue;

                for (int candidateIdx = startIdx; candidateIdx < endIdx; candidateIdx++)
                {
                    candidatesEvaluated++;
                    TotalCandidatesEvaluated++;

                    float offsetX = (DeterministicHash01(_seedUInt, hashCellX, hashCellZ, candidateIdx, AttrOffsetX) * 2f - 1f) * dispersion;
                    float offsetZ = (DeterministicHash01(_seedUInt, hashCellX, hashCellZ, candidateIdx, AttrOffsetZ) * 2f - 1f) * dispersion;

                    Vector3 rootWorldPos = new Vector3(baseWorldX + offsetX, 0f, baseWorldZ + offsetZ);

                    if (!_terrainProcessor.CanGenerateGrass(rootWorldPos, _settings.MinTextureWeight))
                        continue;

                    rootWorldPos.y = _terrainProcessor.GetSampledHeight(rootWorldPos);
                    Vector3 terrainNormal = _terrainProcessor.GetInterpolatedNormalWorld(rootWorldPos);

                    int bladeTypeIndex;
                    if (_hasAnyHabitatRules)
                    {
                        Vector2 rootUv = _terrainProcessor.WorldToNormalized(rootWorldPos);
                        bladeTypeIndex = SelectSpeciesIndexForHabitat(hashCellX, hashCellZ, candidateIdx, rootUv.x, rootUv.y, rootWorldPos.y, terrainNormal);
                        if (bladeTypeIndex < 0)
                            continue;
                    }
                    else
                    {
                        bladeTypeIndex = SelectSpeciesIndexWeighted(hashCellX, hashCellZ, candidateIdx);
                    }

                    BladeType species = _bladeTypes[bladeTypeIndex];

                    if (!isClumpMode)
                    {
                        float plantChance = _bladeTypes.Count > 1
                            ? Mathf.Clamp01(species.DensityMultiplier / 5f)
                            : defaultPlantChance;
                        float plantRoll = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, candidateIdx, AttrPlantRoll);
                        if (plantRoll > plantChance)
                            continue;
                    }

                    float yawRadians = ComputeDeterministicYawRadians(hashCellX, hashCellZ, candidateIdx, species, isClumpMode);

                    Quaternion finalRotation = Quaternion.identity;
                    if (computeFullRotation)
                    {
                        Quaternion slopeRotation = Quaternion.FromToRotation(Vector3.up, terrainNormal);
                        Quaternion blendedRotation = Quaternion.Slerp(Quaternion.identity, slopeRotation, normalBlend);
                        Quaternion yawRotation = Quaternion.Euler(0f, yawRadians * Mathf.Rad2Deg, 0f);
                        finalRotation = blendedRotation * yawRotation;
                    }

                    float scaleRoll = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, candidateIdx, AttrScale);
                    float scale = Mathf.Lerp(minScale, maxScale, scaleRoll);
                    float stableRandom = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, candidateIdx, AttrBladeRandom);
                    float lodPriority = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, candidateIdx, AttrLodPriority);

                    float effectiveRadius = 0f;
                    int clumpBlades = 1;
                    if (isClumpMode)
                    {
                        GrassClumpSettings cs = species.ClumpSettings;
                        clumpBlades = cs.BladesPerClump;
                        if (computeFullRotation)
                        {
                            float slopeDeg = Vector3.Angle(Vector3.up, terrainNormal);
                            float slopeFactor = slopeDeg <= cs.MaxSlopeForFullRadius
                                ? 1f
                                : Mathf.Clamp01(1f - (slopeDeg - cs.MaxSlopeForFullRadius) / 35f);
                            effectiveRadius = cs.ClumpRadius * Mathf.Lerp(0.35f, 1f, slopeFactor);
                        }
                        else
                        {
                            effectiveRadius = cs.ClumpRadius;
                        }
                    }

                    Color baseColor;
                    if (hasColorMap)
                    {
                        float tintVariation = Mathf.Lerp(0.86f, 1.0f, stableRandom);
                        baseColor = new Color(tintVariation, tintVariation, tintVariation, 1f);
                    }
                    else
                    {
                        baseColor = _terrainProcessor.SampleTerrainColor(rootWorldPos);
                    }

                    outputBatch.Add(new GrassBladeSample
                    {
                        RootWorldPosition = rootWorldPos,
                        TerrainNormal = terrainNormal,
                        FinalRotation = finalRotation,
                        YawRadians = yawRadians,
                        Scale = scale,
                        BladeRandom01 = stableRandom,
                        LodPriority01 = lodPriority,
                        BaseColor = baseColor,
                        BladeTypeIndex = bladeTypeIndex,
                        ClumpBladeCount = clumpBlades,
                        EffectiveClumpRadius = effectiveRadius,
                        SourceCellX = x,
                        SourceCellZ = z,
                        SourceAttemptIndex = candidateIdx
                    });

                    if (!hasAnySample)
                    {
                        minPos = rootWorldPos;
                        maxPos = rootWorldPos;
                        hasAnySample = true;
                    }
                    else
                    {
                        minPos = Vector3.Min(minPos, rootWorldPos);
                        maxPos = Vector3.Max(maxPos, rootWorldPos);
                    }
                }
            }
        }

        return outputBatch.Count - startCount;
    }

    public int AppendCellRange(
        int xStart,
        int xEnd,
        int zStart,
        int zEnd,
        List<GrassBladeSample> outputBatch,
        ref bool hasAnySample,
        ref Vector3 minPos,
        ref Vector3 maxPos)
    {
        if (_terrainProcessor == null || _bladeTypes == null || _bladeTypes.Count == 0)
            return 0;

        int terrainWidth = _terrainProcessor.TerrainWidth;
        int terrainHeight = _terrainProcessor.TerrainHeight;
        if (terrainWidth <= 0 || terrainHeight <= 0)
            return 0;

        int startCount = outputBatch.Count;
        xStart = Mathf.Clamp(xStart, 0, terrainWidth);
        xEnd = Mathf.Clamp(xEnd, xStart, terrainWidth);
        zStart = Mathf.Clamp(zStart, 0, terrainHeight);
        zEnd = Mathf.Clamp(zEnd, zStart, terrainHeight);

        Vector3 terrainPos = _terrainProcessor.TerrainPosition;
        Vector3 terrainSize = _terrainProcessor.TerrainSize;
        float invWidth = 1f / terrainWidth;
        float invHeight = 1f / terrainHeight;
        float cellStepX = Mathf.Max(0.0001f, terrainSize.x * invWidth);
        float cellStepZ = Mathf.Max(0.0001f, terrainSize.z * invHeight);
        float cellAreaM2 = cellStepX * cellStepZ;
        bool useWorldCellCoords = _settings.NoiseSpaceMode == GrassNoiseSpaceMode.WorldMeters;

        bool isClumpMode = _settings.DistributionMode == GrassDistributionMode.Clumps;
        int legacyDensity = Mathf.Max(1, _settings.GrassDensity);
        float expectedClumpsPerCell = isClumpMode
            ? Mathf.Max(0f, _settings.TargetBladesPerSquareMeter) * cellAreaM2 / _weightedAverageBladesPerClump
            : 0f;

        float dispersion = Mathf.Max(0f, _settings.LeafDispersion);
        float minScale = _settings.MinScaleMultiplier;
        float maxScale = _settings.MaxScaleMultiplier;
        float normalBlend = _settings.TerrainNormalBlend;
        bool hasColorMap = _settings.HasTerrainColorMap;

        BladeType defaultBlade = _bladeTypes[0];
        float defaultPlantChance = Mathf.Clamp01(defaultBlade.DensityMultiplier / 5f);

        for (int x = xStart; x < xEnd; x++)
        {
            float normalizedX = (useWorldCellCoords ? (x + 0.5f) : x) * invWidth;
            float baseWorldX = terrainPos.x + normalizedX * terrainSize.x;
            int hashCellX = useWorldCellCoords ? Mathf.FloorToInt(baseWorldX / cellStepX) : x;

            for (int z = zStart; z < zEnd; z++)
            {
                float normalizedZ = (useWorldCellCoords ? (z + 0.5f) : z) * invHeight;
                float baseWorldZ = terrainPos.z + normalizedZ * terrainSize.z;

                if (!PassesNoiseFilter(normalizedX, normalizedZ, baseWorldX, baseWorldZ))
                    continue;

                if (!_terrainProcessor.CanGenerateGrassNormalized(normalizedX, normalizedZ, _settings.MinTextureWeight))
                    continue;

                float densityMask = SampleDensityMaskNormalized(normalizedX, normalizedZ);
                if (densityMask <= 0.0001f)
                    continue;

                int hashCellZ = useWorldCellCoords ? Mathf.FloorToInt(baseWorldZ / cellStepZ) : z;

                int attemptsInCell;
                if (isClumpMode)
                {
                    float maskedClumps = expectedClumpsPerCell * densityMask;
                    int wholeClumps = Mathf.FloorToInt(maskedClumps);
                    float fracClump = maskedClumps - wholeClumps;
                    float fracRoll = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, 0, AttrClumpFraction);
                    attemptsInCell = wholeClumps + (fracRoll < fracClump ? 1 : 0);
                }
                else
                {
                    if (densityMask >= 0.9999f)
                    {
                        attemptsInCell = legacyDensity;
                    }
                    else
                    {
                        float maskedLegacy = legacyDensity * densityMask;
                        float fracRoll = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, 0, AttrClumpFraction);
                        attemptsInCell = Mathf.FloorToInt(maskedLegacy + fracRoll);
                    }
                }

                for (int attempt = 0; attempt < attemptsInCell; attempt++)
                {
                    TotalCandidatesEvaluated++;

                    float offsetX = (DeterministicHash01(_seedUInt, hashCellX, hashCellZ, attempt, AttrOffsetX) * 2f - 1f) * dispersion;
                    float offsetZ = (DeterministicHash01(_seedUInt, hashCellX, hashCellZ, attempt, AttrOffsetZ) * 2f - 1f) * dispersion;

                    Vector3 rootWorldPos = new Vector3(baseWorldX + offsetX, 0f, baseWorldZ + offsetZ);

                    if (!_terrainProcessor.CanGenerateGrass(rootWorldPos, _settings.MinTextureWeight))
                        continue;

                    rootWorldPos.y = _terrainProcessor.GetSampledHeight(rootWorldPos);
                    Vector3 terrainNormal = _terrainProcessor.GetInterpolatedNormalWorld(rootWorldPos);

                    int bladeTypeIndex;
                    if (_hasAnyHabitatRules)
                    {
                        Vector2 rootUv = _terrainProcessor.WorldToNormalized(rootWorldPos);
                        bladeTypeIndex = SelectSpeciesIndexForHabitat(hashCellX, hashCellZ, attempt, rootUv.x, rootUv.y, rootWorldPos.y, terrainNormal);
                        if (bladeTypeIndex < 0)
                            continue;
                    }
                    else
                    {
                        bladeTypeIndex = SelectSpeciesIndexWeighted(hashCellX, hashCellZ, attempt);
                    }

                    BladeType species = _bladeTypes[bladeTypeIndex];

                    if (!isClumpMode)
                    {
                        float plantChance = _bladeTypes.Count > 1
                            ? Mathf.Clamp01(species.DensityMultiplier / 5f)
                            : defaultPlantChance;
                        float plantRoll = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, attempt, AttrPlantRoll);
                        if (plantRoll > plantChance)
                            continue;
                    }

                    Quaternion slopeRotation = Quaternion.FromToRotation(Vector3.up, terrainNormal);
                    Quaternion blendedRotation = Quaternion.Slerp(Quaternion.identity, slopeRotation, normalBlend);

                    float yawRadians = ComputeDeterministicYawRadians(hashCellX, hashCellZ, attempt, species, isClumpMode);
                    Quaternion yawRotation = Quaternion.Euler(0f, yawRadians * Mathf.Rad2Deg, 0f);
                    Quaternion finalRotation = blendedRotation * yawRotation;

                    float scaleRoll = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, attempt, AttrScale);
                    float scale = Mathf.Lerp(minScale, maxScale, scaleRoll);
                    float stableRandom = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, attempt, AttrBladeRandom);
                    float lodPriority = DeterministicHash01(_seedUInt, hashCellX, hashCellZ, attempt, AttrLodPriority);

                    // Restringe raio do tufo em encostas íngremes para manter folhas ancoradas no solo
                    float effectiveRadius = 0f;
                    int clumpBlades = 1;
                    if (isClumpMode)
                    {
                        GrassClumpSettings cs = species.ClumpSettings;
                        clumpBlades = cs.BladesPerClump;
                        float slopeDeg = Vector3.Angle(Vector3.up, terrainNormal);
                        float slopeFactor = slopeDeg <= cs.MaxSlopeForFullRadius
                            ? 1f
                            : Mathf.Clamp01(1f - (slopeDeg - cs.MaxSlopeForFullRadius) / 35f);
                        effectiveRadius = cs.ClumpRadius * Mathf.Lerp(0.35f, 1f, slopeFactor);
                    }

                    Color baseColor;
                    if (hasColorMap)
                    {
                        float tintVariation = Mathf.Lerp(0.86f, 1.0f, stableRandom);
                        baseColor = new Color(tintVariation, tintVariation, tintVariation, 1f);
                    }
                    else
                    {
                        baseColor = _terrainProcessor.SampleTerrainColor(rootWorldPos);
                    }

                    outputBatch.Add(new GrassBladeSample
                    {
                        RootWorldPosition = rootWorldPos,
                        TerrainNormal = terrainNormal,
                        FinalRotation = finalRotation,
                        YawRadians = yawRadians,
                        Scale = scale,
                        BladeRandom01 = stableRandom,
                        LodPriority01 = lodPriority,
                        BaseColor = baseColor,
                        BladeTypeIndex = bladeTypeIndex,
                        ClumpBladeCount = clumpBlades,
                        EffectiveClumpRadius = effectiveRadius,
                        SourceCellX = x,
                        SourceCellZ = z,
                        SourceAttemptIndex = attempt
                    });

                    if (!hasAnySample)
                    {
                        minPos = rootWorldPos;
                        maxPos = rootWorldPos;
                        hasAnySample = true;
                    }
                    else
                    {
                        minPos = Vector3.Min(minPos, rootWorldPos);
                        maxPos = Vector3.Max(maxPos, rootWorldPos);
                    }
                }
            }
        }

        return outputBatch.Count - startCount;
    }

    /// <summary>
    /// Ordena um lote de amostras pela prioridade determinística de LOD (independente da cor),
    /// garantindo que cada faixa distante seja subconjunto exato da faixa mais próxima.
    /// </summary>
    public static void SortSamplesByLodPriority(List<GrassBladeSample> batch)
    {
        if (batch == null || batch.Count <= 1)
            return;

        batch.Sort(_lodPriorityComparison);
    }

    /// <summary>
    /// Ordena um lote agrupando por espécie (BladeTypeIndex) e, dentro de cada espécie,
    /// pela prioridade determinística de LOD (LodPriority01). Permite renderização indireta
    /// com geometria independente por espécie e subconjuntos aninhados proporcionais por espécie.
    /// </summary>
    public static void SortSamplesBySpeciesAndLodPriority(List<GrassBladeSample> batch)
    {
        if (batch == null || batch.Count <= 1)
            return;

        batch.Sort(_speciesAndLodComparison);
    }

    /// <summary>
    /// Ordena registros canonicamente por (SourceCellX, SourceCellZ, SourceAttemptIndex)
    /// para comparação exata entre geração normal, inversa, mudança de tamanho de chunk e invalidação parcial.
    /// </summary>
    public static void SortSamplesByCellAndAttempt(List<GrassBladeSample> batch)
    {
        if (batch == null || batch.Count <= 1)
            return;

        batch.Sort(_cellAndAttemptComparison);
    }

    /// <summary>
    /// Compacta in-place um lote já ordenado por (espécie, prioridade de LOD), preservando
    /// o prefixo determinístico proporcional (densityFraction) de CADA espécie presente no chunk.
    /// Retorna a quantidade total mantida após o recorte.
    /// </summary>
    public static int CompactSortedSpeciesByLodDensityInPlace(List<GrassBladeSample> sortedBatch, float densityFraction)
    {
        if (sortedBatch == null || sortedBatch.Count == 0)
            return 0;

        if (densityFraction >= 0.999f)
            return sortedBatch.Count;

        float frac = Mathf.Clamp(densityFraction, 0.01f, 1f);
        int total = sortedBatch.Count;
        int writeIdx = 0;
        int readIdx = 0;

        while (readIdx < total)
        {
            int speciesIdx = sortedBatch[readIdx].BladeTypeIndex;
            int groupStart = readIdx;
            while (readIdx < total && sortedBatch[readIdx].BladeTypeIndex == speciesIdx)
            {
                readIdx++;
            }

            int groupCount = readIdx - groupStart;
            int keepCount = Mathf.Max(1, Mathf.CeilToInt(groupCount * frac));

            if (writeIdx != groupStart)
            {
                for (int k = 0; k < keepCount; k++)
                {
                    sortedBatch[writeIdx + k] = sortedBatch[groupStart + k];
                }
            }
            writeIdx += keepCount;
        }

        if (writeIdx < total)
        {
            sortedBatch.RemoveRange(writeIdx, total - writeIdx);
        }

        return writeIdx;
    }

    /// <summary>
    /// Gera o arranjo local determinístico das folhas PRINCIPAIS dentro de um tufo (compartilhado entre MeshBuilder e ReferenceMesh).
    /// A ordem preserva a silhueta: os primeiros índices são as folhas centrais/dominantes mantidas por mais tempo nos LODs distantes.
    /// </summary>
    public static ClumpBladeLayout[] ComputeClumpBladeLayouts(GrassClumpSettings clumpSettings, int variantSeed = 0, int primaryOverrideCount = -1)
    {
        int baseCount = clumpSettings != null ? clumpSettings.BladesPerClump : 1;
        int targetCount = primaryOverrideCount > 0 ? Mathf.Clamp(primaryOverrideCount, 1, baseCount) : baseCount;
        ClumpBladeLayout[] full = new ClumpBladeLayout[baseCount];

        if (baseCount <= 1 || clumpSettings == null)
        {
            Quaternion singleRot = Quaternion.identity;
            if (clumpSettings != null && (clumpSettings.TiltDegrees > 0.001f || clumpSettings.IndividualTiltVariationDegrees > 0.001f))
            {
                float rSingleTilt = DeterministicHash01((uint)(variantSeed + 101), 0, 17, 5, 15u);
                float pitch = Mathf.Clamp(
                    clumpSettings.TiltDegrees + (rSingleTilt * 2f - 1f) * clumpSettings.IndividualTiltVariationDegrees,
                    0f, 75f);
                singleRot = Quaternion.Euler(pitch, 0f, 0f);
            }

            full[0] = new ClumpBladeLayout
            {
                LocalRootOffset = Vector3.zero,
                LocalRotation = singleRot,
                LocalScale = 1f,
                WidthScale = 1f,
                LocalRandom01 = 0.5f,
                IsRootFill = false,
                WindResponseScale = 1f
            };
            return full;
        }

        float radius = clumpSettings.ClumpRadius;
        float openingDeg = clumpSettings.OpeningAngleDegrees;
        float dominantDirRad = clumpSettings.DominantDirectionDegrees * Mathf.Deg2Rad;
        float dispersion = clumpSettings.AngularDispersion;
        float baseTiltDeg = clumpSettings.TiltDegrees;
        float individualTiltVarDeg = clumpSettings.IndividualTiltVariationDegrees;

        for (int i = 0; i < baseCount; i++)
        {
            // Identidade da folha principal desacoplada da contagem total do tufo (baseCount)
            float rAngle = DeterministicHash01((uint)(variantSeed + 101), i, 17, 1, 11u);
            float rRadius = DeterministicHash01((uint)(variantSeed + 101), i, 17, 2, 12u);
            float rScale = DeterministicHash01((uint)(variantSeed + 101), i, 17, 3, 13u);
            float rLocal = DeterministicHash01((uint)(variantSeed + 101), i, 17, 4, 14u);

            // Espiral dourada + raio baseado em sequência quase-aleatória independente do total do tufo
            const float GoldenAngle = 2.39996323f;
            float uniformAngle = i * GoldenAngle;
            float angle = uniformAngle + (rAngle - 0.5f) * 0.45f;
            float radialSequence = Mathf.Repeat(i * 0.61803398875f + rRadius * 0.25f, 1f);
            float radialDist = (i == 0) ? 0f : radius * Mathf.Sqrt(Mathf.Lerp(0.30f, 1f, radialSequence));

            Vector3 localOffset = new Vector3(Mathf.Cos(angle) * radialDist, 0f, Mathf.Sin(angle) * radialDist);

            float randomYawRad = angle + (rAngle - 0.5f) * Mathf.PI * 0.5f;
            float yawRad = Mathf.LerpAngle(dominantDirRad * Mathf.Rad2Deg, randomYawRad * Mathf.Rad2Deg, dispersion) * Mathf.Deg2Rad;

            float radialNorm = radius > 0.0001f ? Mathf.Clamp01(radialDist / radius) : 0f;
            float flarePitch = baseTiltDeg + openingDeg * radialNorm;
            float rollDeg = 0f;
            if (individualTiltVarDeg > 0.001f)
            {
                float rTilt = DeterministicHash01((uint)(variantSeed + 101), i, 17, 5, 15u);
                float rRoll = DeterministicHash01((uint)(variantSeed + 101), i, 17, 6, 16u);
                flarePitch = Mathf.Clamp(flarePitch + (rTilt * 2f - 1f) * individualTiltVarDeg, 0f, 75f);
                rollDeg = (rRoll * 2f - 1f) * (individualTiltVarDeg * 0.35f);
            }

            Quaternion radialYaw = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            Quaternion flareRot = radialYaw * Quaternion.Euler(flarePitch, 0f, rollDeg);
            Quaternion bladeYaw = Quaternion.Euler(0f, (yawRad - angle) * Mathf.Rad2Deg * 0.35f, 0f);

            // Folha central (i=0) recebe escala ligeiramente maior para sustentar a silhueta no LOD distante
            float silhouetteScale = i == 0 ? Mathf.Lerp(0.95f, 1.12f, rScale) : Mathf.Lerp(0.82f, 1.10f, rScale);

            full[i] = new ClumpBladeLayout
            {
                LocalRootOffset = localOffset,
                LocalRotation = flareRot * bladeYaw,
                LocalScale = silhouetteScale,
                WidthScale = 1f,
                LocalRandom01 = rLocal,
                IsRootFill = false,
                WindResponseScale = 1f
            };
        }

        if (targetCount >= baseCount)
            return full;

        ClumpBladeLayout[] subset = new ClumpBladeLayout[targetCount];
        Array.Copy(full, subset, targetCount);
        return subset;
    }

    /// <summary>
    /// Gera uma sequência estável e independente de folhas curtas de preenchimento de raiz (Etapa 1).
    /// Usa sorteios independentes das folhas principais para que alternar o preenchimento nunca altere
    /// as posições das hastes principais. Cada prefixo [0..fillBladeCount) é subconjunto exato do próximo.
    /// </summary>
    public static ClumpBladeLayout[] ComputeClumpFillBladeLayouts(
        GrassClumpSettings clumpSettings,
        int fillBladeCount,
        int variantSeed = 0)
    {
        if (clumpSettings == null || fillBladeCount <= 0)
            return Array.Empty<ClumpBladeLayout>();

        GrassRootFillSettings rf = clumpSettings.RootFill;
        int safeCount = Mathf.Clamp(fillBladeCount, 0, 16);
        ClumpBladeLayout[] fills = new ClumpBladeLayout[safeCount];

        float baseRadius = clumpSettings.ClumpRadius * rf.RadiusMultiplier;
        float baseHeightFrac = rf.HeightFraction;
        float baseWidthFrac = rf.WidthFraction;
        float baseTilt = rf.TiltDegrees;
        float windScale = rf.WindResponseScale;
        const float GoldenAngle = 2.39996323f;

        for (int i = 0; i < safeCount; i++)
        {
            uint seed = unchecked((uint)(variantSeed + 7919));
            float rAngle = DeterministicHash01(seed, i, 37, 1, AttrFillAngle);
            float rRadius = DeterministicHash01(seed, i, 37, 2, AttrFillRadius);
            float rScale = DeterministicHash01(seed, i, 37, 3, AttrFillScale);
            float rTilt = DeterministicHash01(seed, i, 37, 4, AttrFillTilt);
            float rLocal = DeterministicHash01(seed, i, 37, 5, AttrFillRandom);
            float rWidth = DeterministicHash01(seed, i, 37, 6, AttrFillWidth);

            // Ângulo em espiral dourada com defasagem independente para evitar repetição em leque
            float angle = 0.73f + i * GoldenAngle + (rAngle - 0.5f) * 0.85f;
            float radialDist = baseRadius * Mathf.Sqrt(Mathf.Lerp(0.18f, 1.0f, rRadius));
            Vector3 localOffset = new Vector3(Mathf.Cos(angle) * radialDist, 0f, Mathf.Sin(angle) * radialDist);

            // Inclinação acentuada (35-65°) variada ao redor do valor base para fechar o solo entre hastes
            float tiltDeg = Mathf.Clamp(baseTilt + (rTilt - 0.5f) * 18f, 25f, 70f);
            float yawDeg = angle * Mathf.Rad2Deg + 90f + (rAngle - 0.5f) * 55f;
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(tiltDeg, 0f, 0f);

            float heightScale = Mathf.Clamp(baseHeightFrac * Mathf.Lerp(0.80f, 1.20f, rScale), 0.12f, 0.50f);
            float widthScale = Mathf.Clamp(baseWidthFrac * Mathf.Lerp(0.90f, 1.12f, rWidth), 1.05f, 1.75f);

            fills[i] = new ClumpBladeLayout
            {
                LocalRootOffset = localOffset,
                LocalRotation = rot,
                LocalScale = heightScale,
                WidthScale = widthScale,
                LocalRandom01 = rLocal,
                IsRootFill = true,
                WindResponseScale = windScale
            };
        }

        return fills;
    }

    /// <summary>
    /// Estima a área projetada no plano XZ (m²) coberta por um tufo/folha de uma espécie,
    /// usada pelo GrassCoverageMapGenerator para calibrar R sem saturar pela contagem bruta.
    /// </summary>
    public static float EstimateProjectedClumpCoverageAreaM2(BladeType species, GrassDistributionMode mode, float avgScale)
    {
        if (species == null)
            return 0.01f;

        float safeScale = Mathf.Max(0.1f, avgScale);
        float bladeW = Mathf.Max(0.01f, species.BladeSize.x) * safeScale;
        float bladeH = Mathf.Max(0.05f, species.BladeSize.y) * safeScale;
        GrassClumpSettings cs = species.ClumpSettings;

        if (mode != GrassDistributionMode.Clumps)
        {
            return bladeW * bladeH * 0.45f;
        }

        // Projeção horizontal das folhas principais inclinadas + contribuição das folhas curtas de preenchimento
        float primarySin = Mathf.Sin(Mathf.Clamp(cs.TiltDegrees + cs.OpeningAngleDegrees * 0.5f, 12f, 75f) * Mathf.Deg2Rad);
        float primaryArea = cs.BladesPerClump * bladeW * bladeH * primarySin * 0.65f;

        float fillArea = 0f;
        if (cs.RootFill.Enabled && cs.RootFill.MaxFillBlades > 0)
        {
            float fillSin = Mathf.Sin(cs.RootFill.TiltDegrees * Mathf.Deg2Rad);
            float fw = bladeW * cs.RootFill.WidthFraction;
            float fh = bladeH * cs.RootFill.HeightFraction;
            fillArea = cs.RootFill.MaxFillBlades * fw * fh * fillSin * 0.70f;
        }

        // Área física limitada ao disco de alcance lateral para contabilizar auto-sobreposição dentro do tufo
        float reach = Mathf.Max(0.08f, cs.MaxLateralReach * safeScale + bladeW);
        float discArea = Mathf.PI * reach * reach;
        float rawSum = primaryArea + fillArea;
        return discArea * (1f - Mathf.Exp(-rawSum / Mathf.Max(0.005f, discArea)));
    }

    /// <summary>
    /// Calcula a orientação horizontal (yaw em radianos) do tufo ou folha:
    /// no modo Clumps, combina a direção dominante comum da espécie com variação individual determinística
    /// controlada por AngularDispersion (0 = alinhamento estrito, 1 = 360° livre).
    /// </summary>
    private float ComputeDeterministicYawRadians(int x, int z, int attempt, BladeType species, bool isClumpMode)
    {
        float yawRoll = DeterministicHash01(_seedUInt, x, z, attempt, AttrYaw);
        if (isClumpMode && species != null && species.ClumpSettings.AngularDispersion < 0.999f)
        {
            float dominantRad = species.ClumpSettings.DominantDirectionDegrees * Mathf.Deg2Rad;
            float halfSpread = species.ClumpSettings.AngularDispersion * Mathf.PI;
            return Mathf.Repeat(dominantRad + (yawRoll * 2f - 1f) * halfSpread, Mathf.PI * 2f);
        }

        return yawRoll * (Mathf.PI * 2f);
    }

    private static CompiledHabitatRule CompileHabitatRule(float baseWeight, GrassSpeciesHabitatSettings hab, int alphamapLayerCount)
    {
        CompiledHabitatRule rule = new CompiledHabitatRule
        {
            Valid = true,
            BaseWeight = baseWeight,
            AltConstantValue = 1f,
            SlopeConstantValue = 1f
        };

        if (hab == null)
            return rule;

        List<GrassSpeciesLayerWeight> lw = hab.LayerWeights;
        if (lw != null && lw.Count > 0 && alphamapLayerCount > 0)
        {
            rule.HasLayerRules = true;
            int validCount = 0;
            for (int i = 0; i < lw.Count; i++)
            {
                int idx = lw[i].LayerIndex;
                if (idx >= 0 && idx < alphamapLayerCount && lw[i].Weight > 0f)
                    validCount++;
            }

            if (validCount > 0)
            {
                rule.LayerIndices = new int[validCount];
                rule.LayerWeights = new float[validCount];
                int write = 0;
                for (int i = 0; i < lw.Count; i++)
                {
                    int idx = lw[i].LayerIndex;
                    if (idx >= 0 && idx < alphamapLayerCount && lw[i].Weight > 0f)
                    {
                        rule.LayerIndices[write] = idx;
                        rule.LayerWeights[write] = lw[i].Weight;
                        write++;
                    }
                }
            }
        }

        if (hab.UseAltitudeFilter)
        {
            rule.UseAltitude = true;
            rule.MinAlt = Mathf.Min(hab.MinAltitudeMeters, hab.MaxAltitudeMeters);
            rule.MaxAlt = Mathf.Max(hab.MinAltitudeMeters, hab.MaxAltitudeMeters);
            float span = rule.MaxAlt - rule.MinAlt;
            rule.InvAltSpan = span > 1e-4f ? (1f / span) : 0f;
            rule.AltCurveLut = CompileCurveLut65(hab.AltitudeCurve, out rule.HasNonConstantAltCurve, out rule.AltConstantValue);
        }

        if (hab.UseSlopeFilter)
        {
            rule.UseSlope = true;
            float minSlope = Mathf.Min(hab.MinSlopeDegrees, hab.MaxSlopeDegrees);
            float maxSlope = Mathf.Max(hab.MinSlopeDegrees, hab.MaxSlopeDegrees);
            // cos(θ) é estritamente decrescente em [0°, 90°]: θ ∈ [min, max] ⇔ normalY ∈ [cos(max), cos(min)]
            rule.CosMinSlope = Mathf.Cos(minSlope * Mathf.Deg2Rad);
            rule.CosMaxSlope = Mathf.Cos(maxSlope * Mathf.Deg2Rad);
            rule.MinSlopeDeg = minSlope;
            float span = maxSlope - minSlope;
            rule.InvSlopeSpan = span > 1e-4f ? (1f / span) : 0f;
            rule.SlopeCurveLut = CompileCurveLut65(hab.SlopeCurve, out rule.HasNonConstantSlopeCurve, out rule.SlopeConstantValue);
        }

        return rule;
    }

    private static float[] CompileCurveLut65(AnimationCurve curve, out bool isNonConstant, out float constantValue)
    {
        if (curve == null || curve.length == 0)
        {
            isNonConstant = false;
            constantValue = 1f;
            return null;
        }

        float[] lut = new float[HabitatCurveLutSize];
        float invMax = 1f / (HabitatCurveLutSize - 1);
        float minV = float.MaxValue;
        float maxV = float.MinValue;

        for (int i = 0; i < HabitatCurveLutSize; i++)
        {
            float v = Mathf.Clamp01(curve.Evaluate(i * invMax));
            lut[i] = v;
            if (v < minV) minV = v;
            if (v > maxV) maxV = v;
        }

        if (maxV - minV <= 1e-4f)
        {
            isNonConstant = false;
            constantValue = (minV + maxV) * 0.5f;
            return null;
        }

        isNonConstant = true;
        constantValue = 1f;
        return lut;
    }

    public static float EvaluateLut65(float[] lut, float t)
    {
        if (lut == null || lut.Length < 2)
            return 1f;

        float scaled = Mathf.Clamp01(t) * (lut.Length - 1);
        int idx = (int)scaled;
        if (idx >= lut.Length - 1)
            return lut[lut.Length - 1];

        float frac = scaled - idx;
        return lut[idx] + (lut[idx + 1] - lut[idx]) * frac;
    }

    /// <summary>
    /// Avalia os pesos efetivos de todas as espécies no ponto ambiental informado usando regras pré-compiladas:
    /// - Rejeição rápida de inclinação por cosseno (normal.y ∈ [cos(max), cos(min)]), evitando Mathf.Acos quando a curva é constante;
    /// - Curvas de altitude e inclinação avaliadas por LUT de 65 amostras com interpolação linear (zero GC, pronto para Burst/Jobs);
    /// - Amostragem bilinear das camadas executada somente quando ao menos uma espécie possui regras de camada.
    /// Retorna a soma total de pesos elegíveis (0 quando nenhuma espécie é elegível naquele ponto).
    /// </summary>
    public float EvaluateHabitatWeightsAt(
        float normalizedX,
        float normalizedZ,
        float altitudeMeters,
        Vector3 terrainNormal,
        float[] destinationSpeciesWeights)
    {
        if (_compiledHabitatRules == null || _compiledHabitatRules.Length == 0 || destinationSpeciesWeights == null)
            return 0f;

        int layerCount = _terrainProcessor != null ? _terrainProcessor.AlphamapLayers : 0;
        if (_anySpeciesUsesLayerRules && layerCount > 0 && _alphamapWeightsScratch.Length >= layerCount)
        {
            _terrainProcessor.SampleAlphamapWeightsBilinear(normalizedX, normalizedZ, _alphamapWeightsScratch);
        }

        float clampedNormalY = Mathf.Clamp(terrainNormal.y, -1f, 1f);
        bool slopeDegComputed = false;
        float slopeDegrees = 0f;
        float totalWeight = 0f;
        int n = Mathf.Min(_compiledHabitatRules.Length, destinationSpeciesWeights.Length);

        for (int i = 0; i < n; i++)
        {
            CompiledHabitatRule rule = _compiledHabitatRules[i];
            if (!rule.Valid)
            {
                destinationSpeciesWeights[i] = 0f;
                continue;
            }

            float factor = 1f;

            if (rule.HasLayerRules)
            {
                int[] indices = rule.LayerIndices;
                if (indices == null || indices.Length == 0)
                {
                    destinationSpeciesWeights[i] = 0f;
                    continue;
                }

                float[] lWeights = rule.LayerWeights;
                float layerAffinity = 0f;
                for (int k = 0; k < indices.Length; k++)
                {
                    layerAffinity += _alphamapWeightsScratch[indices[k]] * lWeights[k];
                }

                if (layerAffinity <= 1e-6f)
                {
                    destinationSpeciesWeights[i] = 0f;
                    continue;
                }
                factor *= layerAffinity >= 1f ? 1f : layerAffinity;
            }

            if (rule.UseAltitude)
            {
                if (altitudeMeters < rule.MinAlt || altitudeMeters > rule.MaxAlt)
                {
                    destinationSpeciesWeights[i] = 0f;
                    continue;
                }

                float altMult = rule.HasNonConstantAltCurve
                    ? EvaluateLut65(rule.AltCurveLut, rule.InvAltSpan > 0f ? (altitudeMeters - rule.MinAlt) * rule.InvAltSpan : 0.5f)
                    : rule.AltConstantValue;

                factor *= altMult;
                if (factor <= 1e-6f)
                {
                    destinationSpeciesWeights[i] = 0f;
                    continue;
                }
            }

            if (rule.UseSlope)
            {
                // Comparação direta por cosseno (normalY = cos(θ)) rejeita imediatamente sem chamar Mathf.Acos
                if (clampedNormalY < rule.CosMaxSlope - 1e-6f || clampedNormalY > rule.CosMinSlope + 1e-6f)
                {
                    destinationSpeciesWeights[i] = 0f;
                    continue;
                }

                float slopeMult;
                if (rule.HasNonConstantSlopeCurve)
                {
                    if (!slopeDegComputed)
                    {
                        slopeDegrees = Mathf.Acos(clampedNormalY) * Mathf.Rad2Deg;
                        slopeDegComputed = true;
                    }
                    float t = rule.InvSlopeSpan > 0f ? (slopeDegrees - rule.MinSlopeDeg) * rule.InvSlopeSpan : 0.5f;
                    slopeMult = EvaluateLut65(rule.SlopeCurveLut, t);
                }
                else
                {
                    slopeMult = rule.SlopeConstantValue;
                }

                factor *= slopeMult;
                if (factor <= 1e-6f)
                {
                    destinationSpeciesWeights[i] = 0f;
                    continue;
                }
            }

            float eff = rule.BaseWeight * factor;
            destinationSpeciesWeights[i] = eff;
            totalWeight += eff;
        }

        return totalWeight;
    }

    /// <summary>
    /// Seleciona deterministicamente uma espécie ponderada pelos pesos normalizados de habitat.
    /// Retorna -1 quando todas as espécies tiverem peso efetivo 0 (célula fica vazia).
    /// </summary>
    public int SelectSpeciesIndexForHabitat(
        int x,
        int z,
        int attempt,
        float normalizedX,
        float normalizedZ,
        float altitudeMeters,
        Vector3 terrainNormal)
    {
        if (!_hasAnyHabitatRules)
            return SelectSpeciesIndexWeighted(x, z, attempt);

        float totalEligible = EvaluateHabitatWeightsAt(normalizedX, normalizedZ, altitudeMeters, terrainNormal, _habitatWeightsScratch);
        if (totalEligible <= 1e-6f)
            return -1;

        float roll = DeterministicHash01(_seedUInt, x, z, attempt, AttrProfileRoll) * totalEligible;
        float accum = 0f;
        int lastEligible = -1;
        for (int i = 0; i < _bladeTypes.Count; i++)
        {
            float w = _habitatWeightsScratch[i];
            if (w <= 1e-6f)
                continue;
            lastEligible = i;
            accum += w;
            if (roll <= accum)
                return i;
        }

        return lastEligible;
    }

    private int SelectSpeciesIndexWeighted(int x, int z, int attempt)
    {
        if (_bladeTypes.Count <= 1)
            return 0;

        float roll = DeterministicHash01(_seedUInt, x, z, attempt, AttrProfileRoll) * _totalSpeciesWeight;
        float accum = 0f;
        for (int i = 0; i < _bladeTypes.Count; i++)
        {
            if (_bladeTypes[i] == null) continue;
            accum += Mathf.Max(0.05f, _bladeTypes[i].SpeciesWeight);
            if (roll <= accum)
                return i;
        }
        return _bladeTypes.Count - 1;
    }

    /// <summary>
    /// Avalia o score combinado de ruído Perlin + Voronoi no espaço configurado:
    /// - NormalizedLegacy: coordenadas normalizadas [0..1] (preserva cenas antigas);
    /// - WorldMeters: coordenadas mundiais em metros (independente do tamanho do terreno e contínuo entre terrenos adjacentes).
    /// </summary>
    public static float EvaluateNoiseScore(
        float normalizedX,
        float normalizedZ,
        float worldX,
        float worldZ,
        GrassDistributionSettings settings)
    {
        float baseNoise;
        float clumpingNoise;

        if (settings.NoiseSpaceMode == GrassNoiseSpaceMode.WorldMeters)
        {
            float perlinPeriod = settings.PerlinWorldScaleMeters > 0.001f ? Mathf.Max(0.5f, settings.PerlinWorldScaleMeters) : 24f;
            float clumpPeriod = settings.ClumpingWorldScaleMeters > 0.001f ? Mathf.Max(0.5f, settings.ClumpingWorldScaleMeters) : 12f;
            // Offset positivo constante evita simetria de Mathf.PerlinNoise em torno de 0 em terrenos negativos
            const float worldPerlinBias = 4096f;
            baseNoise = Mathf.PerlinNoise((worldX + worldPerlinBias) / perlinPeriod, (worldZ + worldPerlinBias) / perlinPeriod);
            clumpingNoise = VoronoiNoiseGenerator.CalculateGrassClumps(worldX, worldZ, 1f / clumpPeriod);
        }
        else
        {
            baseNoise = Mathf.PerlinNoise(normalizedX * settings.PerlinNoiseScale, normalizedZ * settings.PerlinNoiseScale);
            clumpingNoise = VoronoiNoiseGenerator.CalculateGrassClumps(normalizedX, normalizedZ, settings.ClumpingScale);
        }

        return baseNoise * Mathf.Lerp(1.0f, clumpingNoise, 0.5f);
    }

    public bool PassesNoiseFilter(float normalizedX, float normalizedZ, float worldX, float worldZ)
    {
        return EvaluateNoiseScore(normalizedX, normalizedZ, worldX, worldZ, _settings) > _settings.MinimumAcceptableNoise;
    }

    public bool PassesNoiseFilter(float normalizedX, float normalizedZ)
    {
        float worldX = _terrainProcessor != null ? _terrainProcessor.TerrainPosition.x + normalizedX * _terrainProcessor.TerrainSize.x : normalizedX;
        float worldZ = _terrainProcessor != null ? _terrainProcessor.TerrainPosition.z + normalizedZ * _terrainProcessor.TerrainSize.z : normalizedZ;
        return PassesNoiseFilter(normalizedX, normalizedZ, worldX, worldZ);
    }

    public int SelectSpeciesIndexForCell(int x, int z, int attempt = 0) => SelectSpeciesIndexWeighted(x, z, attempt);

    private static int CompareByCellAndAttempt(GrassBladeSample a, GrassBladeSample b)
    {
        int cmp = a.SourceCellX.CompareTo(b.SourceCellX);
        if (cmp != 0) return cmp;
        cmp = a.SourceCellZ.CompareTo(b.SourceCellZ);
        if (cmp != 0) return cmp;
        return a.SourceAttemptIndex.CompareTo(b.SourceAttemptIndex);
    }

    private static int CompareByLodPriority(GrassBladeSample a, GrassBladeSample b)
    {
        int cmp = a.LodPriority01.CompareTo(b.LodPriority01);
        if (cmp != 0) return cmp;
        cmp = a.SourceCellX.CompareTo(b.SourceCellX);
        if (cmp != 0) return cmp;
        cmp = a.SourceCellZ.CompareTo(b.SourceCellZ);
        if (cmp != 0) return cmp;
        return a.BladeRandom01.CompareTo(b.BladeRandom01);
    }

    private static int CompareBySpeciesAndLodPriority(GrassBladeSample a, GrassBladeSample b)
    {
        int cmp = a.BladeTypeIndex.CompareTo(b.BladeTypeIndex);
        if (cmp != 0) return cmp;
        return CompareByLodPriority(a, b);
    }

    /// <summary>
    /// Hash determinístico sem estado derivado de (seed, cellX, cellZ, attempt, attributeId) no intervalo [0, 1).
    /// </summary>
    public static float DeterministicHash01(uint seed, int cellX, int cellZ, int attempt, uint attributeId)
    {
        uint h = seed ^ 0x9E3779B9u;
        h ^= unchecked((uint)cellX) * 0x85EBCA6Bu;
        h = (h ^ (h >> 13)) * 0xC2B2AE35u;
        h ^= unchecked((uint)cellZ) * 0x27D4EB2Du;
        h = (h ^ (h >> 15)) * 0x165667B1u;
        h ^= unchecked((uint)attempt) * 0x9E3779B1u;
        h = (h ^ (h >> 13)) * 0x85EBCA77u;
        h ^= attributeId * 0xC2B2AE3Du;
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;

        return (h & 0x00FFFFFFu) * (1f / 16777216f);
    }
}
