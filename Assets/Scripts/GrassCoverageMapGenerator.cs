using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

/// <summary>
/// Gera e atualiza por região o mapa permanente de cobertura do campo (RGBA32 linear, sem mipmaps)
/// e o mapa auxiliar opcional de cor média ponderada da vegetação (RGBA32 sRGB) para integração
/// contínua entre terreno e grama (Etapa 3 de plano-campo-continuo.md).
///
/// Canais do Coverage Map (RGBA32 linear):
///   R = fração coberta calibrada pela área projetada dos tufos (Beer-Lambert, sem saturar por contagem bruta)
///   G = altura relativa ponderada da vegetação [0..1]
///   B = variação regional determinística no espaço mundial [0..1]
///   A = permissão estrita de cobertura (0 em estradas/rochas/camadas excluídas, 1 em área apta)
///
/// A geração é 100% independente da posição da câmera, do frustum, do streaming e do LOD.
/// </summary>
public static class GrassCoverageMapGenerator
{
    public const int FilterMarginTexels = 2;

    // Buffers regionais reutilizáveis (evitam alocar cópias inteiras das texturas durante pintura dinâmica)
    private static Color32[] _reusableRegionalRawPatch = new Color32[0];
    private static float[] _speciesWeightsScratch = new float[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private static float[] _speciesProjAreasScratch = new float[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private static float[] _speciesNormHeightsScratch = new float[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private static Color[] _speciesMeanColorsScratch = new Color[GrassPaletteLutBuilder.MaxSupportedSpecies];
    private static float[] _habitatEvalScratch = new float[GrassPaletteLutBuilder.MaxSupportedSpecies];

    public struct CoverageGenerationResult
    {
        public Texture2D CoverageMap;
        public Texture2D MeanColorMap;
        public long CoverageBytes;
        public long MeanColorBytes;
        public int Resolution;
        public int MeanColorResolution;
        public float AverageCoveredFraction;
        public float GenerationTimeMs;
    }

    public static long EstimateCoverageMapBytes(int resolution)
    {
        int r = Mathf.Clamp(resolution, 64, 4096);
        return (long)r * r * 4L;
    }

    public static long EstimateMeanColorMapBytes(int coverageResolution, int speciesCount)
    {
        if (speciesCount <= 1)
            return 0L;
        int r = Mathf.Clamp(coverageResolution / 2, 64, 1024);
        return (long)r * r * 4L;
    }

    /// <summary>
    /// Gera o mapa completo de cobertura em lotes de linhas sem construir meshes nem carregar chunks.
    /// Quando há múltiplas espécies com paletas distintas, também gera o mapa auxiliar de cor média ponderada.
    /// </summary>
    public static CoverageGenerationResult GenerateFullMaps(
        TerrainDataProcessor terrainProcessor,
        List<GrassLayerConfig> grassLayers,
        List<BladeType> bladeTypes,
        GrassDistributionSettings settings,
        int resolution = 1024,
        bool generateMeanColorMap = true,
        float regionalVariationScale = 12f,
        int rowsPerBatch = 64,
        Texture2D existingCoverageMap = null,
        Texture2D existingMeanColorMap = null)
    {
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        CoverageGenerationResult result = default;

        if (terrainProcessor == null || bladeTypes == null || bladeTypes.Count == 0)
            return result;

        terrainProcessor.ConfigureAllowedLayers(grassLayers);
        GrassDistributionSampler sampler = new GrassDistributionSampler(terrainProcessor, grassLayers, bladeTypes, settings);

        int res = Mathf.Clamp(resolution, 64, 4096);
        Texture2D covTex = EnsureTexture(existingCoverageMap, res, linear: true, "GrassCoverageMap_Runtime");
        Color32[] rawPixels = new Color32[res * res];
        Color32[] filteredPixels = new Color32[res * res];

        PrepareSpeciesStats(
            bladeTypes,
            settings,
            out float[] speciesWeights,
            out float[] speciesProjAreas,
            out float[] speciesNormHeights,
            out Color[] speciesMeanColors,
            out float totalWeight,
            out float weightedMeanProjArea,
            out float weightedMeanNormHeight,
            out Color weightedMeanColor
        );

        float expectedClumpsPerM2 = ComputeExpectedClumpsPerM2(terrainProcessor, settings, sampler.WeightedAverageBladesPerClump);

        // Processamento em lotes de linhas para manter pico de alocação controlado
        int batchRows = Mathf.Clamp(rowsPerBatch, 8, res);
        double covAccum = 0d;
        int allowedCount = 0;

        for (int rowStart = 0; rowStart < res; rowStart += batchRows)
        {
            int rowEnd = Mathf.Min(rowStart + batchRows, res);
            EvaluateCoverageRectRaw(
                terrainProcessor,
                sampler,
                settings,
                res,
                0, res - 1,
                rowStart, rowEnd - 1,
                expectedClumpsPerM2,
                speciesProjAreas,
                speciesNormHeights,
                bladeTypes.Count,
                weightedMeanProjArea,
                weightedMeanNormHeight,
                regionalVariationScale,
                rawPixels,
                ref covAccum,
                ref allowedCount
            );
        }

        // Filtra suavemente R/G/B SOMENTE dentro de áreas permitidas e reaplica a máscara estrita A após filtragem
        FilterAllowedPixelsRect(rawPixels, filteredPixels, res, 0, res - 1, 0, res - 1);

        covTex.SetPixels32(filteredPixels);
        covTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

        Texture2D meanColorTex = existingMeanColorMap;
        int meanRes = 0;
        if (generateMeanColorMap)
        {
            meanRes = bladeTypes.Count > 1 ? Mathf.Clamp(res / 2, 64, 1024) : Mathf.Min(64, res);
            meanColorTex = BuildOrUpdateMeanColorMap(
                terrainProcessor,
                sampler,
                bladeTypes,
                settings,
                speciesWeights,
                speciesProjAreas,
                speciesMeanColors,
                totalWeight,
                weightedMeanColor,
                meanRes,
                existingMeanColorMap
            );
        }

        sw.Stop();

        result.CoverageMap = covTex;
        result.MeanColorMap = meanColorTex;
        result.Resolution = res;
        result.MeanColorResolution = meanColorTex != null ? meanColorTex.width : 0;
        result.CoverageBytes = EstimateCoverageMapBytes(res);
        result.MeanColorBytes = meanColorTex != null ? (long)meanColorTex.width * meanColorTex.height * 4L : 0L;
        result.AverageCoveredFraction = allowedCount > 0 ? (float)(covAccum / allowedCount) : 0f;
        result.GenerationTimeMs = (float)sw.Elapsed.TotalMilliseconds;
        return result;
    }

    /// <summary>
    /// Recalcula SOMENTE o trecho do mapa de cobertura intersectado por worldBounds (mais margem de filtragem)
    /// usando acesso direto via GetPixelData&lt;Color32&gt; e buffer regional reutilizável (zero cópias da textura inteira).
    /// </summary>
    public static bool UpdateCoverageRegion(
        Texture2D coverageMap,
        Texture2D meanColorMap,
        Bounds worldBounds,
        TerrainDataProcessor terrainProcessor,
        List<GrassLayerConfig> grassLayers,
        List<BladeType> bladeTypes,
        GrassDistributionSettings settings,
        float regionalVariationScale = 12f)
    {
        if (coverageMap == null || !coverageMap.isReadable || terrainProcessor == null || bladeTypes == null || bladeTypes.Count == 0)
            return false;

        int res = coverageMap.width;
        if (res <= 0 || coverageMap.height != res)
            return false;

        terrainProcessor.ConfigureAllowedLayers(grassLayers);
        GrassDistributionSampler sampler = new GrassDistributionSampler(terrainProcessor, grassLayers, bladeTypes, settings);

        Vector2 minUV = terrainProcessor.WorldToNormalized(worldBounds.min);
        Vector2 maxUV = terrainProcessor.WorldToNormalized(worldBounds.max);

        int x0 = Mathf.Clamp(Mathf.FloorToInt(minUV.x * (res - 1)) - FilterMarginTexels, 0, res - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(minUV.y * (res - 1)) - FilterMarginTexels, 0, res - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(maxUV.x * (res - 1)) + FilterMarginTexels, 0, res - 1);
        int z1 = Mathf.Clamp(Mathf.CeilToInt(maxUV.y * (res - 1)) + FilterMarginTexels, 0, res - 1);

        int rawX0 = Mathf.Clamp(x0 - 1, 0, res - 1);
        int rawZ0 = Mathf.Clamp(z0 - 1, 0, res - 1);
        int rawX1 = Mathf.Clamp(x1 + 1, 0, res - 1);
        int rawZ1 = Mathf.Clamp(z1 + 1, 0, res - 1);

        PrepareSpeciesStats(
            bladeTypes,
            settings,
            out float[] speciesWeights,
            out float[] speciesProjAreas,
            out float[] speciesNormHeights,
            out Color[] speciesMeanColors,
            out float totalWeight,
            out float weightedMeanProjArea,
            out float weightedMeanNormHeight,
            out Color weightedMeanColor
        );

        float expectedClumpsPerM2 = ComputeExpectedClumpsPerM2(terrainProcessor, settings, sampler.WeightedAverageBladesPerClump);

        int patchW = (rawX1 - rawX0) + 1;
        int patchH = (rawZ1 - rawZ0) + 1;
        int patchPixels = patchW * patchH;
        if (_reusableRegionalRawPatch.Length < patchPixels)
        {
            _reusableRegionalRawPatch = new Color32[patchPixels];
        }

        // Avalia somente os texels do retângulo sujo (+1 texel de borda para o filtro 3×3) no buffer regional reutilizável
        EvaluateCoveragePatchRaw(
            terrainProcessor,
            sampler,
            settings,
            res,
            rawX0, rawX1,
            rawZ0, rawZ1,
            patchW,
            expectedClumpsPerM2,
            speciesProjAreas,
            speciesNormHeights,
            bladeTypes.Count,
            weightedMeanProjArea,
            weightedMeanNormHeight,
            regionalVariationScale,
            _reusableRegionalRawPatch
        );

        // Escreve diretamente no NativeArray nativo da textura RGBA32 sem copiar a textura inteira
        if (coverageMap.format == TextureFormat.RGBA32)
        {
            NativeArray<Color32> covNative = coverageMap.GetPixelData<Color32>(0);
            FilterRegionalPatchIntoNative(
                _reusableRegionalRawPatch,
                rawX0, rawZ0, patchW, patchH,
                covNative,
                res,
                x0, x1, z0, z1
            );
            coverageMap.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }
        else
        {
            Color32[] fallback = coverageMap.GetPixels32();
            FilterRegionalPatchIntoArray(
                _reusableRegionalRawPatch,
                rawX0, rawZ0, patchW, patchH,
                fallback,
                res,
                x0, x1, z0, z1
            );
            coverageMap.SetPixels32(fallback);
            coverageMap.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        // Atualiza também somente o trecho correspondente do mapa auxiliar de cor média via GetPixelData<Color32>
        if (meanColorMap != null && meanColorMap.isReadable)
        {
            int mRes = meanColorMap.width;
            int mx0 = Mathf.Clamp(Mathf.FloorToInt(minUV.x * (mRes - 1)) - 1, 0, mRes - 1);
            int mz0 = Mathf.Clamp(Mathf.FloorToInt(minUV.y * (mRes - 1)) - 1, 0, mRes - 1);
            int mx1 = Mathf.Clamp(Mathf.CeilToInt(maxUV.x * (mRes - 1)) + 1, 0, mRes - 1);
            int mz1 = Mathf.Clamp(Mathf.CeilToInt(maxUV.y * (mRes - 1)) + 1, 0, mRes - 1);

            if (meanColorMap.format == TextureFormat.RGBA32)
            {
                NativeArray<Color32> meanNative = meanColorMap.GetPixelData<Color32>(0);
                FillMeanColorRectNative(
                    terrainProcessor,
                    sampler,
                    bladeTypes,
                    speciesProjAreas,
                    speciesMeanColors,
                    weightedMeanColor,
                    mRes,
                    mx0, mx1, mz0, mz1,
                    meanNative
                );
                meanColorMap.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            }
            else
            {
                Color32[] mPixels = meanColorMap.GetPixels32();
                FillMeanColorRect(
                    terrainProcessor,
                    sampler,
                    bladeTypes,
                    speciesWeights,
                    speciesProjAreas,
                    speciesMeanColors,
                    totalWeight,
                    weightedMeanColor,
                    mRes,
                    mx0, mx1, mz0, mz1,
                    mPixels
                );
                meanColorMap.SetPixels32(mPixels);
                meanColorMap.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            }
        }

        return true;
    }

    /// <summary>
    /// Recalcula APENAS a textura auxiliar de cor média ponderada quando a paleta de uma espécie muda,
    /// sem recomputar a densidade ou máscara do mapa de cobertura.
    /// </summary>
    public static Texture2D RebuildMeanColorMapOnly(
        TerrainDataProcessor terrainProcessor,
        List<GrassLayerConfig> grassLayers,
        List<BladeType> bladeTypes,
        GrassDistributionSettings settings,
        int coverageResolution,
        Texture2D existingMeanColorMap)
    {
        if (terrainProcessor == null || bladeTypes == null || bladeTypes.Count == 0)
            return existingMeanColorMap;

        terrainProcessor.ConfigureAllowedLayers(grassLayers);
        GrassDistributionSampler sampler = new GrassDistributionSampler(terrainProcessor, grassLayers, bladeTypes, settings);

        PrepareSpeciesStats(
            bladeTypes,
            settings,
            out float[] speciesWeights,
            out float[] speciesProjAreas,
            out float[] _,
            out Color[] speciesMeanColors,
            out float totalWeight,
            out float _,
            out float _,
            out Color weightedMeanColor
        );

        int meanRes = existingMeanColorMap != null
            ? existingMeanColorMap.width
            : (bladeTypes.Count > 1 ? Mathf.Clamp(coverageResolution / 2, 64, 1024) : Mathf.Min(64, coverageResolution));

        return BuildOrUpdateMeanColorMap(
            terrainProcessor,
            sampler,
            bladeTypes,
            settings,
            speciesWeights,
            speciesProjAreas,
            speciesMeanColors,
            totalWeight,
            weightedMeanColor,
            meanRes,
            existingMeanColorMap
        );
    }

#if UNITY_EDITOR
    /// <summary>
    /// Salva o mapa de cobertura (linear, sem mipmaps) e o mapa de cor média (sRGB, sem mipmaps) por Terrain no projeto.
    /// </summary>
    public static void SaveMapsAsAssets(
        Terrain terrain,
        ref Texture2D coverageMap,
        ref Texture2D meanColorMap,
        string outputFolder = "Assets/Generated/GrassMaps")
    {
        if (terrain == null || coverageMap == null)
            return;

        if (!Directory.Exists(outputFolder))
        {
            Directory.CreateDirectory(outputFolder);
        }

        string safeName = string.IsNullOrEmpty(terrain.name) ? "Terrain" : terrain.name.Replace(" ", "_");
        string covPath = $"{outputFolder}/{safeName}_GrassCoverageMap.png";
        File.WriteAllBytes(covPath, coverageMap.EncodeToPNG());
        AssetDatabase.ImportAsset(covPath, ImportAssetOptions.ForceUpdate);

        if (AssetImporter.GetAtPath(covPath) is TextureImporter covImporter)
        {
            covImporter.sRGBTexture = false; // Linear!
            covImporter.mipmapEnabled = false;
            covImporter.isReadable = true;
            covImporter.wrapMode = TextureWrapMode.Clamp;
            covImporter.filterMode = FilterMode.Bilinear;
            covImporter.textureCompression = TextureImporterCompression.Uncompressed;
            covImporter.maxTextureSize = Mathf.Max(1024, coverageMap.width);
            covImporter.SaveAndReimport();
        }
        coverageMap = AssetDatabase.LoadAssetAtPath<Texture2D>(covPath);

        if (meanColorMap != null)
        {
            string meanPath = $"{outputFolder}/{safeName}_GrassMeanColorMap.png";
            File.WriteAllBytes(meanPath, meanColorMap.EncodeToPNG());
            AssetDatabase.ImportAsset(meanPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(meanPath) is TextureImporter meanImporter)
            {
                meanImporter.sRGBTexture = true; // Cor albedo em sRGB!
                meanImporter.mipmapEnabled = false;
                meanImporter.isReadable = true;
                meanImporter.wrapMode = TextureWrapMode.Clamp;
                meanImporter.filterMode = FilterMode.Bilinear;
                meanImporter.textureCompression = TextureImporterCompression.Uncompressed;
                meanImporter.maxTextureSize = Mathf.Max(512, meanColorMap.width);
                meanImporter.SaveAndReimport();
            }
            meanColorMap = AssetDatabase.LoadAssetAtPath<Texture2D>(meanPath);
        }
    }
#endif

    private static void EvaluateCoverageRectRaw(
        TerrainDataProcessor proc,
        GrassDistributionSampler sampler,
        GrassDistributionSettings settings,
        int res,
        int x0, int x1,
        int z0, int z1,
        float expectedClumpsPerM2,
        float[] speciesProjAreas,
        float[] speciesNormHeights,
        int speciesCount,
        float weightedMeanProjArea,
        float weightedMeanNormHeight,
        float regionalScale,
        Color32[] outPixels,
        ref double covAccum,
        ref int allowedCount)
    {
        Vector3 terrainPos = proc.TerrainPosition;
        Vector3 terrainSize = proc.TerrainSize;
        float invRes = 1f / Mathf.Max(1, res);
        float minWeight = settings.MinTextureWeight;
        float safeRegScale = Mathf.Max(0.5f, regionalScale);
        bool useLocalHabitat = sampler != null && sampler.HasAnyHabitatRules && speciesProjAreas != null && speciesNormHeights != null && speciesCount > 0;
        if (useLocalHabitat && _habitatEvalScratch.Length < speciesCount)
            _habitatEvalScratch = new float[speciesCount];

        // Densidade projetada base (m² de vegetação por m² de terreno): Beer-Lambert evita saturação por contagem bruta
        float baseProjectedAreaPerM2 = Mathf.Max(0f, expectedClumpsPerM2 * weightedMeanProjArea);

        for (int z = z0; z <= z1; z++)
        {
            float v = (z + 0.5f) * invRes;
            float worldZ = terrainPos.z + v * terrainSize.z;
            int rowBase = z * res;

            for (int x = x0; x <= x1; x++)
            {
                float u = (x + 0.5f) * invRes;
                float worldX = terrainPos.x + u * terrainSize.x;

                bool layerAllowed = proc.CanGenerateGrassNormalized(u, v, minWeight);
                float regVar = EvaluateRegionalNoise(worldX, worldZ, safeRegScale);

                if (!layerAllowed)
                {
                    outPixels[rowBase + x] = new Color32(0, 0, (byte)Mathf.RoundToInt(regVar * 255f), 0);
                    continue;
                }

                // Aplica o mesmo filtro de ruído Perlin+Voronoi e mapa de densidade do sampler
                float densityMask = sampler != null ? sampler.SampleDensityMaskNormalized(u, v) : 1f;
                if (densityMask <= 0.0001f)
                {
                    outPixels[rowBase + x] = new Color32(0, 0, (byte)Mathf.RoundToInt(regVar * 255f), 0);
                    continue;
                }

                float localProjAreaPerM2 = baseProjectedAreaPerM2;
                float localNormHeight = weightedMeanNormHeight;

                if (useLocalHabitat)
                {
                    Vector3 sampleWorld = new Vector3(worldX, 0f, worldZ);
                    float altY = proc.GetSampledHeight(sampleWorld);
                    sampleWorld.y = altY;
                    Vector3 normal = proc.GetInterpolatedNormalWorld(sampleWorld);
                    float sumW = sampler.EvaluateHabitatWeightsAt(u, v, altY, normal, _habitatEvalScratch);
                    if (sumW <= 1e-6f)
                    {
                        outPixels[rowBase + x] = new Color32(0, 0, (byte)Mathf.RoundToInt(regVar * 255f), 0);
                        continue;
                    }

                    // Pondera área projetada e altura relativa pelos pesos ambientais locais das espécies elegíveis
                    float areaAccum = 0f;
                    float heightAccum = 0f;
                    for (int s = 0; s < speciesCount; s++)
                    {
                        float w = _habitatEvalScratch[s];
                        if (w <= 0f) continue;
                        areaAccum += w * speciesProjAreas[s];
                        heightAccum += w * speciesNormHeights[s];
                    }
                    float invSumW = 1f / sumW;
                    localProjAreaPerM2 = Mathf.Max(0f, expectedClumpsPerM2 * (areaAccum * invSumW));
                    localNormHeight = heightAccum * invSumW;
                }

                float noiseFactor = EvaluateContinuousNoiseFactor(u, v, worldX, worldZ, settings);
                float localAreaDensity = localProjAreaPerM2 * noiseFactor * densityMask;
                float covR = localAreaDensity > 0.0001f ? (1f - Mathf.Exp(-localAreaDensity)) : 0f;
                covR = Mathf.Clamp01(covR);

                covAccum += covR;
                allowedCount++;

                byte rByte = (byte)Mathf.RoundToInt(covR * 255f);
                byte gByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(localNormHeight * (0.85f + 0.30f * regVar)) * 255f);
                byte bByte = (byte)Mathf.RoundToInt(regVar * 255f);
                outPixels[rowBase + x] = new Color32(rByte, gByte, bByte, 255);
            }
        }
    }

    /// <summary>
    /// Filtra suavemente R/G/B dentro de áreas permitidas e reaplica a máscara estrita A == 0 em áreas excluídas,
    /// garantindo que estradas (mesmo de 1 texel de largura) nunca recebam vazamento de cobertura.
    /// </summary>
    private static void FilterAllowedPixelsRect(
        Color32[] src,
        Color32[] dst,
        int res,
        int x0, int x1,
        int z0, int z1)
    {
        for (int z = z0; z <= z1; z++)
        {
            int rowBase = z * res;
            for (int x = x0; x <= x1; x++)
            {
                int idx = rowBase + x;
                Color32 center = src[idx];

                // Reaplicação estrita da máscara de exclusão: camada excluída permanece zerada
                if (center.a == 0)
                {
                    dst[idx] = new Color32(0, 0, center.b, 0);
                    continue;
                }

                float sumR = center.r * 4f;
                float sumG = center.g * 4f;
                float sumW = 4f;

                for (int dz = -1; dz <= 1; dz++)
                {
                    int nz = z + dz;
                    if (nz < 0 || nz >= res) continue;
                    int nRow = nz * res;

                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx;
                        if (nx < 0 || nx >= res) continue;

                        Color32 neighbor = src[nRow + nx];
                        if (neighbor.a == 0) continue; // Nunca mistura de/para áreas excluídas

                        float w = (dx == 0 || dz == 0) ? 2f : 1f;
                        sumR += neighbor.r * w;
                        sumG += neighbor.g * w;
                        sumW += w;
                    }
                }

                dst[idx] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(sumR / sumW), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(sumG / sumW), 0, 255),
                    center.b,
                    255
                );
            }
        }
    }

    private static Texture2D BuildOrUpdateMeanColorMap(
        TerrainDataProcessor proc,
        GrassDistributionSampler sampler,
        List<BladeType> bladeTypes,
        GrassDistributionSettings settings,
        float[] speciesWeights,
        float[] speciesProjAreas,
        Color[] speciesMeanColors,
        float totalWeight,
        Color weightedMeanColor,
        int res,
        Texture2D existing)
    {
        Texture2D tex = EnsureTexture(existing, res, linear: false, "GrassMeanColorMap_Runtime");
        Color32[] pixels = new Color32[res * res];
        FillMeanColorRect(
            proc, sampler, bladeTypes,
            speciesWeights, speciesProjAreas, speciesMeanColors,
            totalWeight, weightedMeanColor,
            res, 0, res - 1, 0, res - 1,
            pixels
        );
        tex.SetPixels32(pixels);
        tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        return tex;
    }

    private static Color32 EvaluateLocalHabitatMeanColor32(
        TerrainDataProcessor proc,
        GrassDistributionSampler sampler,
        int speciesCount,
        float[] speciesProjAreas,
        Color[] speciesMeanColors,
        Color weightedMeanColor,
        Color32 globalMean32,
        float u,
        float v,
        float worldX,
        float worldZ)
    {
        Vector3 sampleWorld = new Vector3(worldX, 0f, worldZ);
        float altY = proc.GetSampledHeight(sampleWorld);
        sampleWorld.y = altY;
        Vector3 normal = proc.GetInterpolatedNormalWorld(sampleWorld);

        float sumW = sampler.EvaluateHabitatWeightsAt(u, v, altY, normal, _habitatEvalScratch);
        if (sumW <= 1e-6f)
            return globalMean32;

        float rSum = 0f, gSum = 0f, bSum = 0f, cwSum = 0f;
        for (int s = 0; s < speciesCount; s++)
        {
            float w = _habitatEvalScratch[s];
            if (w <= 0f) continue;
            float area = speciesProjAreas != null && s < speciesProjAreas.Length ? Mathf.Max(0.001f, speciesProjAreas[s]) : 1f;
            float areaW = w * area;
            Color sc = speciesMeanColors[s];
            rSum += sc.r * areaW;
            gSum += sc.g * areaW;
            bSum += sc.b * areaW;
            cwSum += areaW;
        }

        if (cwSum <= 1e-6f)
            return globalMean32;

        Color localMean = new Color(rSum / cwSum, gSum / cwSum, bSum / cwSum, 1f);
        Color32 c32 = (Color32)localMean;
        c32.a = 255;
        return c32;
    }

    private static void FillMeanColorRect(
        TerrainDataProcessor proc,
        GrassDistributionSampler sampler,
        List<BladeType> bladeTypes,
        float[] speciesWeights,
        float[] speciesProjAreas,
        Color[] speciesMeanColors,
        float totalWeight,
        Color weightedMeanColor,
        int res,
        int x0, int x1,
        int z0, int z1,
        Color32[] pixels)
    {
        // Cor média ponderada pela área coberta de todas as espécies presentes
        Color32 globalMean32 = (Color32)weightedMeanColor;
        globalMean32.a = 255;

        int speciesCount = bladeTypes.Count;
        if (speciesCount <= 1)
        {
            for (int z = z0; z <= z1; z++)
            {
                int rowBase = z * res;
                for (int x = x0; x <= x1; x++)
                {
                    pixels[rowBase + x] = globalMean32;
                }
            }
            return;
        }

        float invRes = 1f / Mathf.Max(1, res);
        bool useLocalHabitat = sampler != null && sampler.HasAnyHabitatRules;
        if (useLocalHabitat)
        {
            if (_habitatEvalScratch.Length < speciesCount)
                _habitatEvalScratch = new float[speciesCount];

            Vector3 terrainPos = proc.TerrainPosition;
            Vector3 terrainSize = proc.TerrainSize;
            for (int z = z0; z <= z1; z++)
            {
                float v = (z + 0.5f) * invRes;
                float worldZ = terrainPos.z + v * terrainSize.z;
                int rowBase = z * res;

                for (int x = x0; x <= x1; x++)
                {
                    float u = (x + 0.5f) * invRes;
                    float worldX = terrainPos.x + u * terrainSize.x;
                    pixels[rowBase + x] = EvaluateLocalHabitatMeanColor32(
                        proc, sampler, speciesCount, speciesProjAreas, speciesMeanColors,
                        weightedMeanColor, globalMean32, u, v, worldX, worldZ);
                }
            }
            return;
        }

        int tWidth = Mathf.Max(1, proc.TerrainWidth);
        int tHeight = Mathf.Max(1, proc.TerrainHeight);

        for (int z = z0; z <= z1; z++)
        {
            float v = (z + 0.5f) * invRes;
            int cellZ = Mathf.Clamp(Mathf.FloorToInt(v * tHeight), 0, tHeight - 1);
            int rowBase = z * res;

            for (int x = x0; x <= x1; x++)
            {
                float u = (x + 0.5f) * invRes;
                int cellX = Mathf.Clamp(Mathf.FloorToInt(u * tWidth), 0, tWidth - 1);

                // Combina média ponderada global com a espécie localmente sorteada para preservar manchas multi-espécie
                int localSp = Mathf.Clamp(sampler.SelectSpeciesIndexForCell(cellX, cellZ, 0), 0, speciesCount - 1);
                Color blended = Color.Lerp(weightedMeanColor, speciesMeanColors[localSp], 0.35f);
                blended.a = 1f;
                pixels[rowBase + x] = (Color32)blended;
            }
        }
    }

    private static void EvaluateCoveragePatchRaw(
        TerrainDataProcessor proc,
        GrassDistributionSampler sampler,
        GrassDistributionSettings settings,
        int res,
        int rawX0, int rawX1,
        int rawZ0, int rawZ1,
        int patchW,
        float expectedClumpsPerM2,
        float[] speciesProjAreas,
        float[] speciesNormHeights,
        int speciesCount,
        float weightedMeanProjArea,
        float weightedMeanNormHeight,
        float regionalScale,
        Color32[] patchOut)
    {
        Vector3 terrainPos = proc.TerrainPosition;
        Vector3 terrainSize = proc.TerrainSize;
        float invRes = 1f / Mathf.Max(1, res);
        float minWeight = settings.MinTextureWeight;
        float safeRegScale = Mathf.Max(0.5f, regionalScale);
        bool useLocalHabitat = sampler != null && sampler.HasAnyHabitatRules && speciesProjAreas != null && speciesNormHeights != null && speciesCount > 0;
        if (useLocalHabitat && _habitatEvalScratch.Length < speciesCount)
            _habitatEvalScratch = new float[speciesCount];

        float baseProjectedAreaPerM2 = Mathf.Max(0f, expectedClumpsPerM2 * weightedMeanProjArea);

        for (int z = rawZ0; z <= rawZ1; z++)
        {
            float v = (z + 0.5f) * invRes;
            float worldZ = terrainPos.z + v * terrainSize.z;
            int localRow = (z - rawZ0) * patchW;

            for (int x = rawX0; x <= rawX1; x++)
            {
                float u = (x + 0.5f) * invRes;
                float worldX = terrainPos.x + u * terrainSize.x;

                bool layerAllowed = proc.CanGenerateGrassNormalized(u, v, minWeight);
                float regVar = EvaluateRegionalNoise(worldX, worldZ, safeRegScale);

                if (!layerAllowed)
                {
                    patchOut[localRow + (x - rawX0)] = new Color32(0, 0, (byte)Mathf.RoundToInt(regVar * 255f), 0);
                    continue;
                }

                float densityMask = sampler != null
                    ? sampler.SampleDensityMaskNormalized(u, v)
                    : SampleDensityMapDirect(settings.DensityMap, u, v);
                if (densityMask <= 0.0001f)
                {
                    patchOut[localRow + (x - rawX0)] = new Color32(0, 0, (byte)Mathf.RoundToInt(regVar * 255f), 0);
                    continue;
                }

                float localProjAreaPerM2 = baseProjectedAreaPerM2;
                float localNormHeight = weightedMeanNormHeight;

                if (useLocalHabitat)
                {
                    Vector3 sampleWorld = new Vector3(worldX, 0f, worldZ);
                    float altY = proc.GetSampledHeight(sampleWorld);
                    sampleWorld.y = altY;
                    Vector3 normal = proc.GetInterpolatedNormalWorld(sampleWorld);
                    float sumW = sampler.EvaluateHabitatWeightsAt(u, v, altY, normal, _habitatEvalScratch);
                    if (sumW <= 1e-6f)
                    {
                        patchOut[localRow + (x - rawX0)] = new Color32(0, 0, (byte)Mathf.RoundToInt(regVar * 255f), 0);
                        continue;
                    }

                    float areaAccum = 0f;
                    float heightAccum = 0f;
                    for (int s = 0; s < speciesCount; s++)
                    {
                        float w = _habitatEvalScratch[s];
                        if (w <= 0f) continue;
                        areaAccum += w * speciesProjAreas[s];
                        heightAccum += w * speciesNormHeights[s];
                    }
                    float invSumW = 1f / sumW;
                    localProjAreaPerM2 = Mathf.Max(0f, expectedClumpsPerM2 * (areaAccum * invSumW));
                    localNormHeight = heightAccum * invSumW;
                }

                float noiseFactor = EvaluateContinuousNoiseFactor(u, v, worldX, worldZ, settings);
                float localAreaDensity = localProjAreaPerM2 * noiseFactor * densityMask;
                float covR = localAreaDensity > 0.0001f ? Mathf.Clamp01(1f - Mathf.Exp(-localAreaDensity)) : 0f;

                byte rByte = (byte)Mathf.RoundToInt(covR * 255f);
                byte gByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(localNormHeight * (0.85f + 0.30f * regVar)) * 255f);
                byte bByte = (byte)Mathf.RoundToInt(regVar * 255f);
                patchOut[localRow + (x - rawX0)] = new Color32(rByte, gByte, bByte, 255);
            }
        }
    }

    private static void FilterRegionalPatchIntoNative(
        Color32[] rawPatch,
        int rawX0, int rawZ0, int patchW, int patchH,
        NativeArray<Color32> dstNative,
        int res,
        int x0, int x1, int z0, int z1)
    {
        for (int z = z0; z <= z1; z++)
        {
            int dstRow = z * res;
            int lz = z - rawZ0;
            for (int x = x0; x <= x1; x++)
            {
                int lx = x - rawX0;
                Color32 center = rawPatch[lz * patchW + lx];
                if (center.a == 0)
                {
                    dstNative[dstRow + x] = new Color32(0, 0, center.b, 0);
                    continue;
                }

                float sumR = center.r * 4f;
                float sumG = center.g * 4f;
                float sumW = 4f;

                for (int dz = -1; dz <= 1; dz++)
                {
                    int nz = z + dz;
                    if (nz < 0 || nz >= res) continue;
                    int nlz = nz - rawZ0;

                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx;
                        if (nx < 0 || nx >= res) continue;
                        int nlx = nx - rawX0;

                        Color32 neighbor = (nlx >= 0 && nlx < patchW && nlz >= 0 && nlz < patchH)
                            ? rawPatch[nlz * patchW + nlx]
                            : dstNative[nz * res + nx];

                        if (neighbor.a == 0) continue;
                        float w = (dx == 0 || dz == 0) ? 2f : 1f;
                        sumR += neighbor.r * w;
                        sumG += neighbor.g * w;
                        sumW += w;
                    }
                }

                dstNative[dstRow + x] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(sumR / sumW), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(sumG / sumW), 0, 255),
                    center.b,
                    255
                );
            }
        }
    }

    private static void FilterRegionalPatchIntoArray(
        Color32[] rawPatch,
        int rawX0, int rawZ0, int patchW, int patchH,
        Color32[] dst,
        int res,
        int x0, int x1, int z0, int z1)
    {
        for (int z = z0; z <= z1; z++)
        {
            int dstRow = z * res;
            int lz = z - rawZ0;
            for (int x = x0; x <= x1; x++)
            {
                int lx = x - rawX0;
                Color32 center = rawPatch[lz * patchW + lx];
                if (center.a == 0)
                {
                    dst[dstRow + x] = new Color32(0, 0, center.b, 0);
                    continue;
                }

                float sumR = center.r * 4f;
                float sumG = center.g * 4f;
                float sumW = 4f;

                for (int dz = -1; dz <= 1; dz++)
                {
                    int nz = z + dz;
                    if (nz < 0 || nz >= res) continue;
                    int nlz = nz - rawZ0;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx;
                        if (nx < 0 || nx >= res) continue;
                        int nlx = nx - rawX0;

                        Color32 neighbor = (nlx >= 0 && nlx < patchW && nlz >= 0 && nlz < patchH)
                            ? rawPatch[nlz * patchW + nlx]
                            : dst[nz * res + nx];

                        if (neighbor.a == 0) continue;
                        float w = (dx == 0 || dz == 0) ? 2f : 1f;
                        sumR += neighbor.r * w;
                        sumG += neighbor.g * w;
                        sumW += w;
                    }
                }

                dst[dstRow + x] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(sumR / sumW), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(sumG / sumW), 0, 255),
                    center.b,
                    255
                );
            }
        }
    }

    private static void FillMeanColorRectNative(
        TerrainDataProcessor proc,
        GrassDistributionSampler sampler,
        List<BladeType> bladeTypes,
        float[] speciesProjAreas,
        Color[] speciesMeanColors,
        Color weightedMeanColor,
        int res,
        int x0, int x1,
        int z0, int z1,
        NativeArray<Color32> pixelsNative)
    {
        Color32 globalMean32 = (Color32)weightedMeanColor;
        globalMean32.a = 255;

        int speciesCount = bladeTypes.Count;
        if (speciesCount <= 1)
        {
            for (int z = z0; z <= z1; z++)
            {
                int rowBase = z * res;
                for (int x = x0; x <= x1; x++)
                    pixelsNative[rowBase + x] = globalMean32;
            }
            return;
        }

        float invRes = 1f / Mathf.Max(1, res);
        bool useLocalHabitat = sampler != null && sampler.HasAnyHabitatRules;
        if (useLocalHabitat)
        {
            if (_habitatEvalScratch.Length < speciesCount)
                _habitatEvalScratch = new float[speciesCount];

            Vector3 terrainPos = proc.TerrainPosition;
            Vector3 terrainSize = proc.TerrainSize;
            for (int z = z0; z <= z1; z++)
            {
                float v = (z + 0.5f) * invRes;
                float worldZ = terrainPos.z + v * terrainSize.z;
                int rowBase = z * res;

                for (int x = x0; x <= x1; x++)
                {
                    float u = (x + 0.5f) * invRes;
                    float worldX = terrainPos.x + u * terrainSize.x;
                    pixelsNative[rowBase + x] = EvaluateLocalHabitatMeanColor32(
                        proc, sampler, speciesCount, speciesProjAreas, speciesMeanColors,
                        weightedMeanColor, globalMean32, u, v, worldX, worldZ);
                }
            }
            return;
        }

        int tWidth = Mathf.Max(1, proc.TerrainWidth);
        int tHeight = Mathf.Max(1, proc.TerrainHeight);

        for (int z = z0; z <= z1; z++)
        {
            float v = (z + 0.5f) * invRes;
            int cellZ = Mathf.Clamp(Mathf.FloorToInt(v * tHeight), 0, tHeight - 1);
            int rowBase = z * res;

            for (int x = x0; x <= x1; x++)
            {
                float u = (x + 0.5f) * invRes;
                int cellX = Mathf.Clamp(Mathf.FloorToInt(u * tWidth), 0, tWidth - 1);
                int localSp = Mathf.Clamp(sampler.SelectSpeciesIndexForCell(cellX, cellZ, 0), 0, speciesCount - 1);
                Color blended = Color.Lerp(weightedMeanColor, speciesMeanColors[localSp], 0.35f);
                blended.a = 1f;
                pixelsNative[rowBase + x] = (Color32)blended;
            }
        }
    }

    private static void PrepareSpeciesStats(
        List<BladeType> bladeTypes,
        GrassDistributionSettings settings,
        out float[] weights,
        out float[] projAreas,
        out float[] normHeights,
        out Color[] meanColors,
        out float totalWeight,
        out float weightedMeanProjArea,
        out float weightedMeanNormHeight,
        out Color weightedMeanColor)
    {
        int n = bladeTypes.Count;
        if (_speciesWeightsScratch.Length < n)
        {
            _speciesWeightsScratch = new float[n];
            _speciesProjAreasScratch = new float[n];
            _speciesNormHeightsScratch = new float[n];
            _speciesMeanColorsScratch = new Color[n];
        }
        weights = _speciesWeightsScratch;
        projAreas = _speciesProjAreasScratch;
        normHeights = _speciesNormHeightsScratch;
        meanColors = _speciesMeanColorsScratch;

        float maxHeight = 0.1f;
        for (int i = 0; i < n; i++)
        {
            if (bladeTypes[i] != null)
                maxHeight = Mathf.Max(maxHeight, bladeTypes[i].BladeSize.y);
        }

        float avgScale = (settings.MinScaleMultiplier + settings.MaxScaleMultiplier) * 0.5f;
        totalWeight = 0f;
        float areaSum = 0f;
        float heightSum = 0f;
        float rSum = 0f, gSum = 0f, bSum = 0f;
        float colorAreaWeightSum = 0f;

        for (int i = 0; i < n; i++)
        {
            BladeType bt = bladeTypes[i];
            if (bt == null) continue;

            float w = Mathf.Max(0.05f, bt.SpeciesWeight);
            float area = GrassDistributionSampler.EstimateProjectedClumpCoverageAreaM2(bt, settings.DistributionMode, avgScale);
            float nh = Mathf.Clamp01(bt.BladeSize.y / maxHeight);
            Color mc = bt.Appearance.EvaluateMeanVegetationColor();

            weights[i] = w;
            projAreas[i] = area;
            normHeights[i] = nh;
            meanColors[i] = mc;

            totalWeight += w;
            areaSum += w * area;
            heightSum += w * nh;

            float areaW = w * Mathf.Max(0.001f, area);
            rSum += mc.r * areaW;
            gSum += mc.g * areaW;
            bSum += mc.b * areaW;
            colorAreaWeightSum += areaW;
        }

        float safeW = Mathf.Max(0.05f, totalWeight);
        weightedMeanProjArea = areaSum / safeW;
        weightedMeanNormHeight = heightSum / safeW;

        float safeCW = Mathf.Max(0.0001f, colorAreaWeightSum);
        weightedMeanColor = new Color(rSum / safeCW, gSum / safeCW, bSum / safeCW, 1f);
    }

    private static float ComputeExpectedClumpsPerM2(
        TerrainDataProcessor proc,
        GrassDistributionSettings settings,
        float weightedAvgPrimaryBladesPerClump)
    {
        if (settings.DistributionMode == GrassDistributionMode.Clumps)
        {
            return Mathf.Max(0f, settings.TargetBladesPerSquareMeter) / Mathf.Max(1f, weightedAvgPrimaryBladesPerClump);
        }

        float cellAreaM2 = proc.TerrainWidth > 0 && proc.TerrainHeight > 0
            ? (proc.TerrainSize.x / proc.TerrainWidth) * (proc.TerrainSize.z / proc.TerrainHeight)
            : 1f;
        return Mathf.Max(1, settings.GrassDensity) / Mathf.Max(0.0001f, cellAreaM2);
    }

    private static float SampleDensityMapDirect(Texture2D densityMap, float u, float v)
    {
        if (densityMap == null || !densityMap.isReadable)
            return 1f;
        return densityMap.GetPixelBilinear(Mathf.Clamp01(u), Mathf.Clamp01(v)).r;
    }

    private static float EvaluateContinuousNoiseFactor(float u, float v, float worldX, float worldZ, GrassDistributionSettings settings)
    {
        float score = GrassDistributionSampler.EvaluateNoiseScore(u, v, worldX, worldZ, settings);
        float threshold = settings.MinimumAcceptableNoise;
        if (threshold <= 0.0001f)
            return 1f;
        // Transição suave ao redor do limiar para capturar clareiras parciais no mapa contínuo
        return Mathf.Clamp01(Mathf.InverseLerp(threshold * 0.85f, threshold * 1.15f + 0.05f, score));
    }

    private static float EvaluateRegionalNoise(float worldX, float worldZ, float scaleMeters)
    {
        // Espelha GrassRegionalValueNoise do GrassColorCommon.hlsl
        float px = worldX / scaleMeters;
        float pz = worldZ / scaleMeters;
        int ix = Mathf.FloorToInt(px);
        int iz = Mathf.FloorToInt(pz);
        float fx = px - ix;
        float fz = pz - iz;
        float ux = fx * fx * (3f - 2f * fx);
        float uz = fz * fz * (3f - 2f * fz);

        float a = Hash21(ix, iz);
        float b = Hash21(ix + 1, iz);
        float c = Hash21(ix, iz + 1);
        float d = Hash21(ix + 1, iz + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uz);
    }

    private static float Hash21(float x, float y)
    {
        float px = Mathf.Repeat(x * 123.34f, 1f);
        float py = Mathf.Repeat(y * 456.21f, 1f);
        float dot = px * (py + 45.32f) + py * (px + 45.32f);
        px += dot;
        py += dot;
        return Mathf.Repeat(px * py, 1f);
    }

    private static Texture2D EnsureTexture(Texture2D existing, int resolution, bool linear, string name)
    {
        if (existing != null && existing.width == resolution && existing.height == resolution && existing.isReadable)
            return existing;

        return new Texture2D(resolution, resolution, TextureFormat.RGBA32, mipChain: false, linear: linear)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
    }
}
