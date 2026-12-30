using UnityEngine;
using System.Collections.Generic;
using System.Diagnostics;

/// <summary>
/// Matemática compartilhada (espelho exato de GrassIndirectURP.shader) para curva quadrática de Bézier
/// e torção axial progressiva em torno da tangente local (Sprint 06):
/// - t = 0 na raiz -> deslocamento 0 e torção 0 (raiz estritamente fixa);
/// - bendAmt = 0 e twistDeg = 0 -> identidade bit-a-bit (preserva perfis antigos);
/// - Normais analíticas sempre unitárias e ortogonais à tangente e à largura da seção.
/// </summary>
public static class GrassBladeDeformationUtility
{
    public static Vector3 RotateAroundUnitAxis(Vector3 v, Vector3 unitAxis, float angleRad)
    {
        float s = Mathf.Sin(angleRad);
        float c = Mathf.Cos(angleRad);
        return v * c + Vector3.Cross(unitAxis, v) * s + unitAxis * (Vector3.Dot(unitAxis, v) * (1f - c));
    }

    public static void EvaluateSectionDeformation(
        Vector3 localSectionCenter,
        Vector3 localLateralOffset,
        Vector3 bladeUp,
        Vector3 bladeFwd,
        Vector3 baseNormal,
        float height01,
        float totalBladeHeight,
        bool isSegmented,
        float bendAmount,
        float signedTwistDegrees,
        out Vector3 outPosition,
        out Vector3 outNormal,
        out Vector3 outTangent)
    {
        float t = Mathf.Clamp01(height01);
        if (!isSegmented || totalBladeHeight <= 0.001f || (bendAmount <= 1e-5f && Mathf.Abs(signedTwistDegrees) <= 1e-4f))
        {
            outPosition = localSectionCenter + localLateralOffset;
            outNormal = baseNormal.sqrMagnitude > 1e-8f ? baseNormal.normalized : Vector3.back;
            outTangent = bladeUp.sqrMagnitude > 1e-8f ? bladeUp.normalized : Vector3.up;
            return;
        }

        float bend = Mathf.Clamp(bendAmount, 0f, 0.85f);
        float t2 = t * t;
        float deltaU = -0.22f * bend * bend * t2 * totalBladeHeight;
        float deltaF = bend * totalBladeHeight * (0.70f * t + 0.30f * t2);
        Vector3 bentCenter = localSectionCenter + bladeUp * deltaU + bladeFwd * deltaF;

        Vector3 tangentVec = bladeUp * Mathf.Max(0.05f, 1f - 0.44f * bend * bend * t) + bladeFwd * (bend * (0.70f + 0.60f * t));
        Vector3 tangentDir = tangentVec.normalized;

        Vector3 bendSide = Vector3.Cross(bladeUp, bladeFwd);
        Vector3 safeSide = bendSide.sqrMagnitude > 1e-8f ? bendSide.normalized : Vector3.right;
        Vector3 curvedNorm = Vector3.Cross(safeSide, tangentDir).normalized;
        if (Vector3.Dot(curvedNorm, baseNormal) < 0f)
            curvedNorm = -curvedNorm;

        float clampedTwist = Mathf.Clamp(signedTwistDegrees, -135f, 135f);
        float twistRad = clampedTwist * Mathf.Deg2Rad * t;
        Vector3 rotatedLateral = RotateAroundUnitAxis(localLateralOffset, tangentDir, twistRad);
        Vector3 twistedNorm = RotateAroundUnitAxis(curvedNorm, tangentDir, twistRad).normalized;

        outPosition = bentCenter + rotatedLateral;
        outNormal = twistedNorm;
        outTangent = tangentDir;
    }

    /// <summary>
    /// Resolve os valores efetivos de curvatura e torção (com sinal determinístico) para uma folha,
    /// espelhando exatamente o cálculo de variação do shader indireto.
    /// </summary>
    public static void ResolveBladeBendAndTwist(
        BladeType type,
        float globalCurvature,
        float curvatureVariation,
        float globalTwistDegrees,
        float twistVariation,
        float clumpRandom01,
        float bladeRandom01,
        out float bendAmount,
        out float signedTwistDegrees)
    {
        bool useCustom = type != null && type.ClumpSettings.UseCustomBladeShape;
        float baseCurv = useCustom ? type.ClumpSettings.BladeCurvature : globalCurvature;
        float baseTwist = useCustom ? type.ClumpSettings.MaxTwistDegrees : globalTwistDegrees;

        float curvHash = Mathf.Repeat(bladeRandom01 * 1.73205f + clumpRandom01, 1f);
        float curvVar = Mathf.Lerp(1f - Mathf.Clamp01(curvatureVariation), 1f + Mathf.Clamp01(curvatureVariation), curvHash);
        bendAmount = Mathf.Clamp(baseCurv * curvVar, 0f, 0.85f);

        float twistHash = Mathf.Repeat(bladeRandom01 * 2.6180339f + clumpRandom01 * 1.4142135f, 1f);
        float twistSign = twistHash < 0.5f ? -1f : 1f;
        float twistVar = Mathf.Lerp(1f - Mathf.Clamp01(twistVariation), 1f + Mathf.Clamp01(twistVariation), Mathf.Repeat(twistHash * 2f, 1f));
        signedTwistDegrees = Mathf.Clamp(baseTwist * twistVar, 0f, 135f) * twistSign;
    }
}

/// <summary>
/// Construtor de malhas por chunk (caminho de compatibilidade) e fábrica de meshes de referência compartilhadas
/// por espécie, tufo (3/5/8 folhas) e nível de LOD geométrico (5/3/1 triângulos).
/// </summary>
public class GrassMeshBuilder
{
    public const int BytesPerVertexBase = 12 + 12 + 8 + 16; // Position + Normal + UV0 + Color
    public const int BytesPerVertexUV1 = 16; // Vector4 float32
    public const int BytesPerVertexUV2 = 8;  // Vector2 float32 (species LUT row V + local blade rand)
    public const int DefaultMaxRetainedVertexCapacity = 65536;

    private readonly TerrainDataProcessor _terrainProcessor;
    private readonly Transform _parentContainerTransform;
    private readonly Material _grassMaterial;

    // Listas reutilizadas entre chunks (reduz pico de alocação)
    private readonly List<Vector3> _verticesBuffer = new List<Vector3>(4096);
    private readonly List<int> _trianglesBuffer = new List<int>(8192);
    private readonly List<Vector2> _uv0Buffer = new List<Vector2>(4096);
    private readonly List<Vector4> _uv1Buffer = new List<Vector4>(4096);
    private readonly List<Vector2> _uv2Buffer = new List<Vector2>(4096);
    private readonly List<Color> _colorsBuffer = new List<Color>(4096);
    private readonly List<GrassBladeSample> _sampleBatchBuffer = new List<GrassBladeSample>(1024);

    public GrassMeshBuilder(TerrainDataProcessor terrainProcessor, Transform parentContainerTransform, Material grassMaterial)
    {
        _terrainProcessor = terrainProcessor;
        _parentContainerTransform = parentContainerTransform;
        _grassMaterial = grassMaterial;
    }

    public long EstimateReusableBuffersBytes()
    {
        return (long)_verticesBuffer.Capacity * 12L +
               (long)_trianglesBuffer.Capacity * 4L +
               (long)_uv0Buffer.Capacity * 8L +
               (long)_uv1Buffer.Capacity * 16L +
               (long)_uv2Buffer.Capacity * 8L +
               (long)_colorsBuffer.Capacity * 16L +
               (long)_sampleBatchBuffer.Capacity * 72L;
    }

    public void TrimReusableBuffers(int maxRetainedVertices = DefaultMaxRetainedVertexCapacity)
    {
        _verticesBuffer.Clear();
        _trianglesBuffer.Clear();
        _uv0Buffer.Clear();
        _uv1Buffer.Clear();
        _uv2Buffer.Clear();
        _colorsBuffer.Clear();
        _sampleBatchBuffer.Clear();

        if (_verticesBuffer.Capacity > maxRetainedVertices) _verticesBuffer.Capacity = maxRetainedVertices;
        if (_trianglesBuffer.Capacity > maxRetainedVertices * 2) _trianglesBuffer.Capacity = maxRetainedVertices * 2;
        if (_uv0Buffer.Capacity > maxRetainedVertices) _uv0Buffer.Capacity = maxRetainedVertices;
        if (_uv1Buffer.Capacity > maxRetainedVertices) _uv1Buffer.Capacity = maxRetainedVertices;
        if (_uv2Buffer.Capacity > maxRetainedVertices) _uv2Buffer.Capacity = maxRetainedVertices;
        if (_colorsBuffer.Capacity > maxRetainedVertices) _colorsBuffer.Capacity = maxRetainedVertices;
        if (_sampleBatchBuffer.Capacity > maxRetainedVertices / 4) _sampleBatchBuffer.Capacity = maxRetainedVertices / 4;
    }

    public List<GrassChunk> BuildGrassChunksList(
        int chunkSize,
        int grassDensity,
        float leafDispersion,
        List<GrassLayerConfig> grassLayersList,
        List<BladeType> bladeTypesList,
        float minTextureWeight,
        float perlinNoiseScale,
        float clumpingScale,
        float minimumAcceptableNoise,
        int maxVerticesPerChunk,
        float terrainNormalBlend,
        float minScaleMultiplier,
        float maxScaleMultiplier,
        bool hasTerrainColorMap,
        float deformationBoundsPadding,
        out GrassGenerationMetrics metrics,
        int randomSeed = 1337,
        int generationId = 1,
        bool markNoLongerReadableInRuntime = false,
        long maxMemoryBudgetBytes = 0L,
        GrassDistributionMode distributionMode = GrassDistributionMode.LegacyIndividual,
        float targetBladesPerSquareMeter = 12f,
        GrassNoiseSpaceMode noiseSpaceMode = GrassNoiseSpaceMode.NormalizedLegacy,
        float perlinWorldScaleMeters = 24f,
        float clumpingWorldScaleMeters = 12f,
        Texture2D densityMap = null,
        float bladeCurvatureStrength = 0f,
        float bladeCurvatureVariation = 0.35f,
        float bladeTwistDegrees = 0f,
        float bladeTwistVariation = 0.35f)
    {
        Stopwatch sw = Stopwatch.StartNew();

        metrics = new GrassGenerationMetrics
        {
            RequestedRenderingMode = GrassRenderingMode.ChunkMeshes,
            ActiveRenderingMode = GrassRenderingMode.ChunkMeshes,
            ActiveDistributionMode = distributionMode,
            ActiveInstanceFormat = GrassInstanceFormat.Full32Bytes,
            IsStreamingEnabled = false,
            RandomSeed = randomSeed,
            GeneratedWithColorMap = hasTerrainColorMap,
            HasLegacyMeshesWithoutUV1 = false
        };

        List<GrassChunk> generatedChunksList = new List<GrassChunk>();

        if (bladeTypesList == null || bladeTypesList.Count == 0)
        {
            UnityEngine.Debug.LogWarning("GrassMeshBuilder: Nenhum BladeType configurado. Geração abortada.");
            return generatedChunksList;
        }

        GrassDistributionSettings settings = new GrassDistributionSettings
        {
            ChunkSize = Mathf.Max(1, chunkSize),
            GrassDensity = Mathf.Max(1, grassDensity),
            TargetBladesPerSquareMeter = Mathf.Max(0.1f, targetBladesPerSquareMeter),
            DistributionMode = distributionMode,
            LeafDispersion = Mathf.Max(0f, leafDispersion),
            MinTextureWeight = minTextureWeight,
            PerlinNoiseScale = perlinNoiseScale,
            ClumpingScale = clumpingScale,
            NoiseSpaceMode = noiseSpaceMode,
            PerlinWorldScaleMeters = perlinWorldScaleMeters,
            ClumpingWorldScaleMeters = clumpingWorldScaleMeters,
            DensityMap = densityMap,
            MinimumAcceptableNoise = minimumAcceptableNoise,
            TerrainNormalBlend = terrainNormalBlend,
            MinScaleMultiplier = minScaleMultiplier,
            MaxScaleMultiplier = maxScaleMultiplier,
            HasTerrainColorMap = hasTerrainColorMap,
            Seed = randomSeed
        };

        GrassDistributionSampler sampler = new GrassDistributionSampler(_terrainProcessor, grassLayersList, bladeTypesList, settings);
        sampler.GetChunkGridDimensions(settings.ChunkSize, out int chunkCountX, out int chunkCountZ);

        // Pré-calcula layouts locais de tufos por espécie para reuso rápido
        ClumpBladeLayout[][] speciesClumpLayouts = BuildSpeciesClumpLayoutsCache(bladeTypesList, randomSeed);
        long peakBytes = 0L;

        try
        {
            for (int chunkX = 0; chunkX < chunkCountX; chunkX++)
            {
                for (int chunkZ = 0; chunkZ < chunkCountZ; chunkZ++)
                {
                    int requestedRecords = sampler.SampleChunk(chunkX, chunkZ, settings.ChunkSize, _sampleBatchBuffer, out _);
                    int requestedBlades = CountTotalBladesInBatch(_sampleBatchBuffer);
                    metrics.PotentialBlades += requestedBlades;

                    if (requestedRecords == 0)
                        continue;

                    if (maxMemoryBudgetBytes > 0L)
                    {
                        BladeType firstBlade = bladeTypesList[0];
                        int estVertsPerBlade = (firstBlade.SegmentsList != null ? firstBlade.SegmentsList.Count : 0) * 4 + 3;
                        long estChunkBytes = (long)requestedBlades * estVertsPerBlade * (BytesPerVertexBase + BytesPerVertexUV1 + BytesPerVertexUV2 + 4L);

                        if (metrics.EstimatedMeshMemoryBytes + estChunkBytes > maxMemoryBudgetBytes)
                        {
                            metrics.BudgetExceeded = true;
                            metrics.GenerationAbortedByBudget = true;
                            metrics.AbortReason = $"Orçamento de {maxMemoryBudgetBytes / (1024f * 1024f):F1} MiB atingido no chunk ({chunkX},{chunkZ}) com {metrics.ResidentBlades:N0} folhas.";
                            break;
                        }
                    }

                    BuildChunksFromSamples(
                        chunkX, chunkZ,
                        _sampleBatchBuffer,
                        bladeTypesList,
                        speciesClumpLayouts,
                        maxVerticesPerChunk,
                        hasTerrainColorMap,
                        deformationBoundsPadding,
                        generationId,
                        markNoLongerReadableInRuntime,
                        maxMemoryBudgetBytes,
                        generatedChunksList,
                        ref metrics,
                        maxPartsLimit: int.MaxValue,
                        bladeCurvatureStrength: bladeCurvatureStrength,
                        bladeCurvatureVariation: bladeCurvatureVariation,
                        bladeTwistDegrees: bladeTwistDegrees,
                        bladeTwistVariation: bladeTwistVariation
                    );

                    long currentPeak = metrics.EstimatedMeshMemoryBytes + EstimateReusableBuffersBytes();
                    if (currentPeak > peakBytes) peakBytes = currentPeak;
                }

                if (metrics.GenerationAbortedByBudget)
                    break;
            }
        }
        finally
        {
            TrimReusableBuffers();
        }

        sw.Stop();
        metrics.TotalChunks = generatedChunksList.Count;
        metrics.ResidentChunks = generatedChunksList.Count;
        metrics.VisibleChunks = generatedChunksList.Count;
        metrics.TotalBlades = metrics.ResidentBlades;
        metrics.DrawnBlades = metrics.ResidentBlades;
        metrics.DrawnClumps = metrics.ResidentClumps;
        metrics.EstimatedDrawnTriangles = metrics.TotalTriangles;
        metrics.OwnedMeshCount = generatedChunksList.Count;
        metrics.CpuStagingBufferBytes = EstimateReusableBuffersBytes();
        metrics.PeakGenerationMemoryBytes = peakBytes;
        metrics.LastGenerationTimeMs = (float)sw.Elapsed.TotalMilliseconds;

        return generatedChunksList;
    }

    /// <summary>
    /// Constrói uma prévia temporária limitada a uma região (ex.: até 32×32 m) usando o mesmo sampler e seed do campo.
    /// </summary>
    public GrassChunk BuildLocalPreviewRegion(
        GrassDistributionSampler sampler,
        List<BladeType> bladeTypesList,
        Vector3 worldCenter,
        float regionSizeMeters,
        int maxVertices,
        bool hasTerrainColorMap,
        float deformationBoundsPadding,
        int randomSeed,
        out int previewBladesCount)
    {
        previewBladesCount = 0;
        if (sampler == null || bladeTypesList == null || bladeTypesList.Count == 0)
            return null;

        float halfSize = Mathf.Clamp(regionSizeMeters, 4f, 32f) * 0.5f;
        Vector2 minLocal = _terrainProcessor.WorldToTerrainLocalXZ(worldCenter - new Vector3(halfSize, 0f, halfSize));
        Vector2 maxLocal = _terrainProcessor.WorldToTerrainLocalXZ(worldCenter + new Vector3(halfSize, 0f, halfSize));

        float cellScaleX = _terrainProcessor.TerrainSize.x > 0.0001f ? _terrainProcessor.TerrainWidth / _terrainProcessor.TerrainSize.x : 1f;
        float cellScaleZ = _terrainProcessor.TerrainSize.z > 0.0001f ? _terrainProcessor.TerrainHeight / _terrainProcessor.TerrainSize.z : 1f;

        int x0 = Mathf.Clamp(Mathf.FloorToInt(minLocal.x * cellScaleX), 0, _terrainProcessor.TerrainWidth);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(maxLocal.x * cellScaleX), x0, _terrainProcessor.TerrainWidth);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(minLocal.y * cellScaleZ), 0, _terrainProcessor.TerrainHeight);
        int z1 = Mathf.Clamp(Mathf.CeilToInt(maxLocal.y * cellScaleZ), z0, _terrainProcessor.TerrainHeight);

        sampler.SampleCellRange(x0, x1, z0, z1, _sampleBatchBuffer, out _);
        if (_sampleBatchBuffer.Count == 0)
            return null;

        ClumpBladeLayout[][] layouts = BuildSpeciesClumpLayoutsCache(bladeTypesList, randomSeed);
        GrassGenerationMetrics tempMetrics = default;
        List<GrassChunk> previewParts = new List<GrassChunk>(2);
        BuildChunksFromSamples(
            0, 0,
            _sampleBatchBuffer,
            bladeTypesList,
            layouts,
            maxVertices,
            hasTerrainColorMap,
            deformationBoundsPadding,
            generationId: -1,
            markNoLongerReadableInRuntime: false,
            maxMemoryBudgetBytes: 0L,
            outputChunks: previewParts,
            metrics: ref tempMetrics,
            maxPartsLimit: 1
        );

        GrassChunk previewChunk = previewParts.Count > 0 ? previewParts[0] : null;
        previewBladesCount = tempMetrics.ResidentBlades;
        TrimReusableBuffers();
        return previewChunk;
    }

    private static int EstimateBladeVertexCount(BladeType type, int maxSegments)
    {
        int segs = type != null && type.SegmentsList != null ? Mathf.Min(type.SegmentsList.Count, maxSegments) : 0;
        // BuildBladeRecursive emite 4 vértices por segmento (base + topo) + 3 vértices no triângulo da ponta
        return segs * 4 + 3;
    }

    private static int EstimateSampleVertexCount(
        BladeType selectedType,
        in GrassBladeSample sample,
        ClumpBladeLayout[][] speciesClumpLayouts,
        int profileIdx)
    {
        int vertsPerPrimary = EstimateBladeVertexCount(selectedType, int.MaxValue);
        if (sample.ClumpBladeCount > 1 && speciesClumpLayouts != null && profileIdx < speciesClumpLayouts.Length)
        {
            int primaryVerts = speciesClumpLayouts[profileIdx].Length * vertsPerPrimary;
            GrassRootFillSettings rf = selectedType.ClumpSettings.RootFill;
            int fillVerts = (rf.Enabled && rf.MaxFillBlades > 0) ? rf.MaxFillBlades * 3 : 0;
            return primaryVerts + fillVerts;
        }
        return vertsPerPrimary;
    }

    public static int ComputeMaxSingleClumpVertexCount(List<BladeType> bladeTypesList)
    {
        if (bladeTypesList == null || bladeTypesList.Count == 0)
            return 64;

        int maxVerts = 64;
        for (int i = 0; i < bladeTypesList.Count; i++)
        {
            BladeType bt = bladeTypesList[i];
            if (bt == null) continue;
            int vertsPerBlade = EstimateBladeVertexCount(bt, int.MaxValue);
            int primary = Mathf.Max(1, bt.ClumpSettings.BladesPerClump) * vertsPerBlade;
            GrassRootFillSettings rf = bt.ClumpSettings.RootFill;
            int fill = (rf.Enabled && rf.MaxFillBlades > 0) ? rf.MaxFillBlades * 3 : 0;
            maxVerts = Mathf.Max(maxVerts, primary + fill);
        }
        return maxVerts;
    }

    /// <summary>
    /// Emite todas as amostras de um chunk dividindo automaticamente em múltiplas submalhas válidas
    /// sempre que o limite de vértices (maxVerticesPerChunk) seria ultrapassado, garantindo 0 células/tufos truncados
    /// e ajustando automaticamente o limite mínimo caso seja menor que o maior tufo configurado.
    /// </summary>
    private void BuildChunksFromSamples(
        int chunkX,
        int chunkZ,
        List<GrassBladeSample> samples,
        List<BladeType> bladeTypesList,
        ClumpBladeLayout[][] speciesClumpLayouts,
        int maxVerticesPerChunk,
        bool hasTerrainColorMap,
        float deformationBoundsPadding,
        int generationId,
        bool markNoLongerReadableInRuntime,
        long maxMemoryBudgetBytes,
        List<GrassChunk> outputChunks,
        ref GrassGenerationMetrics metrics,
        int maxPartsLimit = int.MaxValue,
        float bladeCurvatureStrength = 0f,
        float bladeCurvatureVariation = 0.35f,
        float bladeTwistDegrees = 0f,
        float bladeTwistVariation = 0.35f)
    {
        int minRequiredForLargestClump = ComputeMaxSingleClumpVertexCount(bladeTypesList);
        int safeMaxVertices = Mathf.Max(64, maxVerticesPerChunk, minRequiredForLargestClump);
        if (maxVerticesPerChunk < minRequiredForLargestClump)
        {
            UnityEngine.Debug.LogWarning(
                $"GrassMeshBuilder: maxVerticesPerChunk ({maxVerticesPerChunk}) era menor que o maior tufo configurado ({minRequiredForLargestClump} vértices); ajustado para {safeMaxVertices}.");
        }
        int speciesCount = Mathf.Max(1, bladeTypesList.Count);
        int partIndex = 0;

        _verticesBuffer.Clear();
        _trianglesBuffer.Clear();
        _uv0Buffer.Clear();
        _uv1Buffer.Clear();
        _uv2Buffer.Clear();
        _colorsBuffer.Clear();

        Vector3 chunkCenterAccumulator = Vector3.zero;
        int emittedBlades = 0;
        int emittedClumps = 0;

        void FlushCurrentPart(ref GrassGenerationMetrics m)
        {
            if (_verticesBuffer.Count == 0 || emittedBlades == 0)
                return;

            Vector3 chunkCenterPosition = chunkCenterAccumulator / emittedBlades;
            int vertexCount = _verticesBuffer.Count;
            int indexCount = _trianglesBuffer.Count;
            int bytesPerIndex = vertexCount > 65000 ? 4 : 2;

            m.ResidentBlades += emittedBlades;
            m.ResidentClumps += emittedClumps;
            m.TotalVertices += vertexCount;
            m.TotalTriangles += indexCount / 3;
            m.EstimatedUV1MemoryBytes += (long)vertexCount * BytesPerVertexUV1;
            m.EstimatedMeshMemoryBytes += (long)vertexCount * (BytesPerVertexBase + BytesPerVertexUV1 + BytesPerVertexUV2) + (long)indexCount * bytesPerIndex;

            GrassChunk partChunk = CreateChunkGameObject(
                chunkX, chunkZ, partIndex,
                emittedBlades,
                chunkCenterPosition,
                deformationBoundsPadding,
                generationId,
                hasTerrainColorMap,
                markNoLongerReadableInRuntime
            );
            outputChunks.Add(partChunk);
            partIndex++;

            _verticesBuffer.Clear();
            _trianglesBuffer.Clear();
            _uv0Buffer.Clear();
            _uv1Buffer.Clear();
            _uv2Buffer.Clear();
            _colorsBuffer.Clear();
            chunkCenterAccumulator = Vector3.zero;
            emittedBlades = 0;
            emittedClumps = 0;
        }

        for (int i = 0; i < samples.Count; i++)
        {
            GrassBladeSample sample = samples[i];
            int profileIdx = Mathf.Clamp(sample.BladeTypeIndex, 0, bladeTypesList.Count - 1);
            BladeType selectedType = bladeTypesList[profileIdx];
            float speciesRowV = (profileIdx + 0.5f) / speciesCount;

            int vertsNeeded = EstimateSampleVertexCount(selectedType, in sample, speciesClumpLayouts, profileIdx);

            // Divide a malha ANTES de ultrapassar safeMaxVertices, preservando o tufo/célula inteiro sem truncar
            if (_verticesBuffer.Count > 0 && _verticesBuffer.Count + vertsNeeded > safeMaxVertices)
            {
                if (partIndex + 1 >= maxPartsLimit)
                {
                    metrics.TruncatedBladesByVertexLimit += Mathf.Max(1, sample.ClumpBladeCount);
                    continue;
                }

                FlushCurrentPart(ref metrics);

                if (maxMemoryBudgetBytes > 0L && metrics.EstimatedMeshMemoryBytes >= maxMemoryBudgetBytes)
                {
                    metrics.BudgetExceeded = true;
                    metrics.GenerationAbortedByBudget = true;
                    metrics.AbortReason = $"Orçamento de {maxMemoryBudgetBytes / (1024f * 1024f):F1} MiB atingido no chunk ({chunkX},{chunkZ}) parte {partIndex}.";
                    return;
                }
            }

            if (sample.ClumpBladeCount > 1 && speciesClumpLayouts != null && profileIdx < speciesClumpLayouts.Length)
            {
                ClumpBladeLayout[] clumpLayout = speciesClumpLayouts[profileIdx];
                float radiusRatio = selectedType.ClumpSettings.ClumpRadius > 0.0001f
                    ? (sample.EffectiveClumpRadius / selectedType.ClumpSettings.ClumpRadius)
                    : 1f;

                int bladesAddedInClump = 0;
                for (int b = 0; b < clumpLayout.Length; b++)
                {
                    ClumpBladeLayout bl = clumpLayout[b];
                    Vector3 worldOffset = sample.FinalRotation * (bl.LocalRootOffset * (sample.Scale * radiusRatio));
                    Vector3 bladeRootWorld = sample.RootWorldPosition + worldOffset;
                    // Ancora cada folha do tufo na superfície local do terreno
                    if (_terrainProcessor.IsInsideTerrainXZ(bladeRootWorld))
                    {
                        bladeRootWorld.y = _terrainProcessor.GetSampledHeight(bladeRootWorld);
                    }

                    Quaternion bladeRot = sample.FinalRotation * bl.LocalRotation;
                    float bladeScale = sample.Scale * bl.LocalScale;
                    GrassBladeDeformationUtility.ResolveBladeBendAndTwist(
                        selectedType, bladeCurvatureStrength, bladeCurvatureVariation, bladeTwistDegrees, bladeTwistVariation,
                        sample.BladeRandom01, bl.LocalRandom01, out float bendAmt, out float signedTwistDeg);

                    BuildBladeGeometry(
                        _verticesBuffer, _trianglesBuffer, _uv0Buffer, _uv1Buffer, _uv2Buffer, _colorsBuffer,
                        bladeRootWorld, sample.BladeRandom01, speciesRowV, bl.LocalRandom01,
                        bladeRot, sample.BaseColor, bladeScale, selectedType, maxSegments: int.MaxValue,
                        widthScale: bl.WidthScale,
                        bendAmount: bendAmt, signedTwistDegrees: signedTwistDeg
                    );

                    chunkCenterAccumulator += bladeRootWorld;
                    emittedBlades++;
                    bladesAddedInClump++;
                }

                // Preenchimento fixo opcional de raízes em ChunkMeshes (1 triângulo por folha curta, ancorado na superfície)
                GrassRootFillSettings rf = selectedType.ClumpSettings.RootFill;
                if (rf.Enabled && rf.MaxFillBlades > 0 && bladesAddedInClump > 0)
                {
                    ClumpBladeLayout[] fillLayout = GrassDistributionSampler.ComputeClumpFillBladeLayouts(
                        selectedType.ClumpSettings, rf.MaxFillBlades, variantSeed: profileIdx * 31);
                    for (int f = 0; f < fillLayout.Length; f++)
                    {
                        ClumpBladeLayout fl = fillLayout[f];
                        Vector3 worldOffset = sample.FinalRotation * (fl.LocalRootOffset * (sample.Scale * radiusRatio));
                        Vector3 fillRootWorld = sample.RootWorldPosition + worldOffset;
                        if (_terrainProcessor.IsInsideTerrainXZ(fillRootWorld))
                        {
                            fillRootWorld.y = _terrainProcessor.GetSampledHeight(fillRootWorld);
                        }

                        Quaternion fillRot = sample.FinalRotation * fl.LocalRotation;
                        float fillHeightScale = sample.Scale * fl.LocalScale;
                        BuildBladeGeometry(
                            _verticesBuffer, _trianglesBuffer, _uv0Buffer, _uv1Buffer, _uv2Buffer, _colorsBuffer,
                            fillRootWorld, sample.BladeRandom01, speciesRowV, fl.LocalRandom01,
                            fillRot, sample.BaseColor, fillHeightScale, selectedType, maxSegments: 0, widthScale: fl.WidthScale
                        );
                    }
                }

                if (bladesAddedInClump > 0)
                    emittedClumps++;
            }
            else
            {
                Quaternion bladeRot = sample.FinalRotation;
                if (speciesClumpLayouts != null && profileIdx < speciesClumpLayouts.Length && speciesClumpLayouts[profileIdx].Length > 0)
                {
                    // Aplica inclinação individual também em perfis de 1 folha para paridade exata com IndirectInstanced
                    bladeRot = sample.FinalRotation * speciesClumpLayouts[profileIdx][0].LocalRotation;
                }

                GrassBladeDeformationUtility.ResolveBladeBendAndTwist(
                    selectedType, bladeCurvatureStrength, bladeCurvatureVariation, bladeTwistDegrees, bladeTwistVariation,
                    sample.BladeRandom01, sample.BladeRandom01, out float singleBendAmt, out float singleTwistDeg);

                BuildBladeGeometry(
                    _verticesBuffer, _trianglesBuffer, _uv0Buffer, _uv1Buffer, _uv2Buffer, _colorsBuffer,
                    sample.RootWorldPosition, sample.BladeRandom01, speciesRowV, sample.BladeRandom01,
                    bladeRot, sample.BaseColor, sample.Scale, selectedType, maxSegments: int.MaxValue,
                    bendAmount: singleBendAmt, signedTwistDegrees: singleTwistDeg
                );

                chunkCenterAccumulator += sample.RootWorldPosition;
                emittedBlades++;
                emittedClumps++;
            }
        }

        FlushCurrentPart(ref metrics);
    }

    /// <summary>
    /// Constrói uma mesh de referência compartilhada para um perfil BladeType (1 folha, LOD 0).
    /// </summary>
    public static Mesh BuildSharedReferenceBladeMesh(BladeType type, string meshName = "GrassReferenceBladeMesh")
    {
        return BuildSharedLodReferenceMesh(type, geometryTier: 0, clumpBladeCount: 1, variantSeed: 0, meshName: meshName);
    }

    /// <summary>
    /// Constrói uma mesh de referência compartilhada para uma espécie, nível de LOD geométrico
    /// (0 = 5 triângulos / 2 segs, 1 = 3 triângulos / 1 seg, 2 = 1 triângulo / 0 segs), contagem de folhas principais
    /// e contagem opcional de folhas curtas de preenchimento de raiz (1 triângulo cada).
    /// UV1.xyz = raiz local da folha relativa ao pivô do tufo; UV1.w = identidade local estável.
    /// UV2 = (isFillBlade, windResponseScale, outgoingShrinkStartDist, outgoingShrinkEndDist) — custo zero nos registros GPU de 16/32 B.
    /// </summary>
    public static int ResolveSegmentsForGeometryTier(BladeType type, int geometryTier)
    {
        int totalSegments = type != null && type.SegmentsList != null ? type.SegmentsList.Count : 0;
        if (geometryTier <= 0)
            return totalSegments; // LOD 0 preserva 100% dos segmentos configurados no perfil (paridade exata com ChunkMeshes)
        if (geometryTier == 1)
            return totalSegments > 0 ? Mathf.Max(1, (totalSegments + 1) / 2) : 0;
        return 0; // Tier 2+: silhueta simples de 1 triângulo
    }

    public static Mesh BuildSharedLodReferenceMesh(
        BladeType type,
        int geometryTier,
        int clumpBladeCount,
        int variantSeed = 0,
        string meshName = "GrassLodReferenceMesh",
        int fillBladeCount = 0,
        int nextBandPrimaryCount = -1,
        int nextBandFillCount = -1,
        float shrinkStartDist = 99999f,
        float shrinkEndDist = 99999f,
        float bakedCurvatureStrength = 0f,
        float bakedSignedTwistDegrees = 0f)
    {
        int maxSegments = ResolveSegmentsForGeometryTier(type, geometryTier);
        int safePrimary = Mathf.Max(1, clumpBladeCount);
        int safeFill = Mathf.Max(0, fillBladeCount);

        List<Vector3> verts = new List<Vector3>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<int> tris = new List<int>(safePrimary * (maxSegments * 6 + 3) + safeFill * 3);
        List<Vector2> uv0 = new List<Vector2>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Vector4> uv1 = new List<Vector4>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Vector2> uv2Unused = new List<Vector2>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Vector4> uv2RefMeta = new List<Vector4>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Vector4> uv3Lateral = new List<Vector4>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Vector4> uv4CurveFrame = new List<Vector4>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Vector2> uv5MorphRatios = new List<Vector2>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);
        List<Color> cols = new List<Color>(safePrimary * (maxSegments * 4 + 3) + safeFill * 3);

        // 1. Folhas principais (ordem determinística preservando silhueta para subconjuntos aninhados)
        if (safePrimary == 1 && type.ClumpSettings.BladesPerClump <= 1)
        {
            ClumpBladeLayout singleLayout = GrassDistributionSampler.ComputeClumpBladeLayouts(
                type.ClumpSettings, variantSeed, primaryOverrideCount: 1)[0];
            int vStart = verts.Count;
            BuildBladeGeometry(
                verts, tris, uv0, uv1, uv2Unused, cols,
                singleLayout.LocalRootOffset, singleLayout.LocalRandom01, 0.5f, singleLayout.LocalRandom01,
                singleLayout.LocalRotation, Color.white, singleLayout.LocalScale, type, maxSegments,
                widthScale: singleLayout.WidthScale, uv3LateralList: uv3Lateral, uv4CurveFrameList: uv4CurveFrame,
                bendAmount: bakedCurvatureStrength, signedTwistDegrees: bakedSignedTwistDegrees,
                uv5MorphList: uv5MorphRatios
            );
            Vector4 meta = new Vector4(0f, 1f, 99999f, 99999f);
            for (int v = vStart; v < verts.Count; v++) uv2RefMeta.Add(meta);
        }
        else
        {
            ClumpBladeLayout[] layout = GrassDistributionSampler.ComputeClumpBladeLayouts(
                type.ClumpSettings, variantSeed, primaryOverrideCount: safePrimary);

            for (int b = 0; b < layout.Length; b++)
            {
                ClumpBladeLayout bl = layout[b];
                int vStart = verts.Count;
                float bTwist = bakedSignedTwistDegrees != 0f
                    ? (b % 2 == 0 ? bakedSignedTwistDegrees : -bakedSignedTwistDegrees)
                    : 0f;
                BuildBladeGeometry(
                    verts, tris, uv0, uv1, uv2Unused, cols,
                    bl.LocalRootOffset, bl.LocalRandom01, 0.5f, bl.LocalRandom01,
                    bl.LocalRotation, Color.white, bl.LocalScale, type, maxSegments,
                    widthScale: bl.WidthScale, uv3LateralList: uv3Lateral, uv4CurveFrameList: uv4CurveFrame,
                    bendAmount: bakedCurvatureStrength, signedTwistDegrees: bTwist,
                    uv5MorphList: uv5MorphRatios
                );

                bool willDrop = nextBandPrimaryCount > 0 && b >= nextBandPrimaryCount && shrinkEndDist > shrinkStartDist;
                Vector4 meta = new Vector4(
                    0f,
                    bl.WindResponseScale,
                    willDrop ? shrinkStartDist : 99999f,
                    willDrop ? shrinkEndDist : 99999f
                );
                for (int v = vStart; v < verts.Count; v++) uv2RefMeta.Add(meta);
            }
        }

        // 2. Folhas curtas de preenchimento de raiz (1 triângulo cada, vento reduzido, saída suavizada nas janelas de LOD)
        if (safeFill > 0)
        {
            ClumpBladeLayout[] fillLayouts = GrassDistributionSampler.ComputeClumpFillBladeLayouts(
                type.ClumpSettings, safeFill, variantSeed);

            for (int f = 0; f < fillLayouts.Length; f++)
            {
                ClumpBladeLayout fl = fillLayouts[f];
                int vStart = verts.Count;
                BuildBladeGeometry(
                    verts, tris, uv0, uv1, uv2Unused, cols,
                    fl.LocalRootOffset, fl.LocalRandom01, 0.5f, fl.LocalRandom01,
                    fl.LocalRotation, Color.white, fl.LocalScale, type, maxSegments: 0,
                    widthScale: fl.WidthScale, uv3LateralList: uv3Lateral, uv4CurveFrameList: uv4CurveFrame,
                    uv5MorphList: uv5MorphRatios
                );

                bool willDrop = nextBandFillCount >= 0 && f >= nextBandFillCount && shrinkEndDist > shrinkStartDist;
                Vector4 meta = new Vector4(
                    1f,
                    fl.WindResponseScale,
                    willDrop ? shrinkStartDist : 99999f,
                    willDrop ? shrinkEndDist : 99999f
                );
                for (int v = vStart; v < verts.Count; v++) uv2RefMeta.Add(meta);
            }
        }

        Mesh mesh = new Mesh
        {
            name = meshName
        };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetUVs(0, uv0);
        mesh.SetUVs(1, uv1);           // UV1.xyz = raiz local da folha relativa ao pivô do tufo; UV1.w = identidade local
        mesh.SetUVs(2, uv2RefMeta);    // UV2 = (isFillBlade, windResponseScale, shrinkStartDist, shrinkEndDist)
        mesh.SetUVs(3, uv3Lateral);    // UV3 = (lateralOffset.xyz, isSegmented)
        mesh.SetUVs(4, uv4CurveFrame); // UV4 = (bladeForwardDir.xyz, totalBladeHeight)
        mesh.SetUVs(5, uv5MorphRatios); // UV5 = (ratioToTier1Edge, ratioToTier2Edge) para geomorphing geométrico completo
        mesh.SetColors(cols);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static ClumpBladeLayout[][] BuildSpeciesClumpLayoutsCache(List<BladeType> bladeTypesList, int seed)
    {
        ClumpBladeLayout[][] cache = new ClumpBladeLayout[bladeTypesList.Count][];
        for (int i = 0; i < bladeTypesList.Count; i++)
        {
            cache[i] = bladeTypesList[i] != null
                ? GrassDistributionSampler.ComputeClumpBladeLayouts(bladeTypesList[i].ClumpSettings, seed + i * 31)
                : GrassDistributionSampler.ComputeClumpBladeLayouts(null, seed);
        }
        return cache;
    }

    private static int CountTotalBladesInBatch(List<GrassBladeSample> batch)
    {
        int sum = 0;
        for (int i = 0; i < batch.Count; i++)
        {
            sum += Mathf.Max(1, batch[i].ClumpBladeCount);
        }
        return sum;
    }

    /// <summary>
    /// Calcula as razões exatas de projeção lateral (ratioToTier1, ratioToTier2) que projetam um vértice
    /// intermediário da malha detalhada sobre as arestas exatas das malhas simplificadas LOD 1 (3 tri) e LOD 2 (1 tri).
    /// </summary>
    public static Vector2 ComputeTargetMorphRatios(
        float height01,
        float currentWidth,
        float originalBaseWidth,
        float effectiveWidthScale,
        BladeType type)
    {
        float h = Mathf.Clamp01(height01);
        float wTier2 = originalBaseWidth * (1f - h);
        float wTier1 = wTier2;

        if (type != null && type.SegmentsList != null && type.SegmentsList.Count >= 1)
        {
            BladeSegment seg0 = type.SegmentsList[0];
            float h1 = Mathf.Clamp(seg0.HeightPercentage, 0.01f, 0.99f);
            float w1 = Mathf.Max(0f, seg0.TopVerticesDistance * effectiveWidthScale);
            wTier1 = h <= h1
                ? Mathf.Lerp(originalBaseWidth, w1, h / h1)
                : Mathf.Lerp(w1, 0f, (h - h1) / (1f - h1));
        }

        if (currentWidth <= 1e-5f)
            return Vector2.one;

        return new Vector2(
            Mathf.Clamp(wTier1 / currentWidth, 0f, 4f),
            Mathf.Clamp(wTier2 / currentWidth, 0f, 4f)
        );
    }

    private static void BuildBladeGeometry(
        List<Vector3> verticesList, List<int> trianglesList,
        List<Vector2> uvsList, List<Vector4> uv1List, List<Vector2> uv2List, List<Color> colorsList,
        Vector3 rootPosition, float stableBladeRandom, float speciesRowV, float localBladeRand,
        Quaternion rotation, Color baseColor, float scale, BladeType type, int maxSegments,
        float widthScale = 1f,
        List<Vector4> uv3LateralList = null,
        List<Vector4> uv4CurveFrameList = null,
        float bendAmount = 0f,
        float signedTwistDegrees = 0f,
        List<Vector2> uv5MorphList = null)
    {
        Color.RGBToHSV(baseColor, out float hue, out float saturation, out float brightnessValue);

        Vector4 rootData = new Vector4(rootPosition.x, rootPosition.y, rootPosition.z, stableBladeRandom);
        Vector2 speciesUv = new Vector2(speciesRowV, localBladeRand);
        int baseVertexIndex = verticesList.Count;
        float effectiveWidthScale = Mathf.Max(0.01f, scale) * Mathf.Max(0.1f, widthScale);
        float totalBladeHeight = Mathf.Max(0.001f, type.BladeSize.y * scale);
        float originalBaseWidth = Mathf.Max(0.0001f, type.BladeSize.x * effectiveWidthScale);
        int effectiveSegmentCount = type.SegmentsList != null ? Mathf.Min(type.SegmentsList.Count, maxSegments) : 0;
        float isSegmentedFlag = effectiveSegmentCount > 0 ? 1f : 0f;
        Vector3 bladeForward = rotation * Vector3.forward;
        Vector4 curveFrame = new Vector4(bladeForward.x, bladeForward.y, bladeForward.z, totalBladeHeight);

        BuildBladeRecursive(
            verticesList, trianglesList, uvsList, uv1List, uv2List, colorsList,
            uv3LateralList, uv4CurveFrameList, uv5MorphList, isSegmentedFlag, curveFrame,
            baseVertexIndex, rootPosition, rootData, speciesUv, rotation,
            hue, saturation, brightnessValue,
            0, effectiveSegmentCount, originalBaseWidth, 0f, 0f, totalBladeHeight, originalBaseWidth, effectiveWidthScale,
            bendAmount, signedTwistDegrees, type
        );
    }

    private static Vector3 DeformBladeLocalPoint(
        float lateralX,
        float sectionY,
        float totalBladeHeight,
        bool isSegmented,
        float bendAmount,
        float signedTwistDegrees)
    {
        if (!isSegmented || (bendAmount <= 1e-5f && Mathf.Abs(signedTwistDegrees) <= 1e-4f))
            return new Vector3(lateralX, sectionY, 0f);

        float height01 = totalBladeHeight > 1e-4f ? Mathf.Clamp01(sectionY / totalBladeHeight) : 0f;
        GrassBladeDeformationUtility.EvaluateSectionDeformation(
            new Vector3(0f, sectionY, 0f),
            new Vector3(lateralX, 0f, 0f),
            Vector3.up,
            Vector3.forward,
            Vector3.back,
            height01,
            totalBladeHeight,
            isSegmented: true,
            bendAmount: bendAmount,
            signedTwistDegrees: signedTwistDegrees,
            out Vector3 deformedPos,
            out _,
            out _
        );
        return deformedPos;
    }

    private static void BuildBladeRecursive(
        List<Vector3> verticesList, List<int> trianglesList,
        List<Vector2> uvsList, List<Vector4> uv1List, List<Vector2> uv2List, List<Color> colorsList,
        List<Vector4> uv3LateralList, List<Vector4> uv4CurveFrameList, List<Vector2> uv5MorphList, float isSegmentedFlag, Vector4 curveFrame,
        int baseVertexIndex, Vector3 rootPosition, Vector4 rootData, Vector2 speciesUv, Quaternion rotation,
        float hue, float saturation, float brightnessValue,
        int segmentIndex, int effectiveSegmentCount, float baseWidth, float baseHeight,
        float accumHeightPercent, float totalBladeHeight, float originalBaseWidth, float effectiveWidthScale,
        float bendAmount, float signedTwistDegrees, BladeType type)
    {
        bool isSeg = isSegmentedFlag > 0.5f;
        Vector3 baseLeftVertex = DeformBladeLocalPoint(-baseWidth * 0.5f, baseHeight, totalBladeHeight, isSeg, bendAmount, signedTwistDegrees);
        Vector3 baseRightVertex = DeformBladeLocalPoint(baseWidth * 0.5f, baseHeight, totalBladeHeight, isSeg, bendAmount, signedTwistDegrees);

        verticesList.Add(rootPosition + rotation * baseLeftVertex);
        verticesList.Add(rootPosition + rotation * baseRightVertex);
        uv1List.Add(rootData);
        uv1List.Add(rootData);
        uv2List.Add(speciesUv);
        uv2List.Add(speciesUv);
        if (uv3LateralList != null)
        {
            Vector3 latL = rotation * new Vector3(-baseWidth * 0.5f, 0f, 0f);
            Vector3 latR = rotation * new Vector3(baseWidth * 0.5f, 0f, 0f);
            uv3LateralList.Add(new Vector4(latL.x, latL.y, latL.z, isSegmentedFlag));
            uv3LateralList.Add(new Vector4(latR.x, latR.y, latR.z, isSegmentedFlag));
        }
        if (uv4CurveFrameList != null)
        {
            uv4CurveFrameList.Add(curveFrame);
            uv4CurveFrameList.Add(curveFrame);
        }

        float vertexHeightNormalized = Mathf.Clamp01(baseHeight / totalBladeHeight);
        if (uv5MorphList != null)
        {
            Vector2 baseMorph = ComputeTargetMorphRatios(vertexHeightNormalized, baseWidth, originalBaseWidth, effectiveWidthScale, type);
            uv5MorphList.Add(baseMorph);
            uv5MorphList.Add(baseMorph);
        }
        float baseVertexBrightness = type.HasGradient
            ? Mathf.Lerp(type.BaseBrightness, type.TipBrightness, vertexHeightNormalized)
            : 1f;

        const float ambientOcclusionIntensity = 0.3f;
        if (baseHeight < totalBladeHeight * 0.2f)
        {
            float ambientOcclusionFactor = Mathf.Lerp(1f - ambientOcclusionIntensity, 1f, baseHeight / (totalBladeHeight * 0.2f));
            baseVertexBrightness *= ambientOcclusionFactor;
        }

        Color vertexColor = Color.HSVToRGB(hue, saturation, Mathf.Clamp01(brightnessValue * baseVertexBrightness));
        vertexColor.a = vertexHeightNormalized;

        colorsList.Add(vertexColor);
        colorsList.Add(vertexColor);

        float leftUv = Mathf.Clamp01(0.5f - (baseWidth / originalBaseWidth) * 0.5f);
        float rightUv = Mathf.Clamp01(0.5f + (baseWidth / originalBaseWidth) * 0.5f);
        uvsList.Add(new Vector2(leftUv, accumHeightPercent));
        uvsList.Add(new Vector2(rightUv, accumHeightPercent));

        int currentBaseVertexIndex = verticesList.Count - 2;

        if (segmentIndex >= effectiveSegmentCount)
        {
            Vector3 tipVertex = DeformBladeLocalPoint(0f, totalBladeHeight, totalBladeHeight, isSeg, bendAmount, signedTwistDegrees);
            verticesList.Add(rootPosition + rotation * tipVertex);
            uv1List.Add(rootData);
            uv2List.Add(speciesUv);
            if (uv3LateralList != null)
                uv3LateralList.Add(new Vector4(0f, 0f, 0f, isSegmentedFlag));
            if (uv4CurveFrameList != null)
                uv4CurveFrameList.Add(curveFrame);
            if (uv5MorphList != null)
                uv5MorphList.Add(Vector2.one);

            float tipBrightness = type.HasGradient ? type.TipBrightness : 1f;
            Color tipColor = Color.HSVToRGB(hue, saturation, Mathf.Clamp01(brightnessValue * tipBrightness));
            tipColor.a = 1f;

            colorsList.Add(tipColor);
            uvsList.Add(new Vector2(0.5f, 1f));

            int tipIndex = verticesList.Count - 1;
            trianglesList.Add(currentBaseVertexIndex);
            trianglesList.Add(tipIndex);
            trianglesList.Add(currentBaseVertexIndex + 1);

            return;
        }

        BladeSegment currentSegment = type.SegmentsList[segmentIndex];
        float topWidth = Mathf.Max(0f, currentSegment.TopVerticesDistance * effectiveWidthScale);
        float newAccumHeightPercent = Mathf.Min(1f, accumHeightPercent + currentSegment.HeightPercentage);
        float topHeight = totalBladeHeight * newAccumHeightPercent;

        Vector3 topLeftVertex = DeformBladeLocalPoint(-topWidth * 0.5f, topHeight, totalBladeHeight, isSeg, bendAmount, signedTwistDegrees);
        Vector3 topRightVertex = DeformBladeLocalPoint(topWidth * 0.5f, topHeight, totalBladeHeight, isSeg, bendAmount, signedTwistDegrees);

        verticesList.Add(rootPosition + rotation * topLeftVertex);
        verticesList.Add(rootPosition + rotation * topRightVertex);
        uv1List.Add(rootData);
        uv1List.Add(rootData);
        uv2List.Add(speciesUv);
        uv2List.Add(speciesUv);
        if (uv3LateralList != null)
        {
            Vector3 topLatL = rotation * new Vector3(-topWidth * 0.5f, 0f, 0f);
            Vector3 topLatR = rotation * new Vector3(topWidth * 0.5f, 0f, 0f);
            uv3LateralList.Add(new Vector4(topLatL.x, topLatL.y, topLatL.z, isSegmentedFlag));
            uv3LateralList.Add(new Vector4(topLatR.x, topLatR.y, topLatR.z, isSegmentedFlag));
        }
        if (uv4CurveFrameList != null)
        {
            uv4CurveFrameList.Add(curveFrame);
            uv4CurveFrameList.Add(curveFrame);
        }

        float vertexHeightNormalizedTop = Mathf.Clamp01(topHeight / totalBladeHeight);
        if (uv5MorphList != null)
        {
            Vector2 topMorph = ComputeTargetMorphRatios(vertexHeightNormalizedTop, topWidth, originalBaseWidth, effectiveWidthScale, type);
            uv5MorphList.Add(topMorph);
            uv5MorphList.Add(topMorph);
        }
        float topVertexBrightness = type.HasGradient
            ? Mathf.Lerp(type.BaseBrightness, type.TipBrightness, vertexHeightNormalizedTop)
            : 1f;

        Color topColor = Color.HSVToRGB(hue, saturation, Mathf.Clamp01(brightnessValue * topVertexBrightness));
        topColor.a = vertexHeightNormalizedTop;

        colorsList.Add(topColor);
        colorsList.Add(topColor);

        float topLeftUv = Mathf.Clamp01(0.5f - (topWidth / originalBaseWidth) * 0.5f);
        float topRightUv = Mathf.Clamp01(0.5f + (topWidth / originalBaseWidth) * 0.5f);
        uvsList.Add(new Vector2(topLeftUv, newAccumHeightPercent));
        uvsList.Add(new Vector2(topRightUv, newAccumHeightPercent));

        int topVertexIndex = verticesList.Count - 2;

        trianglesList.Add(currentBaseVertexIndex);
        trianglesList.Add(topVertexIndex);
        trianglesList.Add(currentBaseVertexIndex + 1);

        trianglesList.Add(topVertexIndex);
        trianglesList.Add(topVertexIndex + 1);
        trianglesList.Add(currentBaseVertexIndex + 1);

        BuildBladeRecursive(
            verticesList, trianglesList, uvsList, uv1List, uv2List, colorsList,
            uv3LateralList, uv4CurveFrameList, uv5MorphList, isSegmentedFlag, curveFrame,
            baseVertexIndex, rootPosition, rootData, speciesUv, rotation,
            hue, saturation, brightnessValue,
            segmentIndex + 1, effectiveSegmentCount, topWidth, topHeight,
            newAccumHeightPercent, totalBladeHeight, originalBaseWidth, effectiveWidthScale,
            bendAmount, signedTwistDegrees, type
        );
    }

    private GrassChunk CreateChunkGameObject(
        int gridX, int gridZ, int partIndex,
        int bladeCount,
        Vector3 centerPosition,
        float deformationBoundsPadding,
        int generationId,
        bool generatedWithColorMap,
        bool markNoLongerReadableInRuntime)
    {
        string suffix = partIndex > 0 ? $"_Part{partIndex}" : string.Empty;
        GameObject chunkObject = new GameObject($"GrassChunk_{gridX}_{gridZ}{suffix}");
        chunkObject.transform.SetParent(_parentContainerTransform, worldPositionStays: false);
        chunkObject.transform.position = centerPosition;
        chunkObject.transform.rotation = Quaternion.identity;
        chunkObject.transform.localScale = Vector3.one;

        Mesh chunkMesh = new Mesh
        {
            name = $"GrassMesh_{gridX}_{gridZ}{suffix}"
        };

        int vertexCount = _verticesBuffer.Count;
        if (vertexCount > 65000)
            chunkMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

        for (int i = 0; i < vertexCount; i++)
        {
            _verticesBuffer[i] -= centerPosition;

            Vector4 rootData = _uv1Buffer[i];
            rootData.x -= centerPosition.x;
            rootData.y -= centerPosition.y;
            rootData.z -= centerPosition.z;
            _uv1Buffer[i] = rootData;
        }

        chunkMesh.SetVertices(_verticesBuffer);
        chunkMesh.SetTriangles(_trianglesBuffer, 0);
        chunkMesh.SetUVs(0, _uv0Buffer);
        chunkMesh.SetUVs(1, _uv1Buffer);
        chunkMesh.SetUVs(2, _uv2Buffer);
        chunkMesh.SetColors(_colorsBuffer);
        chunkMesh.RecalculateNormals();
        chunkMesh.RecalculateBounds();

        GrassCullingSystem.ApplyDeformationBoundsMargin(chunkMesh, deformationBoundsPadding);

        if (markNoLongerReadableInRuntime && Application.isPlaying)
        {
            chunkMesh.UploadMeshData(markNoLongerReadable: true);
        }

        MeshFilter meshFilter = chunkObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = chunkMesh;

        MeshRenderer meshRenderer = chunkObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = _grassMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = true;

        GrassChunkOwnedMeshTag ownershipTag = chunkObject.AddComponent<GrassChunkOwnedMeshTag>();
        ownershipTag.Initialize(
            ownsMeshInstance: true,
            layoutVersion: GrassChunkOwnedMeshTag.CurrentLayoutVersion,
            bladeCount: bladeCount,
            generationId: generationId,
            generatedWithColorMap: generatedWithColorMap
        );

        return new GrassChunk(
            chunkObject,
            meshRenderer,
            meshRenderer.bounds,
            centerPosition,
            meshFilter,
            vertexCount,
            hasRootUV1: true,
            bladeCount: bladeCount,
            layoutVersion: GrassChunkOwnedMeshTag.CurrentLayoutVersion,
            ownershipTag: ownershipTag
        );
    }
}
