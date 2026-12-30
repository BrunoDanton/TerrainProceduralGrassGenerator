using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Constrói e salva a cena demonstrativa oficial Assets/Scenes/CampoMultibioma.unity
/// para validação visual das Sprints 05 (perfis geométricos por espécie) e 06 (curvatura e torção),
/// com 4 biomas/espécies bem distintos + paredão rochoso proibido (> 48°), IndirectInstanced + Streaming
/// e mapas de terreno/cobertura pré-gerados em Assets/Generated/CampoMultibioma/.
/// </summary>
public static class CampoMultibiomaSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/CampoMultibioma.unity";
    public const string GeneratedRoot = "Assets/Generated/CampoMultibioma";

    [MenuItem("Tools/Grass Validation/Build CampoMultibioma Scene")]
    public static void BuildCampoMultibiomaScene()
    {
        Directory.CreateDirectory(GeneratedRoot);
        Directory.CreateDirectory("Assets/Scenes");

        // 1. Cria ou atualiza texturas difusas procedurais tileable e 4 TerrainLayers
        Texture2D texMeadow = CreateOrUpdateSoilTexture($"{GeneratedRoot}/Soil_PradoVerde.png", new Color(0.19f, 0.30f, 0.13f), new Color(0.24f, 0.36f, 0.15f), 11);
        Texture2D texDry = CreateOrUpdateSoilTexture($"{GeneratedRoot}/Soil_EncostaSeca.png", new Color(0.45f, 0.38f, 0.22f), new Color(0.55f, 0.46f, 0.26f), 29);
        Texture2D texAlpine = CreateOrUpdateSoilTexture($"{GeneratedRoot}/Soil_PlanaltoAlpino.png", new Color(0.32f, 0.26f, 0.21f), new Color(0.40f, 0.32f, 0.24f), 53);
        Texture2D texRock = CreateOrUpdateSoilTexture($"{GeneratedRoot}/Soil_RochaParedao.png", new Color(0.26f, 0.25f, 0.26f), new Color(0.35f, 0.34f, 0.36f), 97);

        TerrainLayer layerMeadow = CreateOrUpdateTerrainLayer($"{GeneratedRoot}/Layer0_PradoVerde.terrainlayer", texMeadow, new Vector2(22f, 22f));
        TerrainLayer layerDry = CreateOrUpdateTerrainLayer($"{GeneratedRoot}/Layer1_EncostaSeca.terrainlayer", texDry, new Vector2(22f, 22f));
        TerrainLayer layerAlpine = CreateOrUpdateTerrainLayer($"{GeneratedRoot}/Layer2_PlanaltoAlpino.terrainlayer", texAlpine, new Vector2(22f, 22f));
        TerrainLayer layerRock = CreateOrUpdateTerrainLayer($"{GeneratedRoot}/Layer3_RochaParedao.terrainlayer", texRock, new Vector2(26f, 26f));

        // 2. Cria e esculpe TerrainData 256×256×38 m com 3 zonas de bioma + paredão rochoso (> 55°)
        string tdPath = $"{GeneratedRoot}/CampoMultibioma_TerrainData.asset";
        TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
        if (td == null)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, tdPath);
        }

        const int hmRes = 129;
        const int amRes = 128;
        td.heightmapResolution = hmRes;
        td.alphamapResolution = amRes;
        td.baseMapResolution = 128;
        td.size = new Vector3(256f, 38f, 256f);
        td.terrainLayers = new[] { layerMeadow, layerDry, layerAlpine, layerRock };

        float[,] heights = new float[hmRes, hmRes];
        for (int z = 0; z < hmRes; z++)
        {
            float wz = (z / (float)(hmRes - 1)) * 256f;
            for (int x = 0; x < hmRes; x++)
            {
                float wx = (x / (float)(hmRes - 1)) * 256f;

                // Vale suave (0..105 m) -> Encosta seca (105..214 m) -> Planalto alpino (Z > 125 m) -> Paredão (X > 218 m)
                float hillX = Mathf.SmoothStep(0f, 14f, Mathf.InverseLerp(60f, 214f, wx));
                float plateauZ = Mathf.SmoothStep(0f, 14f, Mathf.InverseLerp(105f, 225f, wz));
                float undulation = (Mathf.PerlinNoise(wx * 0.022f + 13.7f, wz * 0.022f + 7.1f) - 0.5f) * 3.2f;
                float yMeters = 2.0f + hillX + plateauZ * 0.85f + undulation;

                // Silhueta irregular e recortada do paredão rochoso com picos e esporões naturais
                float cliffWave1 = (Mathf.PerlinNoise(wz * 0.018f + 4.3f, 2.7f) - 0.5f) * 34f;
                float cliffWave2 = (Mathf.PerlinNoise(wz * 0.055f + 11.1f, 8.9f) - 0.5f) * 14f;
                float cliffStart = 204f + cliffWave1 + cliffWave2;
                if (wx > cliffStart)
                {
                    float cliffDist = wx - cliffStart;
                    float peakMod = 0.72f + Mathf.PerlinNoise(wz * 0.032f + 1.5f, wx * 0.025f) * 0.75f;
                    float cragDetail = (Mathf.PerlinNoise(wx * 0.08f + 5f, wz * 0.08f + 2f) - 0.5f) * 3.8f;
                    // Encosta rochosa íngreme (~55°–64°) com crista natural recortada
                    yMeters += cliffDist * 1.55f * peakMod + cragDetail;
                }

                heights[z, x] = Mathf.Clamp01(yMeters / 38f);
            }
        }
        td.SetHeights(0, 0, heights);

        float[,,] alphas = new float[amRes, amRes, 4];
        for (int z = 0; z < amRes; z++)
        {
            float v = (z + 0.5f) / amRes;
            float wz = v * 256f;
            for (int x = 0; x < amRes; x++)
            {
                float u = (x + 0.5f) / amRes;
                float wx = u * 256f;
                float slopeDeg = td.GetSteepness(u, v);
                float altY = td.GetInterpolatedHeight(u, v);

                float cliffStart = 204f + (Mathf.PerlinNoise(wz * 0.018f + 4.3f, 2.7f) - 0.5f) * 34f
                                        + (Mathf.PerlinNoise(wz * 0.055f + 11.1f, 8.9f) - 0.5f) * 14f;
                float wRock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(36f, 46f, slopeDeg));
                if (wx > cliffStart) wRock = Mathf.Max(wRock, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cliffStart, cliffStart + 6f, wx)));

                float wAlpine = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15.5f, 21.5f, altY)) *
                                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(115f, 155f, wz));
                float wDry = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(92f, 145f, wx)) * (1f - wAlpine * 0.85f);
                float wMeadow = Mathf.Clamp01(1f - Mathf.Max(wDry, wAlpine));

                float vegScale = 1f - wRock;
                float m = wMeadow * vegScale;
                float d = wDry * vegScale;
                float a = wAlpine * vegScale;
                float r = wRock;

                float sum = m + d + a + r;
                if (sum <= 1e-5f) { m = 1f; sum = 1f; }
                alphas[z, x, 0] = m / sum;
                alphas[z, x, 1] = d / sum;
                alphas[z, x, 2] = a / sum;
                alphas[z, x, 3] = r / sum;
            }
        }
        td.SetAlphamaps(0, 0, alphas);
        EditorUtility.SetDirty(td);
        AssetDatabase.SaveAssets();

        // 3. Monta a cena limpa (câmera + luz + terreno + GrassGenerationController)
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        Light sun = Object.FindFirstObjectByType<Light>();
        if (sun != null)
        {
            // Sol de fim de tarde (28°) cria profundidade e relevo nas folhas curvadas e torcidas
            sun.transform.rotation = Quaternion.Euler(28f, -44f, 0f);
            sun.color = new Color(1.0f, 0.93f, 0.82f);
            sun.intensity = 1.55f;
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.transform.position = new Vector3(70f, 11.5f, 54f);
            cam.transform.LookAt(new Vector3(162f, 15.0f, 140f));
            cam.farClipPlane = 600f;
            cam.fieldOfView = 50f;
            if (cam.GetComponent<UniversalAdditionalCameraData>() == null)
                cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        }

        GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
        terrainGo.name = "CampoMultibiomaTerrain";
        terrainGo.transform.position = Vector3.zero;
        Terrain terrain = terrainGo.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.basemapDistance = 300f;

        GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();

        // 4. Configura 4 perfis de crescimento bem distintos (Sprint 05) + habitats (Sprint 04)
        List<BladeType> speciesList = CreateFourDistinctBiomeSpecies();

        // Camadas permitidas: 0 (Prado), 1 (Encosta Seca), 2 (Planalto Alpino); 3 (Rocha) excluída
        List<GrassLayerConfig> grassLayers = new List<GrassLayerConfig>
        {
            new GrassLayerConfig(0, true),
            new GrassLayerConfig(1, true),
            new GrassLayerConfig(2, true),
            new GrassLayerConfig(3, false)
        };

        Material grassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/M_Grass.mat");

        SerializedObject so = new SerializedObject(ctrl);
        if (grassMat != null)
            so.FindProperty("_grassMaterial").objectReferenceValue = grassMat;

        so.FindProperty("_useFixedSeed").boolValue = true;
        so.FindProperty("_randomSeed").intValue = 2027;
        so.FindProperty("_noiseSpaceMode").enumValueIndex = (int)GrassNoiseSpaceMode.WorldMeters;
        so.FindProperty("_perlinWorldScaleMeters").floatValue = 24f;
        so.FindProperty("_clumpingWorldScaleMeters").floatValue = 10f;
        so.FindProperty("_minimumAcceptableNoise").floatValue = 0.01f;
        so.FindProperty("_targetBladesPerSquareMeter").floatValue = 52f;
        so.FindProperty("_leafDispersion").floatValue = 0.35f;
        so.FindProperty("_colorSourceMode").enumValueIndex = (int)GrassColorSourceMode.PalettePlusTerrain;
        so.FindProperty("_globalGrassSaturation").floatValue = 0.88f;
        so.FindProperty("_globalGrassIntensity").floatValue = 0.96f;
        so.FindProperty("_continuousFieldEnabled").boolValue = true;
        so.FindProperty("_applyContinuousTerrainMaterial").boolValue = true;
        so.FindProperty("_bladeCurvatureStrength").floatValue = 0.30f;
        so.FindProperty("_bladeCurvatureVariation").floatValue = 0.35f;
        so.FindProperty("_bladeTwistDegrees").floatValue = 20f;
        so.FindProperty("_bladeTwistVariation").floatValue = 0.35f;
        so.ApplyModifiedPropertiesWithoutUndo();

        ctrl.GrassLayersList.Clear();
        ctrl.GrassLayersList.AddRange(grassLayers);
        ctrl.BladeTypesList.Clear();
        ctrl.BladeTypesList.AddRange(speciesList);

        // Aplica preset LushField9Bands (IndirectInstanced + Compact16Bytes + Streaming + Campo Contínuo)
        ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 2.0f, budgetMiB: 256f);

        // 5. Gera e persiste mapas de terreno e cobertura ponderados por habitat
        Texture2D colorMap = TerrainColorMapGenerator.BakeAndSaveColorMapAsset(terrain, 1024, $"{GeneratedRoot}/CampoMultibioma_TerrainColorMap.png");
        Texture2D normalMap = TerrainColorMapGenerator.BakeAndSaveNormalMapAsset(terrain, 512, $"{GeneratedRoot}/CampoMultibioma_TerrainNormalMap.png");

        TerrainDataProcessor proc = new TerrainDataProcessor();
        proc.TryInitialize(terrain);
        GrassDistributionSettings distSettings = ctrl.BuildDistributionSettings(2027);
        var covResult = GrassCoverageMapGenerator.GenerateFullMaps(
            proc, ctrl.GrassLayersList, ctrl.BladeTypesList, distSettings,
            resolution: 512, generateMeanColorMap: true, regionalVariationScale: 12f);

        Texture2D covAsset = covResult.CoverageMap;
        Texture2D meanAsset = covResult.MeanColorMap;
        GrassCoverageMapGenerator.SaveMapsAsAssets(terrain, ref covAsset, ref meanAsset, GeneratedRoot);

        // Limpa texturas temporárias em memória após salvar os PNGs
        if (covResult.CoverageMap != null && covResult.CoverageMap != covAsset) Object.DestroyImmediate(covResult.CoverageMap);
        if (covResult.MeanColorMap != null && covResult.MeanColorMap != meanAsset) Object.DestroyImmediate(covResult.MeanColorMap);

        SerializedObject soMaps = new SerializedObject(ctrl);
        soMaps.FindProperty("_terrainColorMap").objectReferenceValue = colorMap;
        soMaps.FindProperty("_terrainNormalMap").objectReferenceValue = normalMap;
        soMaps.FindProperty("_grassCoverageMap").objectReferenceValue = covAsset;
        soMaps.FindProperty("_grassMeanColorMap").objectReferenceValue = meanAsset;
        soMaps.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[CampoMultibiomaSceneBuilder] Cena salva em {ScenePath} com 4 espécies multi-bioma, mapas em {GeneratedRoot} e IndirectInstanced + Streaming.");
    }

    public static List<BladeType> CreateFourDistinctBiomeSpecies()
    {
        // Espécie 0: Prado Largo (2 segmentos · curvatura moderada 0.30 · torção 15° · rigidez média 0.45)
        BladeType sp0 = new BladeType(
            "Prado Largo (2 segs)",
            new Vector2(0.085f, 0.56f),
            5f,
            new List<BladeSegment>
            {
                new BladeSegment(0.058f, 0.45f),
                new BladeSegment(0.024f, 0.35f)
            },
            GrassAppearancePreset.GreenMeadow
        );
        Gradient naturalMeadowGrad = new Gradient();
        naturalMeadowGrad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.14f, 0.23f, 0.10f), 0f),
                new GradientColorKey(new Color(0.26f, 0.41f, 0.16f), 0.55f),
                new GradientColorKey(new Color(0.45f, 0.56f, 0.24f), 1f)
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
        );
        sp0.Appearance.HeightGradient = naturalMeadowGrad;
        sp0.Appearance.SpeciesWeight = 2.0f;
        sp0.Appearance.TerrainColorInfluence = 0.28f;
        sp0.Appearance.RegionalVariationStrength = 0.22f;
        sp0.Appearance.ClumpVariationStrength = 0.16f;
        sp0.Appearance.BladeVariationStrength = 0.12f;
        sp0.ClumpSettings.BladesPerClump = 6;
        sp0.ClumpSettings.ClumpRadius = 0.22f;
        sp0.ClumpSettings.OpeningAngleDegrees = 22f;
        sp0.ClumpSettings.DominantDirectionDegrees = 35f;
        sp0.ClumpSettings.AngularDispersion = 0.45f;
        sp0.ClumpSettings.TiltDegrees = 12f;
        sp0.ClumpSettings.IndividualTiltVariationDegrees = 10f;
        sp0.ClumpSettings.UseCustomBladeShape = true;
        sp0.ClumpSettings.BladeCurvature = 0.30f;
        sp0.ClumpSettings.MaxTwistDegrees = 15f;
        sp0.ClumpSettings.Stiffness = 0.45f;
        sp0.ClumpSettings.RootFill.Enabled = true;
        sp0.ClumpSettings.RootFill.MaxFillBlades = 5;
        sp0.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
        sp0.HabitatSettings.UseAltitudeFilter = true;
        sp0.HabitatSettings.MinAltitudeMeters = 0f;
        sp0.HabitatSettings.MaxAltitudeMeters = 16f;
        sp0.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0f, 0.25f);
        sp0.HabitatSettings.UseSlopeFilter = true;
        sp0.HabitatSettings.MinSlopeDegrees = 0f;
        sp0.HabitatSettings.MaxSlopeDegrees = 30f;

        // Espécie 1: Capim Alto (3 segmentos · curvatura acentuada 0.52 · torção 35° · rigidez baixa 0.20)
        BladeType sp1 = new BladeType(
            "Capim Alto (3 segs)",
            new Vector2(0.065f, 1.15f),
            5f,
            new List<BladeSegment>
            {
                new BladeSegment(0.052f, 0.30f),
                new BladeSegment(0.034f, 0.30f),
                new BladeSegment(0.015f, 0.25f)
            },
            GrassAppearancePreset.GreenMeadow
        );
        Gradient tallGrad = new Gradient();
        tallGrad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.13f, 0.22f, 0.10f), 0f),
                new GradientColorKey(new Color(0.28f, 0.43f, 0.18f), 0.55f),
                new GradientColorKey(new Color(0.56f, 0.63f, 0.28f), 1f)
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
        );
        sp1.Appearance.HeightGradient = tallGrad;
        sp1.Appearance.SpeciesWeight = 1.2f;
        sp1.Appearance.TerrainColorInfluence = 0.22f;
        sp1.Appearance.RegionalVariationStrength = 0.22f;
        sp1.Appearance.ClumpVariationStrength = 0.16f;
        sp1.Appearance.BladeVariationStrength = 0.12f;
        sp1.ClumpSettings.BladesPerClump = 4;
        sp1.ClumpSettings.ClumpRadius = 0.19f;
        sp1.ClumpSettings.OpeningAngleDegrees = 24f;
        sp1.ClumpSettings.DominantDirectionDegrees = 55f;
        sp1.ClumpSettings.AngularDispersion = 0.35f;
        sp1.ClumpSettings.TiltDegrees = 14f;
        sp1.ClumpSettings.IndividualTiltVariationDegrees = 12f;
        sp1.ClumpSettings.UseCustomBladeShape = true;
        sp1.ClumpSettings.BladeCurvature = 0.52f;
        sp1.ClumpSettings.MaxTwistDegrees = 35f;
        sp1.ClumpSettings.Stiffness = 0.20f;
        sp1.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight>
        {
            new GrassSpeciesLayerWeight(0, 0.85f),
            new GrassSpeciesLayerWeight(1, 0.45f)
        };
        sp1.HabitatSettings.UseAltitudeFilter = true;
        sp1.HabitatSettings.MinAltitudeMeters = 2f;
        sp1.HabitatSettings.MaxAltitudeMeters = 20f;
        sp1.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0.15f, 0.25f);
        sp1.HabitatSettings.UseSlopeFilter = true;
        sp1.HabitatSettings.MinSlopeDegrees = 0f;
        sp1.HabitatSettings.MaxSlopeDegrees = 34f;

        // Espécie 2: Encosta Seca (2 segmentos · curvatura moderada 0.28 · torção 20° · rigidez média 0.50)
        BladeType sp2 = new BladeType(
            "Encosta Seca (2 segs fina)",
            new Vector2(0.030f, 0.48f),
            5f,
            new List<BladeSegment>
            {
                new BladeSegment(0.020f, 0.45f),
                new BladeSegment(0.008f, 0.35f)
            },
            GrassAppearancePreset.DryVegetation
        );
        sp2.Appearance.SpeciesWeight = 1.6f;
        sp2.Appearance.TerrainColorInfluence = 0.18f;
        sp2.Appearance.RegionalVariationStrength = 0.22f;
        sp2.Appearance.ClumpVariationStrength = 0.16f;
        sp2.Appearance.BladeVariationStrength = 0.12f;
        sp2.ClumpSettings.BladesPerClump = 7;
        sp2.ClumpSettings.ClumpRadius = 0.16f;
        sp2.ClumpSettings.OpeningAngleDegrees = 28f;
        sp2.ClumpSettings.DominantDirectionDegrees = 145f;
        sp2.ClumpSettings.AngularDispersion = 0.40f;
        sp2.ClumpSettings.TiltDegrees = 16f;
        sp2.ClumpSettings.IndividualTiltVariationDegrees = 15f;
        sp2.ClumpSettings.UseCustomBladeShape = true;
        sp2.ClumpSettings.BladeCurvature = 0.28f;
        sp2.ClumpSettings.MaxTwistDegrees = 20f;
        sp2.ClumpSettings.Stiffness = 0.50f;
        sp2.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(1, 1f) };
        sp2.HabitatSettings.UseAltitudeFilter = true;
        sp2.HabitatSettings.MinAltitudeMeters = 7f;
        sp2.HabitatSettings.MaxAltitudeMeters = 28f;
        sp2.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0.20f, 0.20f);
        sp2.HabitatSettings.UseSlopeFilter = true;
        sp2.HabitatSettings.MinSlopeDegrees = 0f;
        sp2.HabitatSettings.MaxSlopeDegrees = 40f;

        // Espécie 3: Relva Alpina (1 segmento · curvatura baixa 0.12 · torção 5° · rigidez alta 0.80)
        BladeType sp3 = new BladeType(
            "Relva Alpina (1 seg curta)",
            new Vector2(0.045f, 0.28f),
            5f,
            new List<BladeSegment>
            {
                new BladeSegment(0.022f, 0.55f)
            },
            GrassAppearancePreset.Autumn
        );
        sp3.Appearance.SpeciesWeight = 1.5f;
        sp3.Appearance.TerrainColorInfluence = 0.15f;
        sp3.Appearance.RegionalVariationStrength = 0.26f;
        sp3.Appearance.ClumpVariationStrength = 0.20f;
        sp3.Appearance.BladeVariationStrength = 0.14f;
        sp3.ClumpSettings.BladesPerClump = 8;
        sp3.ClumpSettings.ClumpRadius = 0.14f;
        sp3.ClumpSettings.OpeningAngleDegrees = 32f;
        sp3.ClumpSettings.DominantDirectionDegrees = 210f;
        sp3.ClumpSettings.AngularDispersion = 0.55f;
        sp3.ClumpSettings.TiltDegrees = 20f;
        sp3.ClumpSettings.IndividualTiltVariationDegrees = 18f;
        sp3.ClumpSettings.UseCustomBladeShape = true;
        sp3.ClumpSettings.BladeCurvature = 0.12f;
        sp3.ClumpSettings.MaxTwistDegrees = 5f;
        sp3.ClumpSettings.Stiffness = 0.80f;
        sp3.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(2, 1f) };
        sp3.HabitatSettings.UseAltitudeFilter = true;
        sp3.HabitatSettings.MinAltitudeMeters = 14f;
        sp3.HabitatSettings.MaxAltitudeMeters = 36f;
        sp3.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0.20f, 0f);
        sp3.HabitatSettings.UseSlopeFilter = true;
        sp3.HabitatSettings.MinSlopeDegrees = 0f;
        sp3.HabitatSettings.MaxSlopeDegrees = 45f;

        return new List<BladeType> { sp0, sp1, sp2, sp3 };
    }

    private static Texture2D CreateOrUpdateSoilTexture(string assetPath, Color colA, Color colB, int seed)
    {
        const int sz = 128;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGB24, false, false);
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                // Ruído tileable suave sem padrão quadriculado (projeção toroidal em 4D -> 2 pares Perlin)
                float ax = (x / (float)sz) * Mathf.PI * 2f;
                float ay = (y / (float)sz) * Mathf.PI * 2f;
                float n1 = Mathf.PerlinNoise(Mathf.Cos(ax) * 1.4f + seed, Mathf.Sin(ax) * 1.4f + Mathf.Cos(ay) * 1.4f + seed * 0.7f);
                float n2 = Mathf.PerlinNoise(Mathf.Sin(ay) * 2.2f + seed * 1.3f, Mathf.Cos(ax) * 2.2f + seed * 0.3f);
                float n3 = GrassDistributionSampler.DeterministicHash01((uint)seed, x, y, 0, 1u);
                float t = Mathf.Clamp01(n1 * 0.45f + n2 * 0.40f + n3 * 0.15f);
                tex.SetPixel(x, y, Color.Lerp(colA, colB, t));
            }
        }
        tex.Apply(false, false);

        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        if (AssetImporter.GetAtPath(assetPath) is TextureImporter imp)
        {
            imp.sRGBTexture = true;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static TerrainLayer CreateOrUpdateTerrainLayer(string assetPath, Texture2D diffuse, Vector2 tileSize)
    {
        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(assetPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, assetPath);
        }

        layer.diffuseTexture = diffuse;
        layer.tileSize = tileSize;
        layer.tileOffset = Vector2.zero;
        layer.diffuseRemapMin = Vector4.zero;
        layer.diffuseRemapMax = Vector4.one;
        EditorUtility.SetDirty(layer);
        return layer;
    }
}
