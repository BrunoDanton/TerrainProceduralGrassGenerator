using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Testes de Play Mode validando ciclo de vida Unity (OnEnable/Start/Update/OnDisable),
/// recuperação de chunks pré-existentes (inclusive com MeshRenderer desabilitado),
/// alternância de culling com câmera ativa, terreno deslocado com relevo e camadas mistas,
/// alinhamento de raízes UV1 e execução do percurso repetível de validação.
/// </summary>
public class GrassPlayModeTests
{
    private static void CreateSlopedDisplacedTerrain(
        Vector3 origin,
        Vector3 size,
        out GameObject terrainGo,
        out Terrain terrain,
        out TerrainData terrainData,
        out TerrainLayer[] layers,
        out Texture2D[] textures)
    {
        terrainData = new TerrainData
        {
            heightmapResolution = 33,
            alphamapResolution = 32,
            size = size
        };

        // Relevo suave não-plano (rampa + ondulação) para testar ancoragem real das raízes em Y
        float[,] heights = new float[33, 33];
        for (int z = 0; z < 33; z++)
        {
            for (int x = 0; x < 33; x++)
            {
                float u = x / 32f;
                float v = z / 32f;
                heights[z, x] = Mathf.Clamp01(0.15f + 0.25f * u + 0.15f * Mathf.Sin(v * Mathf.PI));
            }
        }
        terrainData.SetHeights(0, 0, heights);

        textures = new Texture2D[2];
        textures[0] = CreateSolidReadableTexture(new Color(0.20f, 0.65f, 0.15f, 1f));
        textures[1] = CreateSolidReadableTexture(new Color(0.60f, 0.42f, 0.22f, 1f));

        layers = new[]
        {
            new TerrainLayer
            {
                diffuseTexture = textures[0],
                tileSize = new Vector2(5f, 7f),
                tileOffset = new Vector2(1.5f, 2.25f),
                diffuseRemapMin = Vector4.zero,
                diffuseRemapMax = Vector4.one
            },
            new TerrainLayer
            {
                diffuseTexture = textures[1],
                tileSize = new Vector2(9f, 4f),
                tileOffset = new Vector2(3f, 0.5f),
                diffuseRemapMin = Vector4.zero,
                diffuseRemapMax = Vector4.one
            }
        };
        terrainData.terrainLayers = layers;

        // Pesos mistos com transição gradual entre camada 0 (grama) e camada 1 (terra)
        float[,,] alphas = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
        {
            for (int x = 0; x < 32; x++)
            {
                float t = Mathf.Clamp01((x - 12f) / 8f);
                alphas[z, x, 0] = 1f - t;
                alphas[z, x, 1] = t;
            }
        }
        terrainData.SetAlphamaps(0, 0, alphas);

        terrainGo = new GameObject("PlayModeDisplacedTerrain");
        terrainGo.transform.position = origin;
        terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = terrainData;
    }

    private static Texture2D CreateSolidReadableTexture(Color color)
    {
        Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, mipChain: false, linear: false);
        Color[] px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = color;
        tex.SetPixels(px);
        tex.Apply(false, false);
        return tex;
    }

    private static void DestroyTerrainBundle(GameObject go, TerrainData td, TerrainLayer[] layers, Texture2D[] textures)
    {
        if (go != null) Object.Destroy(go);
        if (td != null) Object.Destroy(td);
        if (layers != null)
            for (int i = 0; i < layers.Length; i++)
                if (layers[i] != null) Object.Destroy(layers[i]);
        if (textures != null)
            for (int i = 0; i < textures.Length; i++)
                if (textures[i] != null) Object.Destroy(textures[i]);
    }

    [UnityTest]
    public IEnumerator Sprint01_PlayMode_ChunkRecoveryWithDisabledRenderers_PreservesCornerVisibility()
    {
        Vector3 origin = Vector3.zero;
        CreateSlopedDisplacedTerrain(origin, new Vector3(128f, 10f, 128f), out var terrainGo, out var terrain, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("PlayModeCornerCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        try
        {
            // Cria controlador, gera chunks de 64×64 m, depois simula entrada em Play Mode com renderer previamente desabilitado
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);

            // Monta um GrassContainer manualmente com 1 chunk de 64×64 m centrado em (100, 0, 100) e MeshRenderer.enabled = false
            GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
            container.transform.SetParent(terrainGo.transform, false);

            GameObject chunkGo = new GameObject("GrassChunk_1_1");
            chunkGo.transform.SetParent(container.transform, false);
            chunkGo.transform.position = new Vector3(100f, 0f, 100f);

            Mesh m = new Mesh();
            m.SetVertices(new List<Vector3>
            {
                new Vector3(-32f, 0f, -32f),
                new Vector3(32f, 0f, -32f),
                new Vector3(32f, 2f, 32f),
                new Vector3(-32f, 2f, 32f)
            });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.SetUVs(1, new List<Vector4>
            {
                new Vector4(-32f, 0f, -32f, 0.2f),
                new Vector4(32f, 0f, -32f, 0.4f),
                new Vector4(32f, 0f, 32f, 0.6f),
                new Vector4(-32f, 0f, 32f, 0.8f)
            });
            m.RecalculateBounds();

            MeshFilter mf = chunkGo.AddComponent<MeshFilter>();
            mf.sharedMesh = m;
            MeshRenderer mr = chunkGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.enabled = false; // Simula chunk salvo/desabilitado antes da recuperação

            // Posiciona câmera perto da quina (68, 0, 68) a 88 m (<= 95 m), enquanto o centro (100, 0, 100) está a ~124 m (> 95 m)
            camGo.transform.position = new Vector3(68f, 1f, -20f);
            camGo.transform.LookAt(new Vector3(100f, 0f, 100f));

            int recovered = ctrl.RecoverExistingChunksIfNeeded();
            Assert.AreEqual(1, recovered, "Chunk pré-existente deve ser recuperado ao entrar em Play Mode.");
            Assert.Greater(ctrl.ActiveChunks[0].ChunkBounds.size.x, 60f, "Bounds recuperados de MeshRenderer desabilitado não podem zerar.");

            // Aguarda um frame real de Update() do GrassGenerationController
            yield return null;

            Assert.IsTrue(mr.enabled, "Chunk com quina a 88 m deve ser reativado no Update() mesmo com centro a 124 m (> 95 m).");

            // Afasta a câmera para além de 95 m da quina -> Update() deve descartar o chunk
            camGo.transform.position = new Vector3(68f, 1f, -32f);
            yield return null;

            Assert.IsFalse(mr.enabled, "Chunk além de 95 m da quina deve ser descartado no Update().");
        }
        finally
        {
            Object.Destroy(camGo);
            Object.Destroy(mat);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint01_PlayMode_DisplacedSlopedTerrain_ColorMapAndUV1RootsMatchSurface()
    {
        Vector3 origin = new Vector3(-120f, 35f, 240f);
        CreateSlopedDisplacedTerrain(origin, new Vector3(64f, 12f, 64f), out var terrainGo, out var terrain, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("PlayModeDisplacedCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        Texture2D bakedColorMap = null;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            // 1. Bake na GPU em Play Mode e comparação com amostra CPU nas regiões pura e mista
            bakedColorMap = TerrainColorMapGenerator.BakeColorMap(terrain, resolution: 128, generateMipmaps: false);
            Assert.IsNotNull(bakedColorMap, "TerrainColorMapGenerator.BakeColorMap deve gerar textura válida em Play Mode.");

            Vector3 pureGrassWorld = origin + new Vector3(8f, 0f, 32f);
            Vector3 mixedWorld = origin + new Vector3(32f, 0f, 32f);
            Vector3 pureDirtWorld = origin + new Vector3(56f, 0f, 32f);

            Color cpuGrass = proc.SampleTerrainColor(pureGrassWorld);
            Color gpuGrass = bakedColorMap.GetPixelBilinear(8f / 64f, 0.5f);
            Assert.AreEqual(cpuGrass.r, gpuGrass.r, 0.06f, "ColorMap GPU deve casar com CPU na camada 0.");
            Assert.AreEqual(cpuGrass.g, gpuGrass.g, 0.06f);
            Assert.AreEqual(cpuGrass.b, gpuGrass.b, 0.06f);

            Color cpuMixed = proc.SampleTerrainColor(mixedWorld);
            Color gpuMixed = bakedColorMap.GetPixelBilinear(0.5f, 0.5f);
            Assert.AreEqual(cpuMixed.r, gpuMixed.r, 0.08f, "ColorMap GPU deve casar com CPU na região de pesos mistos.");
            Assert.AreEqual(cpuMixed.g, gpuMixed.g, 0.08f);

            Color cpuDirt = proc.SampleTerrainColor(pureDirtWorld);
            Color gpuDirt = bakedColorMap.GetPixelBilinear(56f / 64f, 0.5f);
            Assert.AreEqual(cpuDirt.r, gpuDirt.r, 0.06f, "ColorMap GPU deve casar com CPU na camada 1.");

            // 2. Constrói chunks em terreno deslocado com relevo e verifica raízes UV1 transformadas para espaço mundial
            GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
            container.transform.SetParent(terrainGo.transform, false);

            BladeType bt = new BladeType("PlayModeBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, mat);
            List<GrassChunk> chunks = builder.BuildGrassChunksList(
                chunkSize: 32,
                grassDensity: 1,
                leafDispersion: 0.25f,
                grassLayersList: new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) },
                bladeTypesList: new List<BladeType> { bt },
                minTextureWeight: 0.5f,
                perlinNoiseScale: 0.1f,
                clumpingScale: 10f,
                minimumAcceptableNoise: 0f,
                maxVerticesPerChunk: 60000,
                terrainNormalBlend: 0.7f,
                minScaleMultiplier: 1f,
                maxScaleMultiplier: 1f,
                hasTerrainColorMap: true,
                deformationBoundsPadding: 1f,
                out _,
                randomSeed: 1337,
                markNoLongerReadableInRuntime: false
            );

            yield return null;

            Assert.Greater(chunks.Count, 0, "Deve gerar chunks na metade autorizada do terreno deslocado.");

            List<Vector4> uv1 = new List<Vector4>();
            int checkedRoots = 0;
            float maxYError = 0f;
            for (int c = 0; c < chunks.Count; c++)
            {
                Mesh mesh = chunks[c].ChunkMeshFilter.sharedMesh;
                Transform tr = chunks[c].ChunkGameObject.transform;
                mesh.GetUVs(1, uv1);
                Assert.AreEqual(mesh.vertexCount, uv1.Count);

                for (int v = 0; v < uv1.Count; v += 7)
                {
                    Vector3 worldRoot = tr.TransformPoint(new Vector3(uv1[v].x, uv1[v].y, uv1[v].z));
                    float expectedY = terrain.SampleHeight(worldRoot) + origin.y;
                    float err = Mathf.Abs(worldRoot.y - expectedY);
                    if (err > maxYError) maxYError = err;
                    Assert.Less(err, 0.01f, $"Raiz UV1 transformada para mundo deve apoiar na superfície do terreno deslocado dentro de 1 cm (erro={err:F4} m).");
                    Assert.GreaterOrEqual(worldRoot.x, origin.x - 0.5f);
                    Assert.GreaterOrEqual(worldRoot.z, origin.z - 0.5f);
                    checkedRoots++;
                }
            }

            Assert.Greater(checkedRoots, 100);
            Assert.Less(maxYError, 0.01f, $"Erro máximo vertical em Play Mode deve ser < 1 cm (obtido {maxYError:F4} m).");
        }
        finally
        {
            if (bakedColorMap != null) Object.Destroy(bakedColorMap);
            Object.Destroy(camGo);
            Object.Destroy(mat);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint01_PlayMode_ValidationCourse_RunsAllFiveSegmentsCleanly()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("CourseCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 2.0f, budgetMiB: 256f);
            ctrl.SetReferenceCamera(cam);
            ctrl.GenerateGrass();

            GrassValidationCourse course = camGo.AddComponent<GrassValidationCourse>();
            course.Configure(ctrl, cam, warmupFrames: 2, framesPerSegment: 5, outputSubfolder: "playmode-course-smoke", maxInitialSettleFrames: 10);
            course.BeginCourse(ctrl, cam);

            int guard = 0;
            while (course.IsRunning && guard < 150)
            {
                guard++;
                yield return null;
            }

            Assert.IsTrue(course.IsCompleted, "Percurso repetível deve concluir todos os 5 trechos em Play Mode.");
            Assert.AreEqual(25, course.Samples.Count, "5 trechos × 5 quadros devem produzir 25 amostras.");
            Assert.AreEqual(GrassValidationCourse.CourseSegment.Approach, course.Samples[0].Segment);
            Assert.AreEqual(GrassValidationCourse.CourseSegment.Teleport, course.Samples[24].Segment);
        }
        finally
        {
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint01_PlayMode_ValidationCourse_DiscardsUnavailableGpuSamplesFromPercentiles()
    {
        List<GrassValidationCourse.FrameSample> synthetic = new List<GrassValidationCourse.FrameSample>
        {
            // 5 amostras inválidas (GPU indisponível) que NÃO podem derrubar o p50/p95 para zero
            new GrassValidationCourse.FrameSample { CpuFrameMs = -1f, HasValidCpuTiming = false, GpuFrameMs = -1f, HasValidGpuTiming = false, WallFrameMs = 10f },
            new GrassValidationCourse.FrameSample { CpuFrameMs = 0f, HasValidCpuTiming = false, GpuFrameMs = 0f, HasValidGpuTiming = false, WallFrameMs = 11f },
            new GrassValidationCourse.FrameSample { CpuFrameMs = -1f, HasValidCpuTiming = false, GpuFrameMs = 0f, HasValidGpuTiming = false, WallFrameMs = 12f },
            new GrassValidationCourse.FrameSample { CpuFrameMs = 2.0f, HasValidCpuTiming = true, GpuFrameMs = 4.0f, HasValidGpuTiming = true, WallFrameMs = 6f },
            new GrassValidationCourse.FrameSample { CpuFrameMs = 3.0f, HasValidCpuTiming = true, GpuFrameMs = 6.0f, HasValidGpuTiming = true, WallFrameMs = 7f },
            new GrassValidationCourse.FrameSample { CpuFrameMs = 4.0f, HasValidCpuTiming = true, GpuFrameMs = 8.0f, HasValidGpuTiming = true, WallFrameMs = 8f }
        };

        GrassValidationCourse.PercentileSummary summary = GrassValidationCourse.ComputePercentiles(synthetic, warmupFrames: 10);
        yield return null;

        Assert.AreEqual(6, summary.TotalMeasuredSamples);
        Assert.AreEqual(10, summary.WarmupFrames);
        Assert.AreEqual(3, summary.ValidCpuSamples, "Amostras CPU inválidas devem ser descartadas.");
        Assert.AreEqual(3, summary.ValidGpuSamples, "Amostras GPU inválidas/zeradas devem ser descartadas.");
        Assert.AreEqual(6.0f, summary.GpuP50, 1e-4f, "GPU p50 deve considerar apenas as 3 amostras válidas (4, 6, 8 ms).");
        Assert.AreEqual(8.0f, summary.GpuP95, 1e-4f, "GPU p95 deve considerar apenas as 3 amostras válidas (4, 6, 8 ms).");
        Assert.AreEqual(3.0f, summary.CpuP50, 1e-4f);
    }

    [UnityTest]
    public IEnumerator Sprint01_PlayMode_CleanedChunkMeshesScene_AutoGeneratesOnNormalStart()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("PlayModeAutoStartCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(32f, 4f, -10f);
        camGo.transform.LookAt(new Vector3(32f, 2f, 32f));

        try
        {
            // Simula SampleScene limpa (modo ChunkMeshes, sem GrassContainer serializado) entrando em Play Mode normal
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            ctrl.ClearOldGrass();

            Assert.AreEqual(0, ctrl.ActiveChunks.Count, "Antes do Start() não há chunks serializados.");

            // Aguarda Start() e Update() normais (fora do GrassValidationCourse)
            yield return null;
            yield return null;

            Assert.Greater(ctrl.ActiveChunks.Count, 0, "Cena ChunkMeshes limpa deve gerar chunks automaticamente no Start() em Play Mode normal.");
            Assert.Greater(ctrl.LastGenerationMetrics.TotalBlades, 0, "Geração automática no Start() deve produzir folhas.");
            Assert.Greater(ctrl.CullingStats.VisibleChunks, 0, "Pelo menos um chunk gerado deve ficar visível para a câmera ativa.");
        }
        finally
        {
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint02_PlayMode_InteractionWithFadeMaterialAssigned_UpdatesInteractionPosAndDisablesSafely()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint02InteractCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        GameObject playerGo = new GameObject("Sprint02Player");
        playerGo.transform.position = new Vector3(15f, 2f, 20f);
        Material fadeMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);

            var interactField = typeof(GrassGenerationController).GetField("_canInteract", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var playerField = typeof(GrassGenerationController).GetField("_playerTransform", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fadeMatField = typeof(GrassGenerationController).GetField("_interactionFadeMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var strengthField = typeof(GrassGenerationController).GetField("_interactionStrength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            fadeMatField.SetValue(ctrl, fadeMat);
            playerField.SetValue(ctrl, playerGo.transform);
            strengthField.SetValue(ctrl, 1.25f);
            interactField.SetValue(ctrl, true);

            yield return null;
            yield return null;

            int posId = Shader.PropertyToID("_InteractionPos");
            int radId = Shader.PropertyToID("_InteractionRadius");
            Vector4 activePos = ctrl.ActiveTerrainPropertyBlock.GetVector(posId);
            Assert.AreEqual(15f, activePos.x, 1e-3f, "Mesmo com _interactionFadeMaterial atribuído, _InteractionPos.x deve refletir o jogador.");
            Assert.AreEqual(20f, activePos.z, 1e-3f, "Mesmo com _interactionFadeMaterial atribuído, _InteractionPos.z deve refletir o jogador.");
            Assert.AreEqual(1.25f, activePos.w, 1e-3f, "_InteractionPos.w deve receber _interactionStrength.");
            Assert.Greater(ctrl.ActiveTerrainPropertyBlock.GetFloat(radId), 0f);

            // Desliga interação -> _InteractionPos deve ir para longe (y <= -1e5) com w=0 para não anular o vento perto de (0,0,0)
            interactField.SetValue(ctrl, false);
            yield return null;

            Vector4 disabledPos = ctrl.ActiveTerrainPropertyBlock.GetVector(posId);
            Assert.LessOrEqual(disabledPos.y, -1e5f, "Com interação desabilitada, _InteractionPos deve ficar fora do alcance para não zerar o vento em (0,0,0).");
            Assert.AreEqual(0f, disabledPos.w, 1e-4f);
        }
        finally
        {
            Object.Destroy(fadeMat);
            Object.Destroy(playerGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint02_PlayMode_WindInteractionAndFadeTransition_ExecutesAcrossDistancesWithoutErrors()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 8f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint02TransitionCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.farClipPlane = 400f;
        GameObject playerGo = new GameObject("Sprint02TransitionPlayer");
        playerGo.transform.position = new Vector3(32f, 2f, 32f);

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.5f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);

            var interactField = typeof(GrassGenerationController).GetField("_canInteract", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var playerField = typeof(GrassGenerationController).GetField("_playerTransform", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var windField = typeof(GrassGenerationController).GetField("_isWindEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var metricField = typeof(GrassGenerationController).GetField("_distanceMetric", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            windField.SetValue(ctrl, true);
            interactField.SetValue(ctrl, true);
            playerField.SetValue(ctrl, playerGo.transform);

            ctrl.GenerateGrass();

            // Percorre perto (20 m), meio do fade (180 m), além do fim (210 m) e câmera elevada (Y=100 m) em 3D e HorizontalXZ
            Vector3[] poses =
            {
                new Vector3(32f, 3f, 12f),
                new Vector3(32f, 3f, -148f),
                new Vector3(32f, 3f, -178f),
                new Vector3(32f, 100f, 20f)
            };

            for (int i = 0; i < poses.Length; i++)
            {
                camGo.transform.position = poses[i];
                camGo.transform.LookAt(new Vector3(32f, 2f, 32f));
                metricField.SetValue(ctrl, i == poses.Length - 1 ? GrassDistanceMetric.HorizontalXZ : GrassDistanceMetric.Distance3D);
                ctrl.SyncShaderProperties();
                yield return null;
                yield return null;
            }

            Assert.IsTrue(ctrl.IsIndirectActive, "Modo indireto deve permanecer estável durante vento, interação, fade e câmera elevada.");
            Assert.Greater(ctrl.CullingStats.VisibleChunks, 0, "Com câmera elevada em HorizontalXZ (distXZ=12 m), chunks abaixo devem permanecer visíveis.");
        }
        finally
        {
            Object.Destroy(playerGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint03_PlayMode_StreamingPartialInvalidation_UpdatesOnlyEditedDensityMaskRegion()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 8f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint03StreamCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(64f, 6f, 64f);
        camGo.transform.LookAt(new Vector3(64f, 2f, 96f));

        Texture2D maskTex = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
                maskTex.SetPixel(x, y, Color.white);
        maskTex.Apply(false, false);

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.0f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);

            var noiseModeField = typeof(GrassGenerationController).GetField("_noiseSpaceMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var maskField = typeof(GrassGenerationController).GetField("_densityMap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var minNoiseField = typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            noiseModeField.SetValue(ctrl, GrassNoiseSpaceMode.WorldMeters);
            maskField.SetValue(ctrl, maskTex);
            minNoiseField.SetValue(ctrl, 0f);

            ctrl.GenerateGrass();
            for (int f = 0; f < 40; f++) yield return null;

            int beforeInstances = ctrl.IndirectRenderer.ResidentInstanceCount;
            Assert.Greater(beforeInstances, 100, "Streaming inicial com máscara cheia deve carregar instâncias.");

            // Zera metade esquerda da máscara (X < 64 m) e invalida apenas essa região
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 16; x++)
                    maskTex.SetPixel(x, y, Color.black);
            maskTex.Apply(false, false);

            Bounds editedHalf = new Bounds(new Vector3(32f, 4f, 64f), new Vector3(60f, 16f, 124f));
            int invalidated = ctrl.InvalidateTerrainRegion(editedHalf);
            Assert.Greater(invalidated, 0, "InvalidateTerrainRegion deve invalidar os chunks da metade editada.");

            for (int f = 0; f < 40; f++) yield return null;

            int afterInstances = ctrl.IndirectRenderer.ResidentInstanceCount;
            Assert.Less(afterInstances, beforeInstances, "Após zerar metade da máscara e invalidar a região, o total residente deve reduzir.");
            Assert.Greater(afterInstances, 0, "A metade não editada deve permanecer povoada.");
        }
        finally
        {
            Object.Destroy(maskTex);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint04_PlayMode_HabitatMultiSpeciesIndirect_GeneratesCoherentHabitatsWithoutErrors()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 16f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint04PlayModeCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(64f, 12f, 20f);
        camGo.transform.LookAt(new Vector3(64f, 4f, 64f));

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();

            // Configura 2 espécies com habitats complementares por camada e direção dominante distinta
            BladeType sp0 = ctrl.BladeTypesList[0];
            sp0.Name = "PradoCamada0";
            sp0.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
            sp0.ClumpSettings.DominantDirectionDegrees = 30f;
            sp0.ClumpSettings.AngularDispersion = 0.2f;

            BladeType sp1 = sp0.Clone("TerraCamada1");
            sp1.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(1, 1f) };
            sp1.ClumpSettings.DominantDirectionDegrees = 150f;
            sp1.ClumpSettings.AngularDispersion = 0.2f;
            ctrl.BladeTypesList.Add(sp1);
            ctrl.GrassLayersList.Add(new GrassLayerConfig(1, true));

            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.0f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);
            ctrl.GenerateGrass();

            for (int f = 0; f < 30; f++) yield return null;

            Assert.IsTrue(ctrl.IsIndirectActive, "Modo indireto com 2 espécies por habitat deve permanecer ativo.");
            Assert.AreEqual(2, ctrl.IndirectRenderer.SpeciesCount, "Renderizador indireto deve construir geometria para ambas as espécies.");
            Assert.Greater(ctrl.IndirectRenderer.ResidentInstanceCount, 50, "Campo com habitats complementares deve carregar instâncias.");
        }
        finally
        {
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint05_PlayMode_FourSpeciesGrowthProfiles_DistinctLod0GeometriesAndRendering()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 16f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint05PlayModeCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(64f, 10f, 18f);
        camGo.transform.LookAt(new Vector3(64f, 4f, 72f));

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.BladeTypesList.Clear();
            ctrl.GrassLayersList.Clear();
            ctrl.GrassLayersList.Add(new GrassLayerConfig(0, true));
            ctrl.GrassLayersList.Add(new GrassLayerConfig(1, true));

            // 4 perfis distintos: 1 segmento, 2 segmentos fina, 2 segmentos larga, 3 segmentos alta
            BladeType sp0 = new BladeType("Curta1Seg", new Vector2(0.04f, 0.28f), 5f,
                new List<BladeSegment> { new BladeSegment(0.02f, 0.55f) }, GrassAppearancePreset.Autumn);
            sp0.ClumpSettings.BladesPerClump = 4;
            sp0.ClumpSettings.IndividualTiltVariationDegrees = 14f;

            BladeType sp1 = new BladeType("Fina2Seg", new Vector2(0.03f, 0.50f), 5f,
                new List<BladeSegment> { new BladeSegment(0.02f, 0.45f), new BladeSegment(0.008f, 0.35f) }, GrassAppearancePreset.DryVegetation);
            sp1.ClumpSettings.BladesPerClump = 5;
            sp1.ClumpSettings.IndividualTiltVariationDegrees = 12f;

            BladeType sp2 = new BladeType("Larga2Seg", new Vector2(0.09f, 0.62f), 5f,
                new List<BladeSegment> { new BladeSegment(0.06f, 0.45f), new BladeSegment(0.025f, 0.35f) }, GrassAppearancePreset.GreenMeadow);
            sp2.ClumpSettings.BladesPerClump = 6;
            sp2.ClumpSettings.IndividualTiltVariationDegrees = 8f;

            BladeType sp3 = new BladeType("Alta3Seg", new Vector2(0.065f, 1.15f), 5f,
                new List<BladeSegment> { new BladeSegment(0.05f, 0.30f), new BladeSegment(0.032f, 0.30f), new BladeSegment(0.014f, 0.25f) }, GrassAppearancePreset.GreenMeadow);
            sp3.ClumpSettings.BladesPerClump = 3;
            sp3.ClumpSettings.IndividualTiltVariationDegrees = 10f;

            ctrl.BladeTypesList.Add(sp0);
            ctrl.BladeTypesList.Add(sp1);
            ctrl.BladeTypesList.Add(sp2);
            ctrl.BladeTypesList.Add(sp3);

            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.0f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);
            ctrl.GenerateGrass();

            for (int f = 0; f < 35; f++) yield return null;

            Assert.IsTrue(ctrl.IsIndirectActive, "Modo indireto com 4 perfis geométricos deve permanecer ativo.");
            Assert.AreEqual(4, ctrl.IndirectRenderer.SpeciesCount, "Deve inicializar as 4 espécies.");
            Assert.Greater(ctrl.IndirectRenderer.ResidentInstanceCount, 100);
            Assert.Greater(ctrl.IndirectRenderer.LastDrawnBladesCount, 0);

            // Valida que cada espécie recebeu sua própria mesh de referência LOD 0 com contagem exata de triângulos (principais + preenchimento de raiz)
            int[] expectedPrimaryTris = { 4 * 3, 5 * 5, 6 * 5, 3 * 7 };
            for (int s = 0; s < 4; s++)
            {
                var rf = ctrl.BladeTypesList[s].ClumpSettings.RootFill;
                int expectedFillTris = rf.Enabled ? ctrl.LodSettings.GetBand(0).ResolveFillBladeCount(rf.MaxFillBlades, true) : 0;
                int expectedBand0Tris = expectedPrimaryTris[s] + expectedFillTris;
                Assert.AreEqual(expectedBand0Tris, (int)(ctrl.IndirectRenderer.GetBandReferenceMesh(s, 0).GetIndexCount(0) / 3),
                    $"Espécie {s} deve ter exatamente {expectedPrimaryTris[s]} tri principais + {expectedFillTris} tri de preenchimento na faixa 0.");
            }
        }
        finally
        {
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint06_PlayMode_StraightCurvedTwisted_UnderWindInteractionAndFadeToggle()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 12f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint06PlayModeCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(64f, 6f, 24f);
        camGo.transform.LookAt(new Vector3(64f, 2f, 72f));

        GameObject playerGo = new GameObject("Sprint06Player");
        playerGo.transform.position = new Vector3(64f, 2f, 36f);

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.0f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);

            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var curvField = typeof(GrassGenerationController).GetField("_bladeCurvatureStrength", flags);
            var twistField = typeof(GrassGenerationController).GetField("_bladeTwistDegrees", flags);
            var windField = typeof(GrassGenerationController).GetField("_isWindEnabled", flags);
            var interactField = typeof(GrassGenerationController).GetField("_canInteract", flags);
            var playerField = typeof(GrassGenerationController).GetField("_playerTransform", flags);
            var fadeField = typeof(GrassGenerationController).GetField("_isDistanceFadeEnabled", flags);

            windField.SetValue(ctrl, true);
            interactField.SetValue(ctrl, true);
            playerField.SetValue(ctrl, playerGo.transform);

            ctrl.GenerateGrass();
            for (int f = 0; f < 25; f++) yield return null;

            Assert.IsTrue(ctrl.IsIndirectActive);
            Material indMat = ctrl.IndirectRenderer.IndirectMaterial;
            Assert.IsNotNull(indMat);

            // Testa Reta (0, 0), Curva (0.45, 0) e Curva+Torcida (0.45, 65°) sob vento, interação e fade OFF/ON
            (float curv, float twist, bool fade)[] cases =
            {
                (0f, 0f, false),
                (0.45f, 0f, false),
                (0.45f, 65f, false),
                (0.45f, 65f, true)
            };

            for (int i = 0; i < cases.Length; i++)
            {
                curvField.SetValue(ctrl, cases[i].curv);
                twistField.SetValue(ctrl, cases[i].twist);
                fadeField.SetValue(ctrl, cases[i].fade);
                ctrl.SyncShaderProperties();

                // Movimenta o jogador para exercitar interação ativa sob vento e fade
                playerGo.transform.position = new Vector3(64f + i * 2f, 2f, 36f + i * 2f);
                yield return null;
                yield return null;

                Assert.AreEqual(cases[i].curv, indMat.GetFloat("_BladeCurvatureStrength"), 1e-3f);
                Assert.AreEqual(cases[i].twist, indMat.GetFloat("_BladeTwistDegrees"), 1e-3f);
                Assert.AreEqual(cases[i].fade ? 1f : 0f, indMat.GetFloat("_DistanceFadeEnabled"), 1e-3f);
                Assert.Greater(ctrl.IndirectRenderer.LastDrawnBladesCount, 0,
                    $"Caso {i} (curv={cases[i].curv}, twist={cases[i].twist}, fade={cases[i].fade}) deve continuar desenhando sem cortes.");
            }
        }
        finally
        {
            Object.Destroy(playerGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator DemoMode_PlayMode_BallMotionDisableInteractionMidMotionAndWindWithoutRegen()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 12f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("DemoPlayCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(40f, 8f, 40f);
        camGo.transform.LookAt(new Vector3(64f, 2f, 64f));

        GrassDemoController demo = null;
        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.0f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);
            ctrl.GenerateGrass();

            for (int f = 0; f < 25; f++) yield return null;

            int initialInstances = ctrl.IndirectRenderer.ResidentInstanceCount;
            int initialHash = ctrl.ComputeGenerationConfigHash();
            Assert.Greater(initialInstances, 50);

            demo = GrassDemoController.EnsureSingletonInstance();
            demo.SetControlMode(GrassDemoController.ControlMode.PlayerBall);
            Assert.IsNotNull(demo.BallController.BallObject);
            Assert.IsTrue(ctrl.CanInteract);

            Vector3 startBallPos = demo.BallController.BallTransform.position;
            for (int f = 0; f < 20; f++)
            {
                demo.StepSimulation(0.03f, Vector3.zero, Vector2.up, Vector2.zero, false, 0f, sprint: false, jumpPressed: false);
                yield return null;
            }

            Vector3 midBallPos = demo.BallController.BallTransform.position;
            Assert.Greater(Vector3.Distance(startBallPos, midBallPos), 1.5f, "Esfera jogável deve se deslocar sobre o terreno.");

            // Desativa a interação DURANTE o movimento da esfera
            demo.SetInteractionRuntime(false, 2.8f);
            Assert.IsFalse(ctrl.CanInteract);
            Assert.AreEqual(0f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_InteractionRadius"), 1e-4f);

            for (int f = 0; f < 10; f++)
            {
                demo.StepSimulation(0.03f, Vector3.zero, Vector2.up, Vector2.zero, false, 0f, sprint: true, jumpPressed: false);
                yield return null;
            }

            Assert.Greater(Vector3.Distance(midBallPos, demo.BallController.BallTransform.position), 1.0f,
                "Esfera deve continuar se movendo normalmente com interação desativada.");

            // Reativa interação e altera vento em tempo real sem regenerar o campo
            demo.SetInteractionRuntime(true, 3.6f);
            Assert.IsTrue(ctrl.CanInteract);
            Assert.AreEqual(3.6f, ctrl.InteractionRadius, 1e-3f);

            demo.SetWindRuntime(false, 0f);
            yield return null;
            Assert.AreEqual(0f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_WindStrength"), 1e-4f);

            demo.SetWindRuntime(true, 2.1f);
            yield return null;
            Assert.AreEqual(2.1f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_WindStrength"), 1e-3f);
            Assert.AreEqual(initialHash, ctrl.ComputeGenerationConfigHash(), "Alterar vento em runtime não pode invalidar hash.");
        }
        finally
        {
            if (demo != null) Object.Destroy(demo.gameObject);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator DemoMode_PlayMode_SceneTransitionWithActiveBall_RecoversCameraAndPreventsDuplicates()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out var terrainGoA, out _, out var tdA, out var layersA, out var texsA);
        GameObject camGoA = new GameObject("DemoSceneCamA");
        Camera camA = camGoA.AddComponent<Camera>();
        camA.tag = "MainCamera";
        camGoA.transform.position = new Vector3(32f, 6f, 32f);

        GameObject terrainGoB = null;
        TerrainData tdB = null;
        TerrainLayer[] layersB = null;
        Texture2D[] texsB = null;
        GameObject camGoB = null;
        GrassDemoController demo = null;

        try
        {
            GrassGenerationController ctrlA = terrainGoA.AddComponent<GrassGenerationController>();
            ctrlA.InjectDefaultTestData();
            ctrlA.SetReferenceCamera(camA);

            demo = GrassDemoController.EnsureSingletonInstance();
            demo.SetControlMode(GrassDemoController.ControlMode.PlayerBall);
            yield return null;

            Assert.IsNotNull(demo.BallController.BallObject);

            // Simula troca de cena: destrói cena A e cria cena B com nova câmera e novo Terrain
            Object.Destroy(camGoA);
            camGoA = null;
            DestroyTerrainBundle(terrainGoA, tdA, layersA, texsA);
            terrainGoA = null; tdA = null; layersA = null; texsA = null;
            yield return null; // Completa destruição de UnityEngine.Object

            CreateSlopedDisplacedTerrain(new Vector3(50f, 0f, 50f), new Vector3(128f, 12f, 128f), out terrainGoB, out _, out tdB, out layersB, out texsB);
            camGoB = new GameObject("DemoSceneCamB");
            Camera camB = camGoB.AddComponent<Camera>();
            camB.tag = "MainCamera";
            camGoB.transform.position = new Vector3(90f, 10f, 90f);
            camGoB.transform.LookAt(new Vector3(114f, 2f, 114f));

            GrassGenerationController ctrlB = terrainGoB.AddComponent<GrassGenerationController>();
            ctrlB.InjectDefaultTestData();
            ctrlB.SetReferenceCamera(camB);

            demo.HandleSceneTransition();
            yield return null;

            // Executa passo de simulação na nova cena com a nova câmera recuperada
            demo.StepSimulation(0.03f, Vector3.zero, Vector2.right, Vector2.zero, false, 0f, false, false);
            yield return null;

            Assert.AreSame(camB, demo.FreeCamera.TrackedCamera, "Câmera da cena B deve ser recuperada após troca de cena.");
            Assert.IsNotNull(demo.BallController.BallObject, "Esfera deve existir na cena B.");
            Assert.IsTrue(ctrlB.CanInteract, "Interação da esfera deve reconectar-se ao controller da cena B.");
            Assert.AreSame(demo.BallController.BallTransform, ctrlB.PlayerTransform);

            // Alternância repetida pós-troca de cena e conferência de zero duplicatas
            for (int k = 0; k < 6; k++)
            {
                demo.ToggleControlMode();
                yield return null;
            }

            Assert.AreEqual(1, Object.FindObjectsByType<GrassDemoController>(FindObjectsSortMode.None).Length, "Deve existir exatamente 1 GrassDemoController.");
            int balls = 0;
            foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            {
                if (go.name == GrassBallController.BallObjectName) balls++;
            }
            Assert.AreEqual(1, balls, "Deve existir exatamente 1 esfera jogável após troca de cena e alternâncias.");
        }
        finally
        {
            if (demo != null) Object.Destroy(demo.gameObject);
            if (camGoA != null) Object.Destroy(camGoA);
            if (camGoB != null) Object.Destroy(camGoB);
            if (terrainGoA != null) DestroyTerrainBundle(terrainGoA, tdA, layersA, texsA);
            if (terrainGoB != null) DestroyTerrainBundle(terrainGoB, tdB, layersB, texsB);
        }
    }

    [UnityTest]
    public IEnumerator Sprint07_PlayMode_InteractionDisabledKeepsZeroRadiusAcrossFrames_AndFourLodRegimesReduceTriangles()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(192f, 12f, 192f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint07PlayCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        camGo.transform.position = new Vector3(96f, 8f, 16f);
        camGo.transform.LookAt(new Vector3(96f, 2f, 140f));

        GameObject dummyBall = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dummyBall.transform.position = new Vector3(96f, 3f, 28f);

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 1.0f, budgetMiB: 128f);
            ctrl.SetReferenceCamera(cam);

            // 1. Verifica consistência de _InteractionRadius == 0 ao longo de 6 quadros consecutivos após desabilitar
            ctrl.SetPlayerInteraction(dummyBall.transform, true, 3.2f, 1.5f);
            ctrl.GenerateGrass();
            for (int f = 0; f < 10; f++) yield return null;

            ctrl.SetPlayerInteraction(dummyBall.transform, false, 3.2f, 1.5f);
            for (int f = 0; f < 6; f++)
            {
                yield return null;
                Assert.AreEqual(0f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_InteractionRadius"), 1e-4f,
                    $"Quadro {f + 1}: _InteractionRadius deve permanecer 0 enquanto interação está desabilitada.");
                Assert.AreEqual(0f, ctrl.IndirectRenderer.IndirectMaterial.GetVector("_InteractionPos").w, 1e-4f);
            }

            // 2. Compara os 4 regimes de LOD no mesmo terreno e câmera: ReferenceNoLod > GeometryOnly/DensityOnly > Both9Bands
            long MeasureTriangles(GrassLodBenchmarkRegime regime, out int drawCalls, out int blades)
            {
                GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, regime);
                drawCalls = 0;
                blades = 0;
                return 0L;
            }

            long[] regimeTris = new long[4];
            GrassLodBenchmarkRegime[] four =
            {
                GrassLodBenchmarkRegime.ReferenceNoLod,
                GrassLodBenchmarkRegime.GeometryOnly,
                GrassLodBenchmarkRegime.DensityOnly,
                GrassLodBenchmarkRegime.Both9Bands
            };

            for (int r = 0; r < four.Length; r++)
            {
                MeasureTriangles(four[r], out _, out _);
                for (int f = 0; f < 30; f++) yield return null;
                regimeTris[r] = ctrl.LastGenerationMetrics.EstimatedDrawnTriangles;
                Assert.Greater(ctrl.LastGenerationMetrics.DrawnBlades, 0, $"Regime {four[r]} não pode ter 0 folhas desenhadas.");
                Assert.Greater(ctrl.IndirectRenderer.LastDrawCallCount, 0);
            }

            Assert.Less(regimeTris[1], regimeTris[0], "GeometryOnly deve reduzir triângulos em relação à referência sem LOD.");
            Assert.Less(regimeTris[2], regimeTris[0], "DensityOnly deve reduzir triângulos em relação à referência sem LOD.");
            Assert.Less(regimeTris[3], regimeTris[1], "Both9Bands deve reduzir triângulos abaixo de GeometryOnly.");
            Assert.Less(regimeTris[3], regimeTris[2], "Both9Bands deve reduzir triângulos abaixo de DensityOnly.");
        }
        finally
        {
            Object.Destroy(dummyBall);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint07_1_PlayMode_SmoothLod_Compact16B_GpuSync_AndTransitionHeatmap()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 8f, 128f), out var terrainGo, out _, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint07_1_Cam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        camGo.transform.position = new Vector3(64f, 14f, 12f);
        camGo.transform.LookAt(new Vector3(64f, 2f, 68f));

        RenderTexture rt = null;
        Texture2D readback = null;

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fmtField = typeof(GrassGenerationController).GetField("_instanceFormat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var colorField = typeof(GrassGenerationController).GetField("_colorSourceMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var streamField = typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            modeField.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            fmtField.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            colorField.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            streamField.SetValue(ctrl, false);
            ctrl.LodSettings.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 120f, nearMultiplier: 1f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            ctrl.LodSettings.SmoothLod.PerRootDistance = true;
            ctrl.LodSettings.SmoothLod.DeterministicDensityFade = true;
            ctrl.LodSettings.SmoothLod.GeometryMorphing = true;
            ctrl.LodSettings.SmoothLod.ContinuousWidthCompensation = true;
            ctrl.GenerateGrass();

            for (int f = 0; f < 5; f++) yield return null;

            Material indMat = ctrl.IndirectRenderer.IndirectMaterial;
            Assert.IsNotNull(indMat, "Material indireto deve estar inicializado.");
            Assert.IsTrue(ctrl.IndirectRenderer.ActiveLayout.IsCompact16, "Deve operar no formato compacto de 16 bytes.");
            Assert.AreEqual(new Vector4(1f, 1f, 1f, 1f), indMat.GetVector("_SmoothLodFlags"));
            Assert.AreEqual(9f, indMat.GetFloat("_SmoothLodBandCount"), 1e-3f);
            Assert.Greater(ctrl.LastGenerationMetrics.DrawnBlades, 0);

            // Renderiza em modo diagnóstico LodTransitionHeatmap e confirma pixels ativos na GPU
            var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.LodTransitionHeatmap);
            ctrl.SyncShaderProperties();
            yield return null;

            rt = new RenderTexture(128, 72, 24, RenderTextureFormat.ARGB32);
            readback = new Texture2D(128, 72, TextureFormat.RGBA32, false);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0, 0, 128, 72), 0, 0);
            readback.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            Color[] pixels = readback.GetPixels();
            int nonBlack = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].r + pixels[i].g + pixels[i].b > 0.05f)
                    nonBlack++;
            }
            Assert.Greater(nonBlack, 50, "Modo diagnóstico LodTransitionHeatmap deve renderizar vegetação visível na GPU.");
        }
        finally
        {
            if (rt != null) Object.Destroy(rt);
            if (readback != null) Object.Destroy(readback);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint07_1_PlayMode_TemporalPoppingValidation_SixCameraScenarios()
    {
        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(192f, 10f, 192f), out var terrainGo, out Terrain terrain, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint07_1_PoppingCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.2f, 0.3f, 0.4f, 1f);
        cam.farClipPlane = 400f;

        RenderTexture rt = new RenderTexture(160, 90, 24, RenderTextureFormat.ARGB32);
        Texture2D readA = new Texture2D(160, 90, TextureFormat.RGBA32, false);
        Texture2D readB = new Texture2D(160, 90, TextureFormat.RGBA32, false);

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fmtField = typeof(GrassGenerationController).GetField("_instanceFormat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var colorField = typeof(GrassGenerationController).GetField("_colorSourceMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var streamField = typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var minNoiseField = typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            modeField.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            fmtField.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            colorField.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            streamField.SetValue(ctrl, false);
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            minNoiseField.SetValue(ctrl, 0f); // Iluminação constante

            ctrl.SetWindRuntime(false, 0f); // Vento desligado para isolar popping
            ctrl.LodSettings.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 160f, nearMultiplier: 1f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            ctrl.GenerateGrass();
            yield return null;

            float GroundY(float x, float z) => terrain.GetPosition().y + terrain.SampleHeight(new Vector3(x, 0f, z));

            Color32[] CaptureFrame(Texture2D dst)
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                dst.ReadPixels(new Rect(0, 0, dst.width, dst.height), 0, 0);
                dst.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                return dst.GetPixels32();
            }

            float MeanFrameDiffPct(Color32[] a, Color32[] b)
            {
                double sum = 0d;
                for (int i = 0; i < a.Length; i++)
                {
                    sum += (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b)) / (3.0 * 255.0);
                }
                return (float)(sum / a.Length * 100.0);
            }

            System.Text.StringBuilder report = new System.Text.StringBuilder();
            report.AppendLine("# Validação Temporal de Popping (6 Cenários · Smooth OFF vs. Smooth ON) — Sprint 07.1");
            report.AppendLine();
            report.AppendLine("- Vento desligado (`_WindStrength = 0`), iluminação constante (`UnlitFinalColor`), `Compact16Bytes`.");
            report.AppendLine("- Indicadores separados: `BladeCountChanges` (mudanças legítimas de contagem), `LodTransitions` (trocas efetivas de faixa), `LodOscillations` (alternâncias repetidas `A -> B -> A`), `UnexpectedRootLoss` (quadros vazios ou quedas abruptas > 40% em 1 quadro) e `TemporalPixelDelta` (média/máx. quadro-a-quadro em Smooth OFF vs. Smooth ON).");
            report.AppendLine();
            report.AppendLine("| Cenário | Modo | Quadros | `TemporalPixelDelta` (méd. / máx.) | `BladeCountChanges` | `LodTransitions` | `LodOscillations` | `UnexpectedRootLoss` |");
            report.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|");

            int EvaluateCameraPrimaryBand(GrassLodSettings lod, float distMeters, int prevBand)
            {
                return lod.SmoothLod.Enabled
                    ? lod.EvaluateBandIndexConservative(distMeters, prevBand)
                    : lod.EvaluateBandIndex(distMeters, prevBand);
            }

            // Executa um cenário e coleta os 5 indicadores separados
            IEnumerator RunScenarioMode(
                string name,
                bool smoothEnabled,
                int frames,
                System.Func<int, (Vector3 pos, Vector3 look, float refBandDist)> poseAt,
                System.Action<float, float, int, int, int, int> onDone)
            {
                ctrl.LodSettings.SmoothLod.Enabled = smoothEnabled;
                ctrl.SyncShaderProperties();
                yield return null;

                float diffSum = 0f;
                float diffMax = 0f;
                int bladeCountChanges = 0;
                int lodTransitions = 0;
                int lodOscillations = 0;
                int unexpectedRootLoss = 0;

                int prevBlades = -1;
                int prevBand = -1;
                int prevPrevBand = -1;
                Color32[] prevPx = null;

                for (int f = 0; f < frames; f++)
                {
                    var (pos, look, refBandDist) = poseAt(f);
                    camGo.transform.position = pos;
                    camGo.transform.LookAt(look);
                    yield return null;

                    int drawn = ctrl.LastGenerationMetrics.DrawnBlades;
                    if (drawn == 0)
                    {
                        unexpectedRootLoss++;
                    }
                    else if (prevBlades > 0)
                    {
                        if (drawn != prevBlades) bladeCountChanges++;
                        float dropRatio = (prevBlades - drawn) / (float)prevBlades;
                        if (dropRatio > 0.40f) unexpectedRootLoss++;
                    }
                    prevBlades = drawn;

                    int curBand = EvaluateCameraPrimaryBand(ctrl.LodSettings, refBandDist, prevBand);
                    if (prevBand >= 0 && curBand != prevBand)
                    {
                        lodTransitions++;
                        if (prevPrevBand >= 0 && curBand == prevPrevBand)
                            lodOscillations++;
                    }
                    prevPrevBand = prevBand;
                    prevBand = curBand;

                    Color32[] curPx = CaptureFrame(f % 2 == 0 ? readA : readB);
                    if (prevPx != null)
                    {
                        float d = MeanFrameDiffPct(prevPx, curPx);
                        diffSum += d;
                        if (d > diffMax) diffMax = d;
                    }
                    prevPx = curPx;
                }

                float diffMean = frames > 1 ? diffSum / (frames - 1) : 0f;
                string modeLabel = smoothEnabled ? "Smooth ON" : "Smooth OFF";
                report.AppendLine($"| {name} | {modeLabel} | {frames} | `{diffMean:F3}%` / `{diffMax:F3}%` | `{bladeCountChanges}` | `{lodTransitions}` | `{lodOscillations}` | `{unexpectedRootLoss}` |");
                onDone?.Invoke(diffMean, diffMax, bladeCountChanges, lodTransitions, lodOscillations, unexpectedRootLoss);
            }

            // 1. Câmera lenta (0,5 m/s) — compara Smooth OFF vs Smooth ON
            System.Func<int, (Vector3, Vector3, float)> slowPose = f =>
            {
                float z = 30f + f * (0.5f / 60f);
                return (new Vector3(96f, GroundY(96f, z) + 1.8f, z), new Vector3(96f, GroundY(96f, z + 40f) + 1.0f, z + 40f), 45f - (z - 30f));
            };
            yield return RunScenarioMode("Câmera lenta (0,5 m/s)", false, 10, slowPose, null);
            yield return RunScenarioMode("Câmera lenta (0,5 m/s)", true, 10, slowPose, (mean, max, _, _, osc, loss) =>
            {
                Assert.AreEqual(0, loss, "Câmera 0,5 m/s não pode ter perda inesperada de raízes.");
                Assert.AreEqual(0, osc, "Câmera 0,5 m/s não pode oscilar entre faixas.");
                Assert.Less(max, 5.0f, "Câmera 0,5 m/s não deve apresentar salto brusco de silhueta.");
            });

            // 2. Câmera caminhada/corrida (5 m/s) — Smooth OFF vs Smooth ON
            System.Func<int, (Vector3, Vector3, float)> walkPose = f =>
            {
                float z = 30f + f * (5f / 60f);
                return (new Vector3(96f, GroundY(96f, z) + 1.8f, z), new Vector3(96f, GroundY(96f, z + 40f) + 1.0f, z + 40f), 45f - (z - 30f));
            };
            yield return RunScenarioMode("Câmera caminhada/corrida (5 m/s)", false, 10, walkPose, null);
            yield return RunScenarioMode("Câmera caminhada/corrida (5 m/s)", true, 10, walkPose, (_, _, _, _, osc, loss) =>
            {
                Assert.AreEqual(0, loss);
                Assert.AreEqual(0, osc);
            });

            // 3. Câmera veículo (30 m/s) — Smooth OFF vs Smooth ON
            System.Func<int, (Vector3, Vector3, float)> fastPose = f =>
            {
                float z = 30f + f * (30f / 60f);
                return (new Vector3(96f, GroundY(96f, z) + 2.2f, z), new Vector3(96f, GroundY(96f, z + 50f) + 1.0f, z + 50f), 45f - (z - 30f));
            };
            yield return RunScenarioMode("Câmera veículo (30 m/s)", false, 10, fastPose, null);
            yield return RunScenarioMode("Câmera veículo (30 m/s)", true, 10, fastPose, (_, _, _, _, osc, loss) =>
            {
                Assert.AreEqual(0, loss);
                Assert.AreEqual(0, osc);
            });

            // 4. Câmera elevada (y + 28 m) — Smooth OFF vs Smooth ON
            System.Func<int, (Vector3, Vector3, float)> elevPose = f =>
            {
                float z = 25f + f * 0.5f;
                return (new Vector3(96f, GroundY(96f, z) + 28f, z), new Vector3(96f, GroundY(96f, z + 70f) + 1.0f, z + 70f), 50f);
            };
            yield return RunScenarioMode("Câmera elevada (y + 28 m)", false, 8, elevPose, null);
            yield return RunScenarioMode("Câmera elevada (y + 28 m)", true, 8, elevPose, (_, _, _, _, osc, loss) =>
            {
                Assert.AreEqual(0, loss);
                Assert.AreEqual(0, osc);
            });

            // 5. Movimento de ida e volta na fronteira (histerese) — Smooth OFF vs Smooth ON
            System.Func<int, (Vector3, Vector3, float)> pingPongPose = f =>
            {
                float osc = Mathf.Sin(f * 0.6f) * 2.0f; // oscila ±2m dentro da banda de histerese
                float z = 45f + osc;
                return (new Vector3(96f, GroundY(96f, z) + 2.0f, z), new Vector3(96f, GroundY(96f, z + 45f) + 1.0f, z + 45f), 45f + osc);
            };
            yield return RunScenarioMode("Ida e volta na fronteira (±2 m)", false, 12, pingPongPose, null);
            yield return RunScenarioMode("Ida e volta na fronteira (±2 m)", true, 12, pingPongPose, (_, _, _, _, osc, loss) =>
            {
                Assert.AreEqual(0, loss);
                Assert.AreEqual(0, osc, "Oscilação de ±2 m na fronteira deve ser absorvida pela histerese sem alternar faixas.");
            });

            // 6. Câmera parada exatamente na fronteira de LOD (45 m) -> ZERO oscilações e 0,000% de delta!
            System.Func<int, (Vector3, Vector3, float)> staticPose = _ =>
                (new Vector3(96f, GroundY(96f, 45f) + 2.0f, 45f), new Vector3(96f, GroundY(96f, 90f) + 1.0f, 90f), 45f);
            yield return RunScenarioMode("Parada na fronteira (45 m)", false, 10, staticPose, null);
            yield return RunScenarioMode("Parada na fronteira (45 m)", true, 10, staticPose, (mean, max, changes, trans, osc, loss) =>
            {
                Assert.AreEqual(0, loss);
                Assert.AreEqual(0, changes);
                Assert.AreEqual(0, trans);
                Assert.AreEqual(0, osc, "Câmera parada na fronteira não pode oscilar entre LODs.");
                Assert.AreEqual(0f, max, 1e-4f, "Câmera parada sem vento deve produzir 0,000% de variação entre quadros.");
            });

            string outDir = System.IO.Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-07-1");
            System.IO.Directory.CreateDirectory(outDir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "temporal-popping-report.md"), report.ToString(), System.Text.Encoding.UTF8);
        }
        finally
        {
            Object.Destroy(rt);
            Object.Destroy(readA);
            Object.Destroy(readB);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint08_PlayMode_GpuComputeCulling_MatchesCpuVisualOutput_AndOverdrawCounterWorks()
    {
        if (!GrassGpuCullingSystem.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a Compute Shaders.");
            yield break;
        }

        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out var terrainGo, out Terrain terrain, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint08_PlayCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.farClipPlane = 400f;

        RenderTexture rt = new RenderTexture(160, 90, 24, RenderTextureFormat.ARGB32);
        RenderTexture rtOverdraw = new RenderTexture(160, 90, 24, RenderTextureFormat.ARGBFloat);
        Texture2D texCpu = new Texture2D(160, 90, TextureFormat.RGBA32, false);
        Texture2D texGpu = new Texture2D(160, 90, TextureFormat.RGBA32, false);
        Texture2D texOd = new Texture2D(160, 90, TextureFormat.RGBAFloat, false);

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);

            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fmtField = typeof(GrassGenerationController).GetField("_instanceFormat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var colorField = typeof(GrassGenerationController).GetField("_colorSourceMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var streamField = typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var minNoiseField = typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            modeField.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            fmtField.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            colorField.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            streamField.SetValue(ctrl, false);
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            minNoiseField.SetValue(ctrl, 0f);

            ctrl.SetWindRuntime(false, 0f);
            ctrl.LodSettings.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 120f, nearMultiplier: 1f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            ctrl.GenerateGrass();
            yield return null;

            // Testa câmera parada, rápida e elevada: GPU Compute Culling NÃO pode descartar vegetação visível vs CPU!
            Vector3[] positions =
            {
                new Vector3(64f, 4f, 20f),   // parada / baixa
                new Vector3(72f, 6f, 45f),   // deslocamento rápido
                new Vector3(40f, 28f, 18f)   // elevada
            };
            Vector3[] lookTargets =
            {
                new Vector3(64f, 1f, 70f),
                new Vector3(88f, 1f, 95f),
                new Vector3(80f, 2f, 80f)
            };

            for (int p = 0; p < positions.Length; p++)
            {
                camGo.transform.position = positions[p];
                camGo.transform.LookAt(lookTargets[p]);

                ctrl.UseGpuComputeCulling = false;
                yield return null;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                texCpu.ReadPixels(new Rect(0, 0, 160, 90), 0, 0);
                texCpu.Apply();

                ctrl.UseGpuComputeCulling = true;
                yield return null;
                Assert.IsTrue(ctrl.IndirectRenderer.LastFrameUsedGpuCulling, "GPU Compute Culling deve estar ativo.");
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                texGpu.ReadPixels(new Rect(0, 0, 160, 90), 0, 0);
                texGpu.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;

                Color32[] pxCpu = texCpu.GetPixels32();
                Color32[] pxGpu = texGpu.GetPixels32();
                int visibleCpu = 0;
                int lostInGpu = 0;
                for (int i = 0; i < pxCpu.Length; i++)
                {
                    bool hasCpu = pxCpu[i].r + pxCpu[i].g + pxCpu[i].b > 12;
                    bool hasGpu = pxGpu[i].r + pxGpu[i].g + pxGpu[i].b > 12;
                    if (hasCpu)
                    {
                        visibleCpu++;
                        if (!hasGpu) lostInGpu++;
                    }
                }
                Assert.Greater(visibleCpu, 100, $"Pose {p} deve ter vegetação visível na referência CPU.");
                float lostPct = (float)lostInGpu / visibleCpu * 100f;
                Assert.Less(lostPct, 0.5f, $"Pose {p}: GPU Compute Culling não pode descartar vegetação visível (perdidos={lostPct:F2}%).");
            }

            // Valida o contador de overdraw real por pixel na GPU (Blend One One, ZWrite Off em ARGBFloat) na pose baixa
            camGo.transform.position = positions[0];
            camGo.transform.LookAt(lookTargets[0]);
            ctrl.UseGpuComputeCulling = false;
            Material indMat = ctrl.IndirectRenderer.IndirectMaterial;
            indMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            indMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            indMat.SetFloat("_ZWrite", 0f);
            debugField.SetValue(ctrl, (GrassDebugVisualizationMode)10);
            ctrl.SyncShaderProperties();
            terrain.drawHeightmap = false;
            yield return null;

            cam.targetTexture = rtOverdraw;
            cam.Render();
            RenderTexture.active = rtOverdraw;
            texOd.ReadPixels(new Rect(0, 0, 160, 90), 0, 0);
            texOd.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            Color[] odPixels = texOd.GetPixels();
            int vegPixels = 0;
            float maxLayers = 0f;
            for (int i = 0; i < odPixels.Length; i++)
            {
                if (odPixels[i].r >= 0.5f)
                {
                    vegPixels++;
                    if (odPixels[i].r > maxLayers) maxLayers = odPixels[i].r;
                }
            }
            Assert.Greater(vegPixels, 20, "Contador de overdraw na GPU deve detectar pixels vegetados.");
            Assert.GreaterOrEqual(maxLayers, 1f, "Overdraw máximo em hardware deve ser >= 1 camada por pixel.");
        }
        finally
        {
            if (terrain != null) terrain.drawHeightmap = true;
            Object.Destroy(rt);
            Object.Destroy(rtOverdraw);
            Object.Destroy(texCpu);
            Object.Destroy(texGpu);
            Object.Destroy(texOd);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint11_PlayMode_MultiInteractorGpuDeformation_AndBallVelocitySync()
    {
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        CreateSlopedDisplacedTerrain(Vector3.zero, new Vector3(128f, 8f, 128f), out var terrainGo, out Terrain terrain, out var td, out var layers, out var texs);
        GameObject camGo = new GameObject("Sprint11_Cam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        float gyCenter = terrain.SampleHeight(new Vector3(32f, 0f, 54f));
        camGo.transform.position = new Vector3(32f, gyCenter + 3.5f, 44f);
        camGo.transform.LookAt(new Vector3(32f, gyCenter + 0.3f, 55f));

        RenderTexture rt = new RenderTexture(160, 90, 24, RenderTextureFormat.ARGB32);
        Texture2D texBase = new Texture2D(160, 90, TextureFormat.RGBA32, false);
        Texture2D texMulti = new Texture2D(160, 90, TextureFormat.RGBA32, false);

        GameObject interA = null;
        GameObject interB = null;
        GameObject interC = null;
        GrassDemoController demo = null;

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);

            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fmtField = typeof(GrassGenerationController).GetField("_instanceFormat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var colorField = typeof(GrassGenerationController).GetField("_colorSourceMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var streamField = typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var minNoiseField = typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            modeField.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            fmtField.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            colorField.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            streamField.SetValue(ctrl, false);
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            minNoiseField.SetValue(ctrl, 0f);

            ctrl.SetWindRuntime(false, 0f);
            ctrl.GenerateGrass();
            yield return null;

            // 1. Captura baseline sem interatores (apenas vegetação, terreno oculto para medir deformação pura!)
            terrain.drawHeightmap = false;
            ctrl.SetPlayerInteraction(null, false);
            yield return null;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            texBase.ReadPixels(new Rect(0, 0, 160, 90), 0, 0);
            texBase.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            // 2. Spawna 3 interatores invisíveis na metade com grama (x < 64) -> nenhum mesh visível contamina os pixels!
            float gy = terrain.SampleHeight(new Vector3(32f, 0f, 54f));
            interA = new GameObject("Interactor_Sphere");
            interA.transform.position = new Vector3(29f, gy + 0.4f, 53f);
            var cA = interA.AddComponent<GrassInteractor>();
            cA.Shape = GrassInteractorShape.Sphere;
            cA.Radius = 3.5f;
            cA.Strength = 2.5f;
            cA.SetExternalVelocity(new Vector3(8f, 0f, 0f));

            interB = new GameObject("Interactor_Capsule");
            interB.transform.position = new Vector3(32f, gy + 0.4f, 55f);
            var cB = interB.AddComponent<GrassInteractor>();
            cB.Shape = GrassInteractorShape.Capsule;
            cB.Radius = 3.0f;
            cB.CapsuleHalfHeight = 1.5f;
            cB.Strength = 2.5f;

            interC = new GameObject("Interactor_Box");
            interC.transform.position = new Vector3(35f, gy + 0.4f, 53f);
            var cC = interC.AddComponent<GrassInteractor>();
            cC.Shape = GrassInteractorShape.Box;
            cC.Radius = 2.5f;
            cC.BoxHalfExtents = new Vector3(1.2f, 1.0f, 2.0f);
            cC.Strength = 2.5f;

            ctrl.SetPlayerInteraction(interA.transform, true, 3.5f, 2.5f);
            yield return null;

            Assert.AreEqual(3, ctrl.ActiveInteractorCount, "Controller deve sincronizar os 3 interatores ativos na GPU.");
            Assert.AreEqual(3f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_GrassInteractorCount"), 1e-3f);

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            texMulti.ReadPixels(new Rect(0, 0, 160, 90), 0, 0);
            texMulti.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            Color32[] a = texBase.GetPixels32();
            Color32[] b = texMulti.GetPixels32();
            int nonBlackBase = 0;
            int changedVegetationPixels = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i].r + a[i].g + a[i].b > 8) nonBlackBase++;
                int diff = Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b);
                if (diff > 16) changedVegetationPixels++;
            }
            Assert.Greater(nonBlackBase, 50, $"Baseline deve conter vegetação visível (drawn={ctrl.LastGenerationMetrics.DrawnBlades}).");
            Assert.Greater(changedVegetationPixels, 10, $"Os 3 interatores invisíveis devem deformar exclusivamente a vegetação na GPU (baseVegPx={nonBlackBase}, drawn={ctrl.LastGenerationMetrics.DrawnBlades}).");

            // 3. Valida integração da esfera jogável com GrassInteractor + velocidade em movimento
            terrain.drawHeightmap = true;
            demo = GrassDemoController.EnsureSingletonInstance();
            demo.SetControlMode(GrassDemoController.ControlMode.PlayerBall);
            yield return null;

            Assert.IsNotNull(demo.BallController.BallInteractor, "Esfera jogável deve possuir GrassInteractor acoplado.");
            for (int f = 0; f < 10; f++)
            {
                demo.StepSimulation(0.03f, Vector3.zero, Vector2.up, Vector2.zero, false, 0f, sprint: true, jumpPressed: false);
                yield return null;
            }
            Assert.Greater(demo.BallController.BallInteractor.CurrentSpeed, 2.0f, "GrassInteractor da esfera deve refletir sua velocidade real.");
        }
        finally
        {
            if (demo != null) Object.Destroy(demo.gameObject);
            if (interA != null) Object.Destroy(interA);
            if (interB != null) Object.Destroy(interB);
            if (interC != null) Object.Destroy(interC);
            if (terrain != null) terrain.drawHeightmap = true;
            Object.Destroy(rt);
            Object.Destroy(texBase);
            Object.Destroy(texMulti);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [UnityTest]
    public IEnumerator Sprint11_1_PlayMode_InteractorsWithoutPlayer_PlayerDestroyed_AndGlobalDisable()
    {
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 30f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint11_1_Cam");
        GameObject npcGo = null;
        GameObject playerGo = null;

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(32f, 8f, 44f);
            cam.transform.LookAt(new Vector3(32f, 3f, 54f));

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);

            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var streamField = typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            modeField.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            streamField.SetValue(ctrl, false);
            ctrl.GenerateGrass();
            yield return null;

            // 1. Interator autônomo (NPC) SEM playerTransform -> deve funcionar normalmente
            npcGo = new GameObject("NPC_Interactor");
            npcGo.transform.position = new Vector3(32f, 3f, 54f);
            var npcInter = npcGo.AddComponent<GrassInteractor>();
            npcInter.Shape = GrassInteractorShape.Capsule;
            npcInter.Radius = 1.6f;
            npcInter.Strength = 1.4f;

            ctrl.SetPlayerInteraction(null, true, 1.5f, 1.0f);
            yield return null;

            Assert.IsTrue(ctrl.CanInteract, "Interação deve permanecer habilitada mesmo com playerTransform == null.");
            Assert.AreEqual(1, ctrl.ActiveInteractorCount, "Interator autônomo deve sincronizar mesmo sem jogador atribuído.");
            Assert.AreEqual(1f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_GrassInteractorCount"), 1e-3f);

            // 2. Jogador temporário destruído em runtime -> NPC restante continua interagindo sem erro
            playerGo = new GameObject("Temp_Player");
            playerGo.transform.position = new Vector3(35f, 3f, 54f);
            var playerInter = playerGo.AddComponent<GrassInteractor>();
            playerInter.Radius = 1.5f;
            ctrl.SetPlayerInteraction(playerGo.transform, true, 1.5f, 1.0f);
            yield return null;
            Assert.AreEqual(2, ctrl.ActiveInteractorCount);

            Object.Destroy(playerGo);
            playerGo = null;
            yield return null;
            yield return null;

            Assert.AreEqual(1, ctrl.ActiveInteractorCount, "Destruição do jogador em runtime não deve interromper outros interatores ativos.");

            // 3. Desativação global silencia completamente _GrassInteractorCount E o fallback legado (_InteractionRadius == 0)
            GrassInteractionManager.GlobalInteractionEnabled = false;
            yield return null;

            Assert.AreEqual(0, ctrl.ActiveInteractorCount, "GlobalInteractionEnabled=false deve zerar ActiveInteractorCount.");
            Assert.AreEqual(0f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_GrassInteractorCount"), 1e-4f);
            Assert.AreEqual(0f, ctrl.IndirectRenderer.IndirectMaterial.GetFloat("_InteractionRadius"), 1e-4f,
                "GlobalInteractionEnabled=false deve zerar _InteractionRadius para impedir disparo do fallback legado no shader.");

            // Reativa globalmente -> NPC volta a interagir imediatamente
            GrassInteractionManager.GlobalInteractionEnabled = true;
            yield return null;
            Assert.AreEqual(1, ctrl.ActiveInteractorCount);
        }
        finally
        {
            GrassInteractionManager.GlobalInteractionEnabled = true;
            if (npcGo != null) Object.Destroy(npcGo);
            if (playerGo != null) Object.Destroy(playerGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [UnityTest]
    public IEnumerator Sprint09_PlayMode_AsyncBurstJobs_ChunkVisibilityLatencyAndSafeDisposal()
    {
        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 25f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint09_PlayModeCam");
        TerrainNativeSnapshot snap = null;
        GrassParallelSampler parallelSampler = null;

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(32f, 10f, 16f);
            cam.transform.LookAt(new Vector3(32f, 3f, 48f));

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, false);
            typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, 0f);

            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 4,
                TargetBladesPerSquareMeter = 15f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.4f,
                MinTextureWeight = 0.2f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f,
                ClumpingWorldScaleMeters = 12f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.8f,
                MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true,
                Seed = 777
            };

            var layerConfigs = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("TestGrass", new Vector2(0.05f, 0.5f), 4f, null) };
            species[0].ClumpSettings.BladesPerClump = 4;

            var syncSampler = new GrassDistributionSampler(proc, layerConfigs, species, settings);
            snap = proc.BuildOrUpdateNativeSnapshot(null, null, 0, 0, settings);
            parallelSampler = new GrassParallelSampler(syncSampler, species, proc.AlphamapLayers);

            // Agenda amostragem assíncrona em worker threads no frame N
            var sw = System.Diagnostics.Stopwatch.StartNew();
            GrassAsyncSampleRequest req = parallelSampler.ScheduleRegionSamplingAsync(snap, 0, 32, 0, 32, 0f, 1f, computeFullRotation: true, generationToken: 1);
            Assert.IsFalse(req.IsDisposed);

            // Aguarda 1 quadro enquanto os worker threads processam o chunk em paralelo
            yield return null;

            var batch = new List<GrassBladeSample>(2048);
            bool hasAny = false;
            Vector3 minP = Vector3.zero, maxP = Vector3.zero;
            int count = parallelSampler.CompleteAndCopyToBatch(req, batch, ref hasAny, ref minP, ref maxP);
            sw.Stop();

            Assert.Greater(count, 100, "Job assíncrono em PlayMode deve produzir amostras válidas.");
            Assert.IsTrue(req.IsDisposed, "Buffer nativo da requisição deve ser liberado após Complete.");
            Assert.Less(sw.Elapsed.TotalMilliseconds, 500.0, "Latência até conclusão do chunk deve permanecer baixa.");

            // Testa cancelamento em voo durante destruição/troca de cena -> 0 vazamentos
            var req2 = parallelSampler.ScheduleRegionSamplingAsync(snap, 32, 64, 0, 32, 0f, 1f, computeFullRotation: true, generationToken: 2);
            parallelSampler.Dispose();
            Assert.IsTrue(req2.IsDisposed, "Dispose do GrassParallelSampler deve completar e liberar jobs em voo.");
            parallelSampler = null;
        }
        finally
        {
            parallelSampler?.Dispose();
            snap?.Dispose();
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint10_PlayMode_AsyncStreaming_TeleportDiscard_AndMultiLapStability()
    {
        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 25f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint10_PlayModeCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(24f, 6f, 24f);
            cam.transform.LookAt(new Vector3(64f, 3f, 64f));

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, true);
            typeof(GrassGenerationController).GetField("_useAsyncBurstStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, true);
            typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, 0f);

            ctrl.ApplyLushFieldPreset(targetRangeMeters: 64f, enableExtendedFill11: false, nearDensityMultiplier: 2.0f, budgetMiB: 64f);
            ctrl.GenerateGrass();
            yield return null;

            Assert.IsTrue(ctrl.StreamingManager.IsAsyncBurstEnabled, "Streaming assíncrono Jobs+Burst deve estar ativo em PlayMode.");

            int tokenBefore = ctrl.StreamingManager.GenerationToken;
            cam.transform.position = new Vector3(104f, 6f, 104f);
            yield return null;
            Assert.Greater(ctrl.StreamingManager.GenerationToken, tokenBefore, "Teletransporte deve avançar GenerationToken.");

            float warmupMem = 0f;
            for (int lap = 0; lap < 3; lap++)
            {
                cam.transform.position = new Vector3(32f, 6f, 32f);
                yield return null;
                cam.transform.position = new Vector3(64f, 6f, 64f);
                yield return null;
                cam.transform.position = new Vector3(32f, 6f, 32f);

                for (int f = 0; f < 80 && ctrl.StreamingManager.PendingRequestCount > 0; f++)
                    yield return null;

            Assert.AreEqual(0, ctrl.StreamingManager.PendingRequestCount, $"Fila deve esvaziar ao fim da volta {lap}.");
                float ownMiB = ctrl.LastGenerationMetrics.TotalOwnGeometryAndBuffersMiB;
                Assert.LessOrEqual(ownMiB, 64f, "Memória própria deve permanecer dentro do orçamento configurado.");
                if (lap == 0) warmupMem = ownMiB;
                else Assert.LessOrEqual(ownMiB, warmupMem + 2f, "Memória deve estabilizar após volta de aquecimento.");
            }
        }
        finally
        {
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint12_PlayMode_BallPassRepeatedImpactsAndElasticRecoveryToRest()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 15f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint12_TrailCam");
        GameObject moverGo = null;
        RenderTexture rt = new RenderTexture(320, 180, 24, RenderTextureFormat.ARGB32);
        Texture2D texRest = new Texture2D(320, 180, TextureFormat.RGBA32, false);
        Texture2D texAfterPass = new Texture2D(320, 180, TextureFormat.RGBA32, false);
        Texture2D texTrampled = new Texture2D(320, 180, TextureFormat.RGBA32, false);
        Texture2D texMidRec = new Texture2D(320, 180, TextureFormat.RGBA32, false);
        Texture2D texRecovered = new Texture2D(320, 180, TextureFormat.RGBA32, false);

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.targetTexture = rt;
            float groundY = terrain.SampleHeight(new Vector3(32f, 0f, 54f));
            cam.transform.position = new Vector3(32f, groundY + 4.5f, 46f);
            cam.transform.LookAt(new Vector3(32f, groundY + 0.3f, 54f));

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.SetInteractionTrailsEnabled(true);

            // Configura recuperação rápida (2.5s) para validação determinística em PlayMode
            if (ctrl.BladeTypesList != null && ctrl.BladeTypesList.Count > 0)
            {
                ctrl.BladeTypesList[0].ClumpSettings.TrailRecoveryTimeSeconds = 2.5f;
                ctrl.BladeTypesList[0].ClumpSettings.TrailElasticity = 0.55f;
                ctrl.BladeTypesList[0].ClumpSettings.TrailDamping = 0.70f;
                ctrl.BladeTypesList[0].ClumpSettings.TrailTrampleRetention = 0.50f;
            }

            typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, false);
            typeof(GrassGenerationController).GetField("_grassDensity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, 8);
            typeof(GrassGenerationController).GetField("_debugVisualizationMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, 0f);

            ctrl.GenerateGrass();
            ctrl.SetPlayerInteraction(null, true, 2.2f, 2.0f);
            ctrl.ClearInteractionTrails();
            terrain.drawHeightmap = false;
            yield return null;

            void CaptureFrame(Texture2D dst)
            {
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                dst.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                dst.Apply();
                RenderTexture.active = prev;
            }

            int CountVegPixels(Texture2D t)
            {
                Color32[] p = t.GetPixels32();
                int count = 0;
                for (int i = 0; i < p.Length; i++)
                    if (p[i].r + p[i].g + p[i].b > 8) count++;
                return count;
            }

            int CountChangedPixels(Texture2D a, Texture2D b)
            {
                Color32[] pa = a.GetPixels32();
                Color32[] pb = b.GetPixels32();
                int changed = 0;
                for (int i = 0; i < pa.Length; i++)
                {
                    if (Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b) > 12)
                        changed++;
                }
                return changed;
            }

            // 1. Repouso inicial
            CaptureFrame(texRest);
            int baseVegPixels = CountVegPixels(texRest);
            Assert.Greater(baseVegPixels, 200, $"Baseline deve conter vegetação visível (baseVegPixels={baseVegPixels}).");

            // 2. Passagem de interator invisível (esfera) cruzando a visão da câmera (metade x < 64) e depois RETIRADA do objeto
            moverGo = new GameObject("Sprint12_InvisibleBall");
            GrassInteractor inter = moverGo.AddComponent<GrassInteractor>();
            inter.Shape = GrassInteractorShape.Sphere;
            inter.Radius = 2.8f;
            inter.Strength = 2.8f;
            inter.SetExternalVelocity(new Vector3(6f, 0f, 0f));

            for (int step = 0; step <= 10; step++)
            {
                float x = Mathf.Lerp(26f, 38f, step / 10f);
                moverGo.transform.position = new Vector3(x, groundY + 0.5f, 54f);
                ctrl.StepInteractionTrailsForTesting(0.05f);
            }
            // Retira o objeto completamente -> somente o rastro GPU deve manter a grama dobrada!
            inter.InteractionActive = false;
            ctrl.StepInteractionTrailsForTesting(0.02f);
            yield return null;
            CaptureFrame(texAfterPass);
            float diffPass = CountChangedPixels(texRest, texAfterPass) / (float)baseVegPixels;
            Assert.Greater(diffPass, 0.05f, $"Rastro deve permanecer visível na GPU após retirada da esfera (diffVeg={diffPass * 100f:F2}%, baseVeg={baseVegPixels}).");

            // 3. Impactos repetidos no mesmo corredor -> vegetação mais amassada
            inter.InteractionActive = true;
            for (int pass = 0; pass < 4; pass++)
            {
                ctrl.StepInteractionTrailsForTesting(0.2f);
                for (int step = 0; step <= 8; step++)
                {
                    float x = Mathf.Lerp(26f, 38f, step / 8f);
                    moverGo.transform.position = new Vector3(x, groundY + 0.5f, 54f);
                    ctrl.StepInteractionTrailsForTesting(0.04f);
                }
            }
            inter.InteractionActive = false;
            ctrl.StepInteractionTrailsForTesting(0.02f);
            yield return null;
            CaptureFrame(texTrampled);
            float diffTrampled = CountChangedPixels(texRest, texTrampled) / (float)baseVegPixels;
            Assert.Greater(diffTrampled, 0.05f, $"Impactos repetidos devem manter rastro forte (diffVeg={diffTrampled * 100f:F2}%).");

            // 4. Recuperação intermediária (+4.5 s simulados sem objeto)
            for (int s = 0; s < 15; s++)
                ctrl.StepInteractionTrailsForTesting(0.3f);
            yield return null;
            CaptureFrame(texMidRec);
            float diffMid = CountChangedPixels(texRest, texMidRec) / (float)baseVegPixels;
            Assert.Less(diffMid, diffTrampled, $"Após 4.5s, a vegetação deve estar se recuperando (mid={diffMid * 100f:F2}% < trampled={diffTrampled * 100f:F2}%).");

            // 5. Retorno completo ao repouso (+25 s simulados sem objeto)
            for (int s = 0; s < 50; s++)
                ctrl.StepInteractionTrailsForTesting(0.5f);
            yield return null;
            CaptureFrame(texRecovered);
            float diffFinal = CountChangedPixels(texRest, texRecovered) / (float)baseVegPixels;
            Assert.Less(diffFinal, 0.01f, $"Após recuperação completa, a grama deve retornar à posição de repouso (diffVeg={diffFinal * 100f:F3}%).");
            Assert.IsFalse(ctrl.TrailMapSystem.HasActiveTrails, "Após expiração total, HasActiveTrails deve voltar a false.");
        }
        finally
        {
            if (moverGo != null) Object.Destroy(moverGo);
            if (terrain != null) terrain.drawHeightmap = true;
            Object.Destroy(rt);
            Object.Destroy(texRest);
            Object.Destroy(texAfterPass);
            Object.Destroy(texTrampled);
            Object.Destroy(texMidRec);
            Object.Destroy(texRecovered);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [UnityTest]
    public IEnumerator Sprint12_1_PlayMode_RealGrassBallController_CurvedPathNoSpuriousDiagonal()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 15f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint12_1_BallCam");
        GrassDemoController demo = null;

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            float gy = terrain.SampleHeight(new Vector3(32f, 0f, 32f));
            cam.transform.position = new Vector3(32f, gy + 5f, 22f);
            cam.transform.LookAt(new Vector3(32f, gy + 0.5f, 32f));

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            ctrl.SetInteractionTrailsEnabled(true);
            typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(ctrl, false);
            ctrl.GenerateGrass();
            yield return null;

            demo = GrassDemoController.EnsureSingletonInstance();
            demo.SetControlMode(GrassDemoController.ControlMode.PlayerBall);
            yield return null;

            Assert.IsNotNull(demo.BallController.BallInteractor);
            Vector3 startPos = demo.BallController.BallTransform.position;

            // Rola em L: primeiro para frente (+Z), depois vira à direita (+X) -> testa se não há diagonal artificial start -> end!
            for (int f = 0; f < 18; f++)
            {
                demo.StepSimulation(1f / 60f, Vector3.zero, Vector2.up, Vector2.zero, false, 0f, sprint: true, jumpPressed: false);
                ctrl.StepInteractionTrailsForTesting(1f / 60f);
                yield return null;
            }
            Vector3 cornerPos = demo.BallController.BallTransform.position;

            for (int f = 0; f < 18; f++)
            {
                demo.StepSimulation(1f / 60f, Vector3.zero, Vector2.right, Vector2.zero, false, 0f, sprint: true, jumpPressed: false);
                ctrl.StepInteractionTrailsForTesting(1f / 60f);
                yield return null;
            }
            Vector3 endPos = demo.BallController.BallTransform.position;

            // Confirma que a esfera realmente se moveu e que LastTrailSimulatedWorldCenter acompanhou endPos (não ficou preso em startPos!)
            Assert.Greater(Vector3.Distance(startPos, cornerPos), 1.5f, "Esfera deve avançar no primeiro trecho.");
            Assert.Greater(Vector3.Distance(cornerPos, endPos), 1.5f, "Esfera deve avançar no segundo trecho.");
            Assert.Less(Vector3.Distance(demo.BallController.BallInteractor.LastTrailSimulatedWorldCenter, endPos), 0.5f,
                "Histórico de posição simulada da esfera com velocidade externa deve acompanhar a posição atual (evita rastros diagonais indevidos).");

            // Confirma rastro real no canto percorrido
            Color cornerPx = ctrl.TrailMapSystem.ReadTrailPixelForTesting(cornerPos + new Vector3(0.4f, 0f, 0f));
            Assert.Greater(new Vector2(cornerPx.r, cornerPx.g).magnitude, 0.05f, "Esfera jogável real deve deixar rastro contínuo no caminho percorrido.");
        }
        finally
        {
            if (demo != null) Object.Destroy(demo.gameObject);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [UnityTest]
    public IEnumerator Sprint13_1_PlayMode_NonOverlappingTeleport_RecoversVisibleCoverageWithoutEmptyFrames()
    {
        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(512f, 20f, 512f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint13_1_TeleportCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            float gy1 = terrain.SampleHeight(new Vector3(80f, 0f, 80f));
            cam.transform.position = new Vector3(80f, gy1 + 10f, 64f);
            cam.transform.LookAt(new Vector3(80f, gy1, 96f));

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);

            var ctrlType = typeof(GrassGenerationController);
            const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            ctrlType.GetField("_renderingMode", bf)?.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            ctrlType.GetField("_enableProximityStreaming", bf)?.SetValue(ctrl, true);
            ctrlType.GetField("_enableAsyncBurstStreaming", bf)?.SetValue(ctrl, true);
            ctrlType.GetField("_maxRenderDistance", bf)?.SetValue(ctrl, 90f);
            ctrl.GenerateGrass();

            // 1. Estabiliza cobertura na origem (80, 64)
            int settle = 0;
            while (settle < 120 && (ctrl.CullingStats.VisibleChunks == 0 || ctrl.CullingStats.PendingLoadChunks > 0))
            {
                yield return null;
                settle++;
            }
            Assert.Greater(ctrl.CullingStats.VisibleChunks, 0, "Deve haver chunks visíveis antes do teleporte.");
            Assert.Greater(ctrl.LastGenerationMetrics.DrawnBlades, 0, "Deve haver folhas desenhadas antes do teleporte.");

            // 2. Teleporte de ~336 m em Z para região gramada totalmente SEM sobreposição com os chunks residentes anteriores
            //    (CreateSlopedDisplacedTerrain tem camada 0 de grama em X < 192 m ao longo de todo Z [0..512])
            float gy2 = terrain.SampleHeight(new Vector3(80f, 0f, 400f));
            cam.transform.position = new Vector3(80f, gy2 + 10f, 400f);
            cam.transform.LookAt(new Vector3(80f, gy2, 432f));

            int emptyFramesAfterTeleport = 0;
            int framesToRecover = 0;
            int maxVisiblePostTeleport = 0;
            for (int f = 0; f < 150; f++)
            {
                yield return null;
                int vis = ctrl.CullingStats.VisibleChunks;
                int drawn = ctrl.LastGenerationMetrics.DrawnBlades;
                if (vis > maxVisiblePostTeleport) maxVisiblePostTeleport = vis;
                if (vis == 0 || drawn == 0) emptyFramesAfterTeleport++;
                if (ctrl.CullingStats.PendingLoadChunks == 0 && vis > 0 && framesToRecover == 0)
                    framesToRecover = f + 1;
            }

            UnityEngine.Debug.Log($"[Sprint13.1] Teleporte sem sobreposição: framesToRecover={framesToRecover}, maxVisible={maxVisiblePostTeleport}, emptyFrames={emptyFramesAfterTeleport}, pendingFinal={ctrl.CullingStats.PendingLoadChunks}.");
            Assert.AreEqual(0, emptyFramesAfterTeleport,
                "Teleporte sem sobreposição não deve produzir quadros visualmente vazios (visibleResidentBaseCount garante cobertura imediata).");
            Assert.Greater(framesToRecover, 0, "A fila de streaming deve ser drenada após o teleporte.");
            Assert.Greater(maxVisiblePostTeleport, 0, "Chunks visíveis devem se recuperar na nova região.");
            Assert.Greater(ctrl.LastGenerationMetrics.DrawnBlades, 0, "Vegetação deve estar sendo desenhada após o teleporte.");
        }
        finally
        {
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Issue28_PlayMode_SampleScene_StartsInStreaming_CoversBeyond448m_AndSwitchesScenesF1F2F3()
    {
        // 1. Carrega SampleScene migrada e valida início automático em Play Mode com IndirectInstanced + Streaming
        var loadSample = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("SampleScene", UnityEngine.SceneManagement.LoadSceneMode.Single);
        while (!loadSample.isDone) yield return null;
        yield return null;

        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;
        Assert.IsNotNull(ctrl, "GrassGenerationController deve existir em SampleScene.");
        Assert.IsNotNull(terrain, "Terrain deve existir em SampleScene.");
        Assert.IsNotNull(cam, "Main Camera deve existir em SampleScene.");

        Assert.AreEqual(GrassRenderingMode.IndirectInstanced, ctrl.RenderingMode);
        Assert.IsTrue(ctrl.IsIndirectActive, "Renderização indireta deve estar ativa ao iniciar SampleScene em Play Mode.");
        Assert.IsTrue(ctrl.EnableProximityStreaming, "Streaming deve estar ativo em SampleScene.");

        // Estabiliza cobertura inicial na câmera autoral
        int settle = 0;
        while (settle < 240 && (ctrl.CullingStats.VisibleChunks == 0 || ctrl.CullingStats.PendingLoadChunks > 0))
        {
            yield return null;
            settle++;
        }
        Assert.Greater(ctrl.CullingStats.VisibleChunks, 0, "SampleScene deve renderizar chunks visíveis na câmera inicial.");
        Assert.Greater(ctrl.LastGenerationMetrics.DrawnBlades, 0, "SampleScene deve desenhar folhas na câmera inicial.");
        Assert.IsFalse(ctrl.LastGenerationMetrics.GenerationAbortedByBudget, "Geração indireta não pode ser abortada pelo orçamento.");
        Assert.Less(ctrl.LastGenerationMetrics.TotalOwnGeometryAndBuffersMiB, 64f, "Memória própria em streaming deve ser drasticamente menor que ChunkMeshes (4.100 MiB).");

        // 2. Teleporte além de X = 448 m (onde ChunkMeshes abortava por estouro de 4.096 MiB): X = 520 m e X = 780 m
        Vector3[] beyond448Targets =
        {
            new Vector3(520f, 0f, 250f),
            new Vector3(780f, 0f, 720f)
        };
        for (int t = 0; t < beyond448Targets.Length; t++)
        {
            Vector3 pt = beyond448Targets[t];
            float gy = terrain.SampleHeight(pt) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(pt.x, gy + 8f, pt.z);
            cam.transform.LookAt(new Vector3(pt.x + 50f, gy, pt.z));

            int emptyFrames = 0;
            int drainFrame = 0;
            for (int f = 0; f < 150; f++)
            {
                yield return null;
                if (ctrl.CullingStats.VisibleChunks == 0 || ctrl.LastGenerationMetrics.DrawnBlades == 0)
                    emptyFrames++;
                if (ctrl.CullingStats.PendingLoadChunks == 0 && ctrl.CullingStats.VisibleChunks > 0 && drainFrame == 0)
                    drainFrame = f + 1;
            }
            Assert.AreEqual(0, emptyFrames, $"Teleporte para X={pt.x}m (> 448 m) não deve gerar quadros vazios.");
            Assert.Greater(drainFrame, 0, $"Fila de streaming deve drenar completamente em X={pt.x}m.");
            Assert.Greater(ctrl.LastGenerationMetrics.DrawnBlades, 0, $"Deve haver vegetação desenhada além de X=448 m (X={pt.x}m).");
            Assert.IsFalse(ctrl.LastGenerationMetrics.GenerationAbortedByBudget, "Streaming não deve ser interrompido pelo orçamento.");
        }

        // 3. Valida alternância F1/F2/F3 entre as 3 cenas demonstrativas
#if UNITY_EDITOR
        string[] demoScenePaths =
        {
            "Assets/Scenes/CampoMultibioma.unity",
            "Assets/Scenes/CampoExuberante.unity",
            "Assets/Scenes/SampleScene.unity"
        };
        for (int i = 0; i < demoScenePaths.Length; i++)
        {
            var op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                demoScenePaths[i],
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            while (!op.isDone) yield return null;
            yield return null;
            yield return null;

            GrassGenerationController sc = Object.FindFirstObjectByType<GrassGenerationController>();
            Assert.IsNotNull(sc, $"GrassGenerationController ausente após alternar para {demoScenePaths[i]}.");
            Assert.AreEqual(GrassRenderingMode.IndirectInstanced, sc.RenderingMode, $"Cena {demoScenePaths[i]} deve rodar em IndirectInstanced.");
            Assert.IsTrue(sc.IsIndirectActive, $"Cena {demoScenePaths[i]} deve iniciar renderização indireta sem erro.");
        }
#endif

        // Restaura uma cena PlayMode limpa para não deixar Terrain/Controller da SampleScene interferindo nos testes seguintes
        var cleanScene = UnityEngine.SceneManagement.SceneManager.CreateScene("Issue28_PlayMode_Cleanup_" + System.Guid.NewGuid().ToString("N"));
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(cleanScene);
        for (int s = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; s >= 0; s--)
        {
            var loaded = UnityEngine.SceneManagement.SceneManager.GetSceneAt(s);
            if (loaded != cleanScene && loaded.isLoaded)
            {
                var unload = UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(loaded);
                while (unload != null && !unload.isDone) yield return null;
            }
        }
        GrassInteractionManager.ClearAllForTesting();
        yield return null;
    }

    [UnityTest]
    public IEnumerator Sprint14_PlayMode_GpuBacklitTranslucencyAndAo_ModifiesLitPixelsWithoutBreakingLod()
    {
        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 12f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint14_BacklitCam");
        GameObject lightGo = new GameObject("Sprint14_BacklitSun");
        RenderTexture rt = new RenderTexture(256, 144, 24, RenderTextureFormat.ARGB32);
        Texture2D texOff = new Texture2D(256, 144, TextureFormat.RGB24, false);
        Texture2D texOn = new Texture2D(256, 144, TextureFormat.RGB24, false);

        try
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.25f, 0.22f, 1f);

            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.8f;
            sun.color = Color.white;
            // Luz apontando para -Z (contraluz direto quando câmera olha para +Z)
            lightGo.transform.rotation = Quaternion.Euler(18f, 180f, 0f);

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            float gy = terrain.SampleHeight(new Vector3(32f, 0f, 44f));
            float gyTarget = terrain.SampleHeight(new Vector3(32f, 0f, 54f));
            cam.transform.position = new Vector3(32f, gy + 2.8f, 44f);
            cam.transform.LookAt(new Vector3(32f, gyTarget + 0.25f, 54f));
            terrain.drawHeightmap = false; // isola exclusivamente pixels de vegetação na GPU

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(GrassGenerationController).GetField("_renderingMode", bf)?.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_instanceFormat", bf)?.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            typeof(GrassGenerationController).GetField("_colorSourceMode", bf)?.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", bf)?.SetValue(ctrl, false);
            typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", bf)?.SetValue(ctrl, 0f);
            ctrl.SetWindRuntime(false, 0f);
            if (ctrl.BladeTypesList != null && ctrl.BladeTypesList.Count > 0)
            {
                ctrl.BladeTypesList[0].Appearance.TranslucencyStrength = 1.2f;
                ctrl.BladeTypesList[0].Appearance.Roughness = 0.40f;
                ctrl.BladeTypesList[0].Appearance.AnisotropicSpecStrength = 0.6f;
            }
            ctrl.GenerateGrass();
            yield return null;

            // 1. Captura com EnhancedLighting = OFF
            ctrl.SetEnhancedLightingEnabled(false);
            yield return null;
            CaptureCameraToTexture(cam, rt, texOff);

            // 2. Captura com EnhancedLighting = ON (mesma câmera, mesma luz em contraluz, mesma geometria)
            ctrl.SetEnhancedLightingEnabled(true);
            yield return null;
            CaptureCameraToTexture(cam, rt, texOn);

            Color32[] pxOff = texOff.GetPixels32();
            Color32[] pxOn = texOn.GetPixels32();
            double lumaOff = 0d, lumaOn = 0d;
            int vegPixels = 0;
            for (int i = 0; i < pxOff.Length; i++)
            {
                if (pxOff[i].r + pxOff[i].g + pxOff[i].b > 2 || pxOn[i].r + pxOn[i].g + pxOn[i].b > 2)
                {
                    vegPixels++;
                    lumaOff += (0.2126 * pxOff[i].r + 0.7152 * pxOff[i].g + 0.0722 * pxOff[i].b) / 255.0;
                    lumaOn += (0.2126 * pxOn[i].r + 0.7152 * pxOn[i].g + 0.0722 * pxOn[i].b) / 255.0;
                }
            }

            Assert.Greater(vegPixels, 200, "Deve haver vegetação visível na captura GPU.");
            double meanOff = lumaOff / vegPixels;
            double meanOn = lumaOn / vegPixels;
            Assert.Greater(meanOn, meanOff * 1.03,
                $"Translucência em contraluz na GPU deve aumentar a luminância da vegetação (meanOff={meanOff:F4}, meanOn={meanOn:F4}).");
        }
        finally
        {
            if (terrain != null) terrain.drawHeightmap = true;
            Object.Destroy(rt);
            Object.Destroy(texOff);
            Object.Destroy(texOn);
            Object.Destroy(lightGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint14_PlayMode_TemporalLodTransitionsAndSpecularStability()
    {
        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 12f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint14_TempLodCam");
        GameObject lightGo = new GameObject("Sprint14_TempLodSun");
        RenderTexture rt = new RenderTexture(160, 90, 24, RenderTextureFormat.ARGB32);
        Texture2D texCur = new Texture2D(160, 90, TextureFormat.RGB24, false);

        try
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.24f, 0.26f, 0.24f, 1f);

            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            lightGo.transform.rotation = Quaternion.Euler(22f, 165f, 0f);

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(GrassGenerationController).GetField("_renderingMode", bf)?.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_instanceFormat", bf)?.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            typeof(GrassGenerationController).GetField("_colorSourceMode", bf)?.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", bf)?.SetValue(ctrl, false);
            typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", bf)?.SetValue(ctrl, 0f);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.SetEnhancedLightingEnabled(true);
            ctrl.GenerateGrass();
            yield return null;

            // Percorre faixas de LOD (aproximação, afastamento e oscilação na fronteira) medindo variação temporal de luminância
            float[] zPositions = { 18f, 22f, 26f, 30f, 34f, 38f, 42f, 46f, 50f, 48f, 50f, 48f, 44f, 40f, 36f };
            double prevMeanLuma = -1d;
            double maxStepDelta = 0d;
            int validFrames = 0;

            for (int i = 0; i < zPositions.Length; i++)
            {
                float z = zPositions[i];
                float gy = terrain.SampleHeight(new Vector3(32f, 0f, z));
                float gyLook = terrain.SampleHeight(new Vector3(32f, 0f, Mathf.Min(120f, z + 24f)));
                cam.transform.position = new Vector3(32f, gy + 4.5f, z);
                cam.transform.LookAt(new Vector3(32f, gyLook + 0.3f, Mathf.Min(120f, z + 24f)));
                yield return null;

                CaptureCameraToTexture(cam, rt, texCur);
                Color32[] px = texCur.GetPixels32();
                double sum = 0d;
                int nonBlack = 0;
                for (int p = 0; p < px.Length; p++)
                {
                    if (px[p].r + px[p].g + px[p].b > 2)
                    {
                        nonBlack++;
                        sum += (0.2126 * px[p].r + 0.7152 * px[p].g + 0.0722 * px[p].b) / 255.0;
                    }
                }
                Assert.Greater(nonBlack, 200, $"Frame {i} (z={z}) deve conter vegetação visível.");
                double meanLuma = sum / nonBlack;
                Assert.IsFalse(double.IsNaN(meanLuma) || double.IsInfinity(meanLuma), "Luminância renderizada não pode conter NaN/Infinity.");
                if (prevMeanLuma >= 0d)
                {
                    double delta = System.Math.Abs(meanLuma - prevMeanLuma);
                    if (delta > maxStepDelta) maxStepDelta = delta;
                }
                prevMeanLuma = meanLuma;
                validFrames++;
            }

            Assert.AreEqual(zPositions.Length, validFrames);
            Assert.Less(maxStepDelta, 0.06,
                $"Variação máxima de luminância entre quadros através das faixas de LOD deve permanecer suave sem cintilação especular (maxStepDelta={maxStepDelta:F4}).");
        }
        finally
        {
            Object.Destroy(rt);
            Object.Destroy(texCur);
            Object.Destroy(lightGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    [UnityTest]
    public IEnumerator Sprint15_PlayMode_GpuMaturityAndVFold_ModifiesSilhouetteAndPreservesReloadIdentity()
    {
        CreateSlopedDisplacedTerrain(
            Vector3.zero,
            new Vector3(128f, 12f, 128f),
            out var terrainGo, out var terrain, out var td, out var layers, out var texs);

        GameObject camGo = new GameObject("Sprint15_ShapeCam");
        GameObject lightGo = new GameObject("Sprint15_ShapeSun");
        RenderTexture rt = new RenderTexture(256, 144, 24, RenderTextureFormat.ARGB32);
        Texture2D texOff = new Texture2D(256, 144, TextureFormat.RGB24, false);
        Texture2D texOn1 = new Texture2D(256, 144, TextureFormat.RGB24, false);
        Texture2D texOn2 = new Texture2D(256, 144, TextureFormat.RGB24, false);

        try
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.24f, 0.26f, 0.24f, 1f);

            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            lightGo.transform.rotation = Quaternion.Euler(28f, 130f, 0f);

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            float gy = terrain.SampleHeight(new Vector3(32f, 0f, 44f));
            float gyLook = terrain.SampleHeight(new Vector3(32f, 0f, 52f));
            cam.transform.position = new Vector3(32f, gy + 1.8f, 44f);
            cam.transform.LookAt(new Vector3(32f, gyLook + 0.35f, 52f));
            terrain.drawHeightmap = false;

            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetReferenceCamera(cam);
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(GrassGenerationController).GetField("_renderingMode", bf)?.SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
            typeof(GrassGenerationController).GetField("_instanceFormat", bf)?.SetValue(ctrl, GrassInstanceFormat.Compact16Bytes);
            typeof(GrassGenerationController).GetField("_colorSourceMode", bf)?.SetValue(ctrl, GrassColorSourceMode.PalettePlusTerrain);
            typeof(GrassGenerationController).GetField("_enableProximityStreaming", bf)?.SetValue(ctrl, false);
            typeof(GrassGenerationController).GetField("_minimumAcceptableNoise", bf)?.SetValue(ctrl, 0f);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.SetEnhancedLightingEnabled(true);
            ctrl.GenerateGrass();
            yield return null;

            // 1. OFF (pré-Sprint 15)
            ctrl.SetMaturityAndBladeShapeEnabled(false);
            yield return null;
            CaptureCameraToTexture(cam, rt, texOff);

            // 2. ON (Sprint 15)
            ctrl.SetMaturityAndBladeShapeEnabled(true);
            yield return null;
            CaptureCameraToTexture(cam, rt, texOn1);

            // 3. Regenera completamente (simula recarga) com mesma seed -> deve produzir imagem idêntica!
            ctrl.GenerateGrass();
            yield return null;
            CaptureCameraToTexture(cam, rt, texOn2);

            Color32[] pxOff = texOff.GetPixels32();
            Color32[] pxOn1 = texOn1.GetPixels32();
            Color32[] pxOn2 = texOn2.GetPixels32();
            int changedOffVsOn = 0;
            int changedAfterReload = 0;
            for (int i = 0; i < pxOff.Length; i++)
            {
                int d1 = Mathf.Abs(pxOff[i].r - pxOn1[i].r) + Mathf.Abs(pxOff[i].g - pxOn1[i].g) + Mathf.Abs(pxOff[i].b - pxOn1[i].b);
                if (d1 > 10) changedOffVsOn++;
                int d2 = Mathf.Abs(pxOn1[i].r - pxOn2[i].r) + Mathf.Abs(pxOn1[i].g - pxOn2[i].g) + Mathf.Abs(pxOn1[i].b - pxOn2[i].b);
                if (d2 > 2) changedAfterReload++;
            }

            Assert.Greater(changedOffVsOn, 100,
                $"Maturidade + dobra em V + variação longitudinal devem alterar visivelmente silhueta/cor na GPU (changed={changedOffVsOn}).");
            Assert.AreEqual(0, changedAfterReload,
                $"Recarga completa com mesma seed deve preservar 100% a identidade de maturidade e silhueta (changedAfterReload={changedAfterReload}).");
        }
        finally
        {
            if (terrain != null) terrain.drawHeightmap = true;
            Object.Destroy(rt);
            Object.Destroy(texOff);
            Object.Destroy(texOn1);
            Object.Destroy(texOn2);
            Object.Destroy(lightGo);
            Object.Destroy(camGo);
            DestroyTerrainBundle(terrainGo, td, layers, texs);
        }
    }

    private static void CaptureCameraToTexture(Camera cam, RenderTexture rt, Texture2D dst)
    {
        RenderTexture prevTarget = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        dst.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        dst.Apply(false, false);
        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;
    }
}
