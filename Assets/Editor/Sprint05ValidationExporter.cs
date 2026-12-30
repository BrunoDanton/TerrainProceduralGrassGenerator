using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Exporta todas as evidências de aceite da Sprint 05 (#8 · Definir perfis de crescimento):
/// 1. Comparativo visual lado a lado das 4 silhuetas dos perfis de CampoMultibioma (1, 2 e 3 segmentos + largura/altura/inclinação);
/// 2. Relatório de células densas comparando menor e maior perfil, divisão automática de malhas (0 truncamento),
///    índices válidos (UInt16 e UInt32) e paridade ChunkMeshes vs. IndirectInstanced (LOD 0);
/// 3. Captura panorâmica da cena CampoMultibioma.unity em renderização URP real.
/// </summary>
public static class Sprint05ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 05 Evidence")]
    public static void ExportSprint05Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-05"));
        Directory.CreateDirectory(outDir);

        // Garante que CampoMultibioma.unity está atualizada
        CampoMultibiomaSceneBuilder.BuildCampoMultibiomaScene();

        ExportSilhouettesComparison(outDir);
        ExportDenseCellsAndParityReport(outDir);
        ExportCampoMultibiomaOverview(outDir);

        Debug.Log($"[Sprint05ValidationExporter] Evidências da Sprint 05 exportadas em {outDir}.");
    }

    private static void ExportSilhouettesComparison(string outDir)
    {
        // Cria cena temporária limpa de estúdio para renderizar os 4 perfis lado a lado na mesma escala métrica
        List<BladeType> species = CampoMultibiomaSceneBuilder.CreateFourDistinctBiomeSpecies();
        // Ordena da menor (Relva Alpina 0.28 m) para a maior (Capim Alto 1.15 m) para leitura imediata das silhuetas
        BladeType[] ordered = { species[3], species[2], species[0], species[1] };

        GameObject stageRoot = new GameObject("__Sprint05_StudioStage");
        List<Object> tempAssets = new List<Object>();
        RenderTexture rt = null;
        Texture2D readTex = null;

        try
        {
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material groundMat = new Material(unlitShader) { color = new Color(0.16f, 0.17f, 0.18f, 1f) };
            tempAssets.Add(groundMat);

            // Chão do estúdio + linhas de referência de altura a 0.25, 0.50, 0.75 e 1.00 m
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(stageRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.025f, 0f);
            floor.transform.localScale = new Vector3(5.0f, 0.05f, 2.0f);
            floor.GetComponent<Renderer>().sharedMaterial = groundMat;

            Material rulerMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? unlitShader)
            {
                color = new Color(0.42f, 0.46f, 0.52f, 1f)
            };
            tempAssets.Add(rulerMat);

            float[] rulerHeights = { 0.25f, 0.50f, 0.75f, 1.00f };
            for (int r = 0; r < rulerHeights.Length; r++)
            {
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.transform.SetParent(stageRoot.transform, false);
                bar.transform.position = new Vector3(0f, rulerHeights[r], 0.45f);
                bar.transform.localScale = new Vector3(4.2f, 0.008f, 0.008f);
                bar.GetComponent<Renderer>().sharedMaterial = rulerMat;
            }

            // Posiciona os 4 tufos lado a lado (escala 1:1 real em metros)
            float[] xPositions = { -1.35f, -0.45f, 0.45f, 1.35f };
            for (int i = 0; i < ordered.Length; i++)
            {
                BladeType sp = ordered[i];
                int fillCount = sp.ClumpSettings.RootFill.Enabled ? sp.ClumpSettings.RootFill.MaxFillBlades : 0;
                Mesh m = GrassMeshBuilder.BuildSharedLodReferenceMesh(
                    sp,
                    geometryTier: 0,
                    clumpBladeCount: sp.ClumpSettings.BladesPerClump,
                    variantSeed: 2027 + i * 31,
                    meshName: $"Silhouette_{sp.Name}",
                    fillBladeCount: fillCount
                );
                tempAssets.Add(m);

                // Pinta cada vértice pela paleta real da espécie (em função de UV0.y) para clareza visual no estúdio
                Vector2[] uv0 = m.uv;
                Color[] cols = new Color[m.vertexCount];
                for (int v = 0; v < m.vertexCount; v++)
                {
                    Color c = sp.Appearance.HeightGradient.Evaluate(Mathf.Clamp01(uv0[v].y));
                    cols[v] = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
                }
                m.colors = cols;

                Material spMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? unlitShader);
                spMat.color = sp.Appearance.EvaluateMeanVegetationColor();
                spMat.SetInt("_Cull", (int)CullMode.Off);
                tempAssets.Add(spMat);

                GameObject go = new GameObject($"Profile_{i}_{sp.Name}");
                go.transform.SetParent(stageRoot.transform, false);
                go.transform.position = new Vector3(xPositions[i], 0f, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = spMat;
            }

            // Iluminação e câmera ortográfica/teleobjetiva para comparar alturas e larguras sem distorção
            GameObject camGo = new GameObject("__StudioCam");
            camGo.transform.SetParent(stageRoot.transform, false);
            camGo.transform.position = new Vector3(0f, 0.58f, -3.6f);
            camGo.transform.LookAt(new Vector3(0f, 0.55f, 0f));
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 0.72f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 20f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.11f, 0.13f, 1f);
            cam.cullingMask = ~0;
            camGo.AddComponent<UniversalAdditionalCameraData>();

            const int w = 1024;
            const int h = 360;
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            readTex = new Texture2D(w, h, TextureFormat.RGB24, false);
            readTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            readTex.Apply(false, false);
            RenderTexture.active = prev;

            File.WriteAllBytes(Path.Combine(outDir, "species-silhouettes-comparison.png"), readTex.EncodeToPNG());
        }
        finally
        {
            if (rt != null) rt.Release();
            if (rt != null) Object.DestroyImmediate(rt);
            if (readTex != null) Object.DestroyImmediate(readTex);
            for (int i = 0; i < tempAssets.Count; i++)
                if (tempAssets[i] != null) Object.DestroyImmediate(tempAssets[i]);
            Object.DestroyImmediate(stageRoot);
        }
    }

    private static void ExportDenseCellsAndParityReport(string outDir)
    {
        // Terreno denso 16×16 m 100% pintado para testar menor e maior perfil com limite estrito de vértices
        TerrainData td = new TerrainData { heightmapResolution = 33, alphamapResolution = 16, size = new Vector3(16f, 4f, 16f) };
        TerrainLayer l0 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { l0 };
        float[,,] all = new float[16, 16, 1];
        for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
                all[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, all);

        GameObject terrainGo = new GameObject("__Sprint05_DenseTestTerrain");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;
        GameObject container = new GameObject("__Sprint05_DenseChunks");

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            proc.TryInitialize(terrain);
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };

            // Perfis extremos + os 4 perfis da cena CampoMultibioma
            BladeType smallest0Seg = new BladeType("Mínimo (0 seg · 1 tri)", new Vector2(0.025f, 0.22f), 5f, new List<BladeSegment>(), GrassAppearancePreset.DryVegetation);
            smallest0Seg.ClumpSettings.BladesPerClump = 3;
            smallest0Seg.ClumpSettings.IndividualTiltVariationDegrees = 10f;

            BladeType largest4Seg = new BladeType(
                "Máximo (4 segs · 9 tri · 8 folhas/tufo)",
                new Vector2(0.10f, 1.35f),
                5f,
                new List<BladeSegment>
                {
                    new BladeSegment(0.082f, 0.22f),
                    new BladeSegment(0.062f, 0.22f),
                    new BladeSegment(0.040f, 0.22f),
                    new BladeSegment(0.018f, 0.20f)
                },
                GrassAppearancePreset.GreenMeadow
            );
            largest4Seg.ClumpSettings.BladesPerClump = 8;
            largest4Seg.ClumpSettings.IndividualTiltVariationDegrees = 14f;

            List<BladeType> testProfiles = new List<BladeType> { smallest0Seg };
            testProfiles.AddRange(CampoMultibiomaSceneBuilder.CreateFourDistinctBiomeSpecies());
            testProfiles.Add(largest4Seg);

            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Contagens em Células Densas, Limites de Vértices e Paridade de Perfis — Sprint 05");
            md.AppendLine();
            md.AppendLine("- Terreno de teste: `16 × 16 m` (`256 m²`), `TargetBladesPerSquareMeter = 60` (`~15.360` folhas potenciais), `chunkSize = 16`, `maxVerticesPerChunk = 12.000` (forçando divisão automática em múltiplas submalhas válidas).");
            md.AppendLine("- Verificação de índices: todo índice de triângulo validado como `0 <= idx < vertexCount` em cada submalha (incluindo UInt16 e UInt32).");
            md.AppendLine();
            md.AppendLine("| Perfil | Largura × Altura | Segs | Tri/folha (Chunk / Indirect LOD 0) | Folhas solicitadas | Folhas emitidas | Truncadas | Submalhas geradas | Máx. vértices/submalha | Índices inválidos |");
            md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|");

            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, null);

            for (int i = 0; i < testProfiles.Count; i++)
            {
                // Limpa regras de habitat temporariamente para testar a população densa pura de cada perfil
                BladeType clone = testProfiles[i].Clone(testProfiles[i].Name);
                clone.HabitatSettings.LayerWeights.Clear();
                clone.HabitatSettings.UseAltitudeFilter = false;
                clone.HabitatSettings.UseSlopeFilter = false;
                clone.ClumpSettings.RootFill.Enabled = false;

                List<BladeType> singleList = new List<BladeType> { clone };
                List<GrassChunk> chunks = builder.BuildGrassChunksList(
                    chunkSize: 16,
                    grassDensity: 4,
                    leafDispersion: 0.25f,
                    grassLayersList: layers,
                    bladeTypesList: singleList,
                    minTextureWeight: 0.1f,
                    perlinNoiseScale: 0.1f,
                    clumpingScale: 10f,
                    minimumAcceptableNoise: 0f,
                    maxVerticesPerChunk: 12000,
                    terrainNormalBlend: 0.7f,
                    minScaleMultiplier: 0.9f,
                    maxScaleMultiplier: 1.1f,
                    hasTerrainColorMap: true,
                    deformationBoundsPadding: 0.5f,
                    out GrassGenerationMetrics metrics,
                    randomSeed: 2027,
                    distributionMode: GrassDistributionMode.Clumps,
                    targetBladesPerSquareMeter: 60f,
                    noiseSpaceMode: GrassNoiseSpaceMode.WorldMeters
                );

                // Valida índices de todas as submalhas e calcula o máximo de vértices por submalha
                int maxVerts = 0;
                int invalidIndices = 0;
                for (int c = 0; c < chunks.Count; c++)
                {
                    Mesh m = chunks[c].ChunkMeshFilter.sharedMesh;
                    if (m.vertexCount > maxVerts) maxVerts = m.vertexCount;
                    int[] tris = m.triangles;
                    for (int t = 0; t < tris.Length; t++)
                    {
                        if (tris[t] < 0 || tris[t] >= m.vertexCount)
                            invalidIndices++;
                    }
                    Object.DestroyImmediate(m);
                    Object.DestroyImmediate(chunks[c].ChunkGameObject);
                }

                // Compara triângulos por folha entre ChunkMeshes e IndirectInstanced (LOD 0)
                Mesh indRef = GrassMeshBuilder.BuildSharedLodReferenceMesh(clone, geometryTier: 0, clumpBladeCount: 1);
                int indTrisPerBlade = (int)(indRef.GetIndexCount(0) / 3);
                Object.DestroyImmediate(indRef);

                int chunkTrisPerBlade = metrics.ResidentBlades > 0 ? Mathf.RoundToInt(metrics.TotalTriangles / (float)metrics.ResidentBlades) : 0;
                int segs = clone.SegmentsList != null ? clone.SegmentsList.Count : 0;

                md.AppendLine(
                    $"| {clone.Name} | `{clone.BladeSize.x.ToString("F3", pt)} × {clone.BladeSize.y.ToString("F2", pt)} m` | {segs} | `{chunkTrisPerBlade} / {indTrisPerBlade}` | {metrics.PotentialBlades:N0} | {metrics.ResidentBlades:N0} | **{metrics.TruncatedBladesByVertexLimit}** | {chunks.Count} | {maxVerts:N0} | **{invalidIndices}** |");
            }

            File.WriteAllText(Path.Combine(outDir, "dense-cells-and-profiles-report.md"), md.ToString(), Encoding.UTF8);
        }
        finally
        {
            Object.DestroyImmediate(container);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(l0);
        }
    }

    private static void ExportCampoMultibiomaOverview(string outDir)
    {
        EditorSceneManager.OpenScene(CampoMultibiomaSceneBuilder.ScenePath, OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Camera cam = Camera.main;
        if (ctrl == null || cam == null)
        {
            Debug.LogWarning("[Sprint05ValidationExporter] CampoMultibioma sem controller ou câmera.");
            return;
        }

        // Ativa o renderizador indireto e drena integralmente o streaming para a câmera panorâmica
        ctrl.GenerateGrass();
        var updateMethod = typeof(GrassGenerationController).GetMethod("Update",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        RenderTexture rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Texture2D readTex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        RenderTexture prev = RenderTexture.active;

        try
        {
            // Drena a fila de streaming em passos (sem limite de tempo artificial)
            for (int step = 0; step < 120; step++)
            {
                if (ctrl.StreamingManager != null && ctrl.StreamingManager.IsInitialized)
                {
                    ctrl.StreamingManager.UpdateStreaming(
                        cam.transform.position,
                        ctrl.MaxRenderDistance,
                        ctrl.StreamingPreloadRadius,
                        ctrl.StreamingUnloadRadius,
                        maxBuildMsPerFrame: 50f,
                        maxUploadBytesPerFrame: 16L * 1024L * 1024L,
                        terrainNormalBlend: 0.7f,
                        hasBakedTerrainColor: false,
                        lodSettings: ctrl.LodSettings,
                        distanceMetric: ctrl.DistanceMetric,
                        enableNearSubcells: true,
                        nearSubcell4mRadius: 15f,
                        nearSubcell8mRadius: 40f
                    );
                    if (ctrl.StreamingManager.PendingRequestCount == 0 && step > 10)
                        break;
                }
            }

            // Submete comandos indiretos e renderiza a panorâmica
            updateMethod?.Invoke(ctrl, null);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            readTex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            readTex.Apply(false, false);
            RenderTexture.active = prev;
            cam.targetTexture = null;

            File.WriteAllBytes(Path.Combine(outDir, "campo-multibioma-overview.png"), readTex.EncodeToPNG());
            Debug.Log($"[Sprint05ValidationExporter] Panorâmica CampoMultibioma capturada (residentes={ctrl.IndirectRenderer?.ResidentInstanceCount ?? 0:N0}, desenhadas={ctrl.IndirectRenderer?.LastDrawnBladesCount ?? 0:N0}).");
        }
        finally
        {
            ctrl.ClearOldGrass();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(readTex);
        }
    }
}
