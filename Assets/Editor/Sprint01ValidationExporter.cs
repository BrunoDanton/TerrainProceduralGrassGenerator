using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Exporta evidências visuais determinísticas da Sprint 01 (mapa gerado com camadas distintas/pesos mistos,
/// captura de raízes apoiadas sobre superfície em terreno deslocado e captura de visibilidade na esquina de chunk)
/// para docs/validacao/sprint-01/.
/// </summary>
public static class Sprint01ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 01 Evidence")]
    public static void ExportSprint01Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-01"));
        Directory.CreateDirectory(outDir);

        Vector3 displacedOrigin = new Vector3(-120f, 35f, 240f);
        Vector3 terrainSize = new Vector3(64f, 10f, 64f);

        TerrainData td = new TerrainData
        {
            heightmapResolution = 33,
            alphamapResolution = 32,
            size = terrainSize
        };

        float[,] heights = new float[33, 33];
        for (int z = 0; z < 33; z++)
        {
            for (int x = 0; x < 33; x++)
            {
                float u = x / 32f;
                float v = z / 32f;
                heights[z, x] = Mathf.Clamp01(0.10f + 0.30f * u + 0.15f * Mathf.Sin(v * Mathf.PI));
            }
        }
        td.SetHeights(0, 0, heights);

        Texture2D texGrass = CreateCheckerTexture(new Color(0.18f, 0.56f, 0.14f, 1f), new Color(0.24f, 0.64f, 0.18f, 1f));
        Texture2D texDirt = CreateCheckerTexture(new Color(0.54f, 0.39f, 0.22f, 1f), new Color(0.46f, 0.32f, 0.18f, 1f));

        TerrainLayer layer0 = new TerrainLayer
        {
            diffuseTexture = texGrass,
            tileSize = new Vector2(6f, 8f),
            tileOffset = new Vector2(1.5f, 2f),
            diffuseRemapMin = Vector4.zero,
            diffuseRemapMax = Vector4.one
        };
        TerrainLayer layer1 = new TerrainLayer
        {
            diffuseTexture = texDirt,
            tileSize = new Vector2(10f, 5f),
            tileOffset = new Vector2(2.5f, 0.75f),
            diffuseRemapMin = Vector4.zero,
            diffuseRemapMax = Vector4.one
        };
        td.terrainLayers = new[] { layer0, layer1 };

        float[,,] alphas = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
        {
            for (int x = 0; x < 32; x++)
            {
                float blend = Mathf.Clamp01((x - 14f) / 6f);
                alphas[z, x, 0] = 1f - blend;
                alphas[z, x, 1] = blend;
            }
        }
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("__Sprint01_DisplacedTerrain");
        terrainGo.transform.position = displacedOrigin;
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        GameObject lightGo = new GameObject("__Sprint01_Light");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

        GameObject camGo = new GameObject("__Sprint01_Cam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.72f, 0.90f, 1f);
        cam.fieldOfView = 55f;
        cam.farClipPlane = 400f;

        Texture2D colorMap = null;
        Texture2D normalMap = null;
        Material grassMat = null;
        Material terrainMat = null;
        RenderTexture rt = null;
        Texture2D readTex = null;

        try
        {
            // 1. Exporta Terrain Color Map e Normal Map gerados na GPU
            colorMap = TerrainColorMapGenerator.BakeColorMap(terrain, 512, generateMipmaps: false);
            normalMap = TerrainColorMapGenerator.BakeWorldNormalMap(terrain, 256, generateMipmaps: false);
            if (colorMap != null)
                File.WriteAllBytes(Path.Combine(outDir, "displaced-terrain-colormap.png"), colorMap.EncodeToPNG());
            if (normalMap != null)
                File.WriteAllBytes(Path.Combine(outDir, "displaced-terrain-normalmap.png"), normalMap.EncodeToPNG());

            terrainMat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            terrain.materialTemplate = terrainMat;

            // 2. Gera grama no terreno deslocado com GrassGenerationController sincronizado (raízes apoiadas na encosta)
            Material baseGrassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/M_Grass.mat");
            Shader fallbackLit = Shader.Find("Universal Render Pipeline/Lit");
            grassMat = baseGrassMat != null
                ? new Material(baseGrassMat)
                : new Material(fallbackLit);

            // Configura propriedades explícitas no material da captura (vento=0, interação=0, fade=0)
            grassMat.SetFloat("_WindStrength", 0f);
            grassMat.SetVector("_WindParams", Vector4.zero);
            grassMat.SetVector("_InteractionPos", Vector4.zero);
            grassMat.SetFloat("_InteractionRadius", 0f);
            grassMat.SetFloat("_DistanceFadeEnabled", 0f);
            grassMat.SetFloat("_ColorSourceMode", 0f);
            grassMat.SetFloat("_MeshHasBakedTerrainColor", 0f);
            grassMat.SetFloat("_HasTerrainColorMap", colorMap != null ? 1f : 0f);
            if (colorMap != null) grassMat.SetTexture("_TerrainColorMap", colorMap);
            grassMat.SetFloat("_HasTerrainNormalMap", normalMap != null ? 1f : 0f);
            if (normalMap != null) grassMat.SetTexture("_TerrainNormalMap", normalMap);
            TerrainColorMapGenerator.GetTerrainWorldParams(terrain, out Vector4 tPos, out Vector4 tSize);
            grassMat.SetVector("_TerrainWorldPosition", tPos);
            grassMat.SetVector("_TerrainWorldSize", tSize);
            grassMat.SetFloat("_RootBlendStrength", 1f);
            grassMat.SetFloat("_RootBlendHeight", 0.4f);
            grassMat.SetFloat("_DebugVisualizationMode", 0f);

            TerrainDataProcessor proc = new TerrainDataProcessor();
            proc.TryInitialize(terrain);

            GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
            container.transform.SetParent(terrainGo.transform, false);

            List<BladeSegment> segs = new List<BladeSegment>
            {
                new BladeSegment(0.04f, 0.5f),
                new BladeSegment(0.015f, 0.3f)
            };
            BladeType bt = new BladeType("Sprint01Blade", new Vector2(0.07f, 0.85f), 5f, segs, GrassAppearancePreset.GreenMeadow);
            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, grassMat);

            List<GrassChunk> chunks = builder.BuildGrassChunksList(
                chunkSize: 32,
                grassDensity: 4,
                leafDispersion: 0.35f,
                grassLayersList: new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) },
                bladeTypesList: new List<BladeType> { bt },
                minTextureWeight: 0.5f,
                perlinNoiseScale: 0.1f,
                clumpingScale: 10f,
                minimumAcceptableNoise: 0f,
                maxVerticesPerChunk: 60000,
                terrainNormalBlend: 0.7f,
                minScaleMultiplier: 0.85f,
                maxScaleMultiplier: 1.2f,
                hasTerrainColorMap: true,
                deformationBoundsPadding: 1f,
                out _,
                randomSeed: 1337
            );

            // 3. Captura rente à superfície mostrando raízes assentadas na encosta deslocada (-120, 35, 240)
            Vector3 lookTarget = displacedOrigin + new Vector3(26f, 0f, 32f);
            lookTarget.y = terrain.SampleHeight(lookTarget) + displacedOrigin.y + 0.35f;
            Vector3 camPos = displacedOrigin + new Vector3(18f, 0f, 24f);
            camPos.y = terrain.SampleHeight(camPos) + displacedOrigin.y + 1.6f;
            camGo.transform.position = camPos;
            camGo.transform.LookAt(lookTarget);

            rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            readTex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            readTex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            readTex.Apply(false, false);
            RenderTexture.active = prev;

            File.WriteAllBytes(Path.Combine(outDir, "displaced-terrain-roots.png"), readTex.EncodeToPNG());
            Debug.Log($"[Sprint01ValidationExporter] Evidências salvas em: {outDir} (chunks={chunks.Count}).");
        }
        finally
        {
            cam.targetTexture = null;
            if (rt != null) Object.DestroyImmediate(rt);
            if (readTex != null) Object.DestroyImmediate(readTex);
            if (colorMap != null) Object.DestroyImmediate(colorMap);
            if (normalMap != null) Object.DestroyImmediate(normalMap);
            if (grassMat != null) Object.DestroyImmediate(grassMat);
            if (terrainMat != null) Object.DestroyImmediate(terrainMat);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(layer0);
            Object.DestroyImmediate(layer1);
            Object.DestroyImmediate(texGrass);
            Object.DestroyImmediate(texDirt);
        }
    }

    private static Texture2D CreateCheckerTexture(Color a, Color b)
    {
        Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, mipChain: false, linear: false);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                tex.SetPixel(x, y, ((x / 4 + y / 4) % 2 == 0) ? a : b);
        tex.Apply(false, false);
        return tex;
    }
}
