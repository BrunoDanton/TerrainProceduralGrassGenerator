using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Exporta evidências visuais comparáveis e medições de renderização da Sprint 02 (Fases 5 a 8):
/// - Fade geométrico desligado vs. ligado na transição 50–90 m
/// - Câmera elevada (Distance3D vs. HorizontalXZ)
/// - Mistura de cor (raiz + distância) e normais (DebugMode 0, 2, 3) sem escurecimento duplicado
/// - Vento + interação com jogador (com M_InteractionFade atribuído)
/// - Métricas de cobertura de pixels e tempo de renderização por quadro
/// </summary>
public static class Sprint02ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 02 Evidence")]
    public static void ExportSprint02Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-02"));
        Directory.CreateDirectory(outDir);

        TerrainData td = new TerrainData
        {
            heightmapResolution = 65,
            alphamapResolution = 64,
            size = new Vector3(160f, 12f, 160f)
        };

        float[,] heights = new float[65, 65];
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                float u = x / 64f;
                float v = z / 64f;
                heights[z, x] = Mathf.Clamp01(0.12f + 0.14f * Mathf.Sin(u * Mathf.PI) + 0.08f * v);
            }
        }
        td.SetHeights(0, 0, heights);

        Texture2D texGrass = CreateCheckerTexture(new Color(0.17f, 0.50f, 0.13f, 1f), new Color(0.22f, 0.58f, 0.17f, 1f));
        Texture2D texSoil = CreateCheckerTexture(new Color(0.45f, 0.34f, 0.20f, 1f), new Color(0.39f, 0.28f, 0.16f, 1f));

        TerrainLayer layer0 = new TerrainLayer
        {
            diffuseTexture = texGrass,
            tileSize = new Vector2(8f, 8f),
            diffuseRemapMin = Vector4.zero,
            diffuseRemapMax = Vector4.one
        };
        TerrainLayer layer1 = new TerrainLayer
        {
            diffuseTexture = texSoil,
            tileSize = new Vector2(8f, 8f),
            diffuseRemapMin = Vector4.zero,
            diffuseRemapMax = Vector4.one
        };
        td.terrainLayers = new[] { layer0, layer1 };

        float[,,] alphas = new float[64, 64, 2];
        for (int z = 0; z < 64; z++)
            for (int x = 0; x < 64; x++)
            {
                float t = Mathf.Clamp01((x - 42f) / 14f) * 0.45f;
                alphas[z, x, 0] = 1f - t;
                alphas[z, x, 1] = t;
            }
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("__Sprint02_Terrain");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        GameObject lightGo = new GameObject("__Sprint02_Light");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.3f;
        lightGo.transform.rotation = Quaternion.Euler(40f, -35f, 0f);

        GameObject camGo = new GameObject("__Sprint02_Cam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.72f, 0.90f, 1f);
        cam.fieldOfView = 55f;
        cam.farClipPlane = 500f;

        GameObject playerSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        playerSphere.name = "__Sprint02_PlayerMarker";
        playerSphere.transform.localScale = Vector3.one * 1.4f;
        playerSphere.SetActive(false);

        Texture2D colorMap = null;
        Texture2D normalMap = null;
        Texture2D paletteLut = null;
        Material grassMat = null;
        Material terrainMat = null;
        RenderTexture rt = null;

        try
        {
            colorMap = TerrainColorMapGenerator.BakeColorMap(terrain, 512, generateMipmaps: false);
            normalMap = TerrainColorMapGenerator.BakeWorldNormalMap(terrain, 256, generateMipmaps: false);
            terrainMat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            terrain.materialTemplate = terrainMat;

            Material baseGrassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/M_Grass.mat");
            grassMat = new Material(baseGrassMat);

            List<BladeSegment> segs = new List<BladeSegment>
            {
                new BladeSegment(0.04f, 0.5f),
                new BladeSegment(0.015f, 0.3f)
            };
            BladeType bt = new BladeType("Sprint02Blade", new Vector2(0.08f, 0.95f), 5f, segs, GrassAppearancePreset.GreenMeadow);
            GrassPaletteLutBuilder.BuildOrUpdateLut(new List<BladeType> { bt }, ref paletteLut, null, null);

            TerrainColorMapGenerator.GetTerrainWorldParams(terrain, out Vector4 tPos, out Vector4 tSize);
            grassMat.SetTexture("_TerrainColorMap", colorMap);
            grassMat.SetFloat("_HasTerrainColorMap", 1f);
            grassMat.SetTexture("_TerrainNormalMap", normalMap);
            grassMat.SetFloat("_HasTerrainNormalMap", 1f);
            grassMat.SetTexture("_GrassPaletteLUT", paletteLut);
            grassMat.SetFloat("_GrassPaletteCount", 1f);
            grassMat.SetVector("_TerrainWorldPosition", tPos);
            grassMat.SetVector("_TerrainWorldSize", tSize);
            grassMat.SetFloat("_ColorSourceMode", 2f); // PalettePlusTerrain
            grassMat.SetFloat("_TerrainColorInfluence", 0.45f);
            grassMat.SetFloat("_RegionalVariationScale", 12f);
            grassMat.SetVector("_VariationStrengths", new Vector4(0.16f, 0.12f, 0.08f, 0f));
            grassMat.SetVector("_MaxHsvShifts", new Vector4(0.04f, 0.12f, 0.16f, 0f));
            grassMat.SetColor("_GlobalGrassTint", Color.white);
            grassMat.SetFloat("_GlobalGrassIntensity", 1.0f);
            grassMat.SetFloat("_GlobalGrassSaturation", 1.0f);
            grassMat.SetFloat("_RootBlendStrength", 0.9f);
            grassMat.SetFloat("_RootBlendHeight", 0.45f);
            grassMat.SetFloat("_ColorBlendStart", 30f);
            grassMat.SetFloat("_ColorBlendEnd", 90f);
            grassMat.SetFloat("_DistanceColorBlendStrength", 1.0f);
            grassMat.SetFloat("_RootNormalBlendStrength", 0.6f);
            grassMat.SetFloat("_DistanceNormalBlendStrength", 1.0f);
            grassMat.SetFloat("_MeshHasBakedTerrainColor", 0f);
            grassMat.SetFloat("_DistanceFadeStart", 50f);
            grassMat.SetFloat("_DistanceFadeEnd", 90f);
            grassMat.SetFloat("_DistanceFadeVariation", 4f);
            grassMat.SetFloat("_UseHorizontalDistanceMetric", 0f);
            grassMat.SetFloat("_DebugVisualizationMode", 0f);
            grassMat.SetFloat("_WindStrength", 0.5f);
            grassMat.SetVector("_WindParams", new Vector4(0.707f, 0.35f, 0.707f, 2.5f));
            grassMat.SetVector("_InteractionPos", new Vector4(0f, -1e6f, 0f, 0f));
            grassMat.SetFloat("_InteractionRadius", 3.5f);

            TerrainDataProcessor proc = new TerrainDataProcessor();
            proc.TryInitialize(terrain);

            GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
            container.transform.SetParent(terrainGo.transform, false);

            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, grassMat);
            List<GrassChunk> chunks = builder.BuildGrassChunksList(
                chunkSize: 32,
                grassDensity: 3,
                leafDispersion: 0.35f,
                grassLayersList: new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) },
                bladeTypesList: new List<BladeType> { bt },
                minTextureWeight: 0.1f,
                perlinNoiseScale: 0.1f,
                clumpingScale: 10f,
                minimumAcceptableNoise: 0f,
                maxVerticesPerChunk: 120000,
                terrainNormalBlend: 0.7f,
                minScaleMultiplier: 0.85f,
                maxScaleMultiplier: 1.25f,
                hasTerrainColorMap: true,
                deformationBoundsPadding: 1f,
                out GrassGenerationMetrics genMetrics,
                randomSeed: 1337
            );

            rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;

            Texture2D Capture(out double renderMs)
            {
                Stopwatch sw = Stopwatch.StartNew();
                cam.Render();
                sw.Stop();
                renderMs = sw.Elapsed.TotalMilliseconds;

                Texture2D tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply(false, false);
                RenderTexture.active = prev;
                return tex;
            }

            // 1. Fase 5: Fade OFF vs Fade ON olhando sobre a faixa 30–110 m (com vento ativo)
            Vector3 lookPos = new Vector3(80f, terrain.SampleHeight(new Vector3(80f, 0f, 20f)) + 3.2f, 20f);
            Vector3 lookAt = new Vector3(80f, terrain.SampleHeight(new Vector3(80f, 0f, 95f)) + 0.5f, 95f);
            camGo.transform.position = lookPos;
            camGo.transform.LookAt(lookAt);

            grassMat.SetFloat("_DistanceFadeEnabled", 0f);
            Texture2D imgFadeOff = Capture(out double msFadeOff);

            grassMat.SetFloat("_DistanceFadeEnabled", 1f);
            Texture2D imgFadeOn = Capture(out double msFadeOn);

            SaveSideBySide(Path.Combine(outDir, "phase5-fade-off-vs-on.png"), imgFadeOff, imgFadeOn);
            Object.DestroyImmediate(imgFadeOff);
            Object.DestroyImmediate(imgFadeOn);

            // 2. Fase 5 (Câmera elevada): Y=+75 m olhando para (80, y, 80) em Distance3D vs HorizontalXZ
            Vector3 elevTarget = new Vector3(80f, terrain.SampleHeight(new Vector3(80f, 0f, 80f)), 80f);
            camGo.transform.position = new Vector3(80f, elevTarget.y + 75f, 45f);
            camGo.transform.LookAt(elevTarget);
            grassMat.SetFloat("_DistanceFadeEnabled", 1f);

            grassMat.SetFloat("_UseHorizontalDistanceMetric", 0f);
            Texture2D imgElev3D = Capture(out double msElev3D);

            grassMat.SetFloat("_UseHorizontalDistanceMetric", 1f);
            Texture2D imgElevXZ = Capture(out double msElevXZ);

            SaveSideBySide(Path.Combine(outDir, "phase5-elevated-camera-3d-vs-xz.png"), imgElev3D, imgElevXZ);
            Object.DestroyImmediate(imgElev3D);
            Object.DestroyImmediate(imgElevXZ);

            // 3. Fase 6: Mistura de cor/normais (Lit Normal vs DebugMode=2 Fade/Blend vs DebugMode=3 World Normals)
            grassMat.SetFloat("_UseHorizontalDistanceMetric", 0f);
            camGo.transform.position = lookPos;
            camGo.transform.LookAt(lookAt);

            grassMat.SetFloat("_DebugVisualizationMode", 0f);
            Texture2D imgLit = Capture(out double msLit);

            grassMat.SetFloat("_DebugVisualizationMode", 2f);
            Texture2D imgDebugFade = Capture(out double msDebugFade);

            grassMat.SetFloat("_DebugVisualizationMode", 3f);
            Texture2D imgDebugNormal = Capture(out double msDebugNormal);

            SaveThreeUp(Path.Combine(outDir, "phase6-color-and-normal-blend.png"), imgLit, imgDebugFade, imgDebugNormal);
            Object.DestroyImmediate(imgLit);
            Object.DestroyImmediate(imgDebugFade);
            Object.DestroyImmediate(imgDebugNormal);

            // 4. Fase 7: Vento puro vs Vento + Interação com esfera do jogador
            grassMat.SetFloat("_DebugVisualizationMode", 0f);
            grassMat.SetFloat("_DistanceFadeEnabled", 1f);
            Vector3 interactSpot = new Vector3(80f, terrain.SampleHeight(new Vector3(80f, 0f, 60f)) + 0.7f, 60f);
            camGo.transform.position = new Vector3(80f, interactSpot.y + 2.8f, 52.5f);
            camGo.transform.LookAt(interactSpot);

            playerSphere.SetActive(false);
            grassMat.SetVector("_InteractionPos", new Vector4(0f, -1e6f, 0f, 0f));
            Texture2D imgWindOnly = Capture(out double msWindOnly);

            playerSphere.transform.position = interactSpot;
            playerSphere.SetActive(true);
            grassMat.SetVector("_InteractionPos", new Vector4(interactSpot.x, interactSpot.y - 0.5f, interactSpot.z, 1.3f));
            grassMat.SetFloat("_InteractionRadius", 3.5f);
            Texture2D imgWindInteract = Capture(out double msWindInteract);

            int changedPixels = CountChangedPixels(imgWindOnly, imgWindInteract, 0.06f);
            SaveSideBySide(Path.Combine(outDir, "phase7-wind-and-interaction.png"), imgWindOnly, imgWindInteract);
            Object.DestroyImmediate(imgWindOnly);
            Object.DestroyImmediate(imgWindInteract);

            // 5. Registra medições de renderização síncrona (Editor/Shader Graph)
            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Medições da Captura — Sprint 02 (Shader Graph `M_Grass`)");
            md.AppendLine();
            md.AppendLine($"- Chunks gerados: `{chunks.Count}` | Folhas: `{genMetrics.TotalBlades:N0}` | Vértices: `{genMetrics.TotalVertices:N0}`");
            md.AppendLine($"- Resolução por painel: `640×360` | Fade: `50–90 m` (`±4 m`) | Cor: `30–90 m` | Normais: `60%` raiz / `100%` distância");
            md.AppendLine($"- Pixels alterados por interação do jogador (sem vs. com esfera em `r=3,5 m`): **`{changedPixels:N0}`**");
            md.AppendLine();
            md.AppendLine("| Cenário | Tempo `Camera.Render()` (ms) |");
            md.AppendLine("|---|---:|");
            md.AppendLine($"| Fase 5 — Fade desligado (vento ativo) | {msFadeOff.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 5 — Fade ligado (`50–90 m`, vento ativo) | {msFadeOn.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 5 — Câmera elevada (`Y=+75 m`, `Distance3D`) | {msElev3D.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 5 — Câmera elevada (`Y=+75 m`, `HorizontalXZ`) | {msElevXZ.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 6 — Lit normal (`DebugMode=0`) | {msLit.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 6 — Diagnóstico Fade/Blend (`DebugMode=2`) | {msDebugFade.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 6 — Diagnóstico Normais (`DebugMode=3`) | {msDebugNormal.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 7 — Vento puro | {msWindOnly.ToString("F2", pt)} |");
            md.AppendLine($"| Fase 7 — Vento + Interação (`r=3,5 m`) | {msWindInteract.ToString("F2", pt)} |");

            File.WriteAllText(Path.Combine(outDir, "phase8-profiler-metrics.md"), md.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint02ValidationExporter] Evidências salvas em: {outDir} (chunks={chunks.Count}, blades={genMetrics.TotalBlades}, interactDiffPx={changedPixels}).");
        }
        finally
        {
            cam.targetTexture = null;
            if (rt != null) Object.DestroyImmediate(rt);
            if (colorMap != null) Object.DestroyImmediate(colorMap);
            if (normalMap != null) Object.DestroyImmediate(normalMap);
            if (paletteLut != null) Object.DestroyImmediate(paletteLut);
            if (grassMat != null) Object.DestroyImmediate(grassMat);
            if (terrainMat != null) Object.DestroyImmediate(terrainMat);
            Object.DestroyImmediate(playerSphere);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(layer0);
            Object.DestroyImmediate(layer1);
            Object.DestroyImmediate(texGrass);
            Object.DestroyImmediate(texSoil);
        }
    }

    private static int CountChangedPixels(Texture2D a, Texture2D b, float threshold)
    {
        Color32[] pa = a.GetPixels32();
        Color32[] pb = b.GetPixels32();
        int th = Mathf.RoundToInt(threshold * 255f);
        int diff = 0;
        int len = Mathf.Min(pa.Length, pb.Length);
        for (int i = 0; i < len; i++)
        {
            if (Mathf.Abs(pa[i].r - pb[i].r) > th || Mathf.Abs(pa[i].g - pb[i].g) > th || Mathf.Abs(pa[i].b - pb[i].b) > th)
                diff++;
        }
        return diff;
    }

    private static void SaveSideBySide(string path, Texture2D left, Texture2D right)
    {
        int w = left.width;
        int h = left.height;
        int gap = 4;
        Texture2D combined = new Texture2D(w * 2 + gap, h, TextureFormat.RGB24, false);
        Color32[] bg = new Color32[combined.width * h];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(24, 24, 24, 255);
        combined.SetPixels32(bg);
        combined.SetPixels(0, 0, w, h, left.GetPixels());
        combined.SetPixels(w + gap, 0, w, h, right.GetPixels());
        combined.Apply(false, false);
        File.WriteAllBytes(path, combined.EncodeToPNG());
        Object.DestroyImmediate(combined);
    }

    private static void SaveThreeUp(string path, Texture2D a, Texture2D b, Texture2D c)
    {
        int w = a.width;
        int h = a.height;
        int gap = 4;
        Texture2D combined = new Texture2D(w * 3 + gap * 2, h, TextureFormat.RGB24, false);
        Color32[] bg = new Color32[combined.width * h];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(24, 24, 24, 255);
        combined.SetPixels32(bg);
        combined.SetPixels(0, 0, w, h, a.GetPixels());
        combined.SetPixels(w + gap, 0, w, h, b.GetPixels());
        combined.SetPixels((w + gap) * 2, 0, w, h, c.GetPixels());
        combined.Apply(false, false);
        File.WriteAllBytes(path, combined.EncodeToPNG());
        Object.DestroyImmediate(combined);
    }

    private static Texture2D CreateCheckerTexture(Color a, Color b)
    {
        Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false, false);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                tex.SetPixel(x, y, ((x / 4 + y / 4) % 2 == 0) ? a : b);
        tex.Apply(false, false);
        return tex;
    }
}
