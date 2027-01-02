using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Testes de unidade/EditMode cobrindo Distance/Frustum Culling, terrenos deslocados da origem,
/// transformação de raízes UV1 local<->mundial, compatibilidade Mesh/ColorMap e fórmulas dos shaders.
/// </summary>
public class GrassSystemTests
{
    private static GrassGenerationController AddLegacyController(GameObject terrain)
    {
        var controller = terrain.AddComponent<GrassGenerationController>();
        var settings = new UnityEditor.SerializedObject(controller);
        settings.FindProperty("_renderingMode").intValue = (int)GrassRenderingMode.ChunkMeshes;
        settings.FindProperty("_distributionVersion").intValue = (int)GrassDistributionVersion.LegacyV1;
        settings.FindProperty("_distributionMode").intValue = (int)GrassDistributionMode.LegacyIndividual;
        settings.FindProperty("_enableProximityStreaming").boolValue = false;
        settings.ApplyModifiedPropertiesWithoutUndo();
        return controller;
    }

    [Test]
    public void NewEditorController_UsesStreamingOnSupportedPlatforms()
    {
        var go = new GameObject();
        try
        {
            var controller = go.AddComponent<GrassGenerationController>();
            Assert.AreEqual(GrassIndirectRenderer.IsPlatformSupported()
                ? GrassRenderingMode.IndirectInstanced : GrassRenderingMode.ChunkMeshes, controller.RenderingMode);
            Assert.IsFalse(controller.HasGeneratedField);
        }
        finally { Object.DestroyImmediate(go); }
    }

    [Test]
    public void Phase1_DistanceCulling_KeepsChunkVisibleWhenCornerIsWithinMaxDistanceAndCenterIsOutside()
    {
        GameObject camGo = new GameObject("TestCamera");
        Camera cam = camGo.AddComponent<Camera>();
        // Chunk de 64x64 centrado em (100, 0, 100) -> quina mais próxima em (68, 0, 68)
        // Câmera em (68, 0, -20): distância até quina = 88m (<= 95m), distância até centro ~= 124.2m (> 95m)
        camGo.transform.position = new Vector3(68f, 0f, -20f);
        camGo.transform.LookAt(new Vector3(100f, 0f, 100f));

        GameObject chunkGo = new GameObject("TestChunk");
        MeshRenderer renderer = chunkGo.AddComponent<MeshRenderer>();
        Bounds chunkBounds = new Bounds(new Vector3(100f, 0f, 100f), new Vector3(64f, 2f, 64f));
        GrassChunk chunk = new GrassChunk(chunkGo, renderer, chunkBounds, chunkBounds.center);
        List<GrassChunk> chunks = new List<GrassChunk> { chunk };

        try
        {
            GrassCullingSystem culling = new GrassCullingSystem();
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 2f);

            Assert.IsTrue(renderer.enabled, "Chunk de 64 m com quina a 88 m deve permanecer visível mesmo com o centro além de 95 m.");
            Assert.LessOrEqual(chunk.SqrDistanceToCamera, 95f * 95f);
            Assert.LessOrEqual(chunk.DistanceToCamera, 95f);

            // Afasta a câmera para 96 m da quina mais próxima (z = -28 -> 68 - (-28) = 96 m)
            camGo.transform.position = new Vector3(68f, 0f, -28f);
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 2f);

            Assert.IsFalse(renderer.enabled, "Chunk inteiro além de 95 m deve ser descartado.");
            Assert.AreEqual(1, culling.LastStats.DistanceCulledChunks);
        }
        finally
        {
            Object.DestroyImmediate(chunkGo);
            Object.DestroyImmediate(camGo);
        }
    }

    [Test]
    public void Phase1_CullingToggleOffAndOn_RestoresAndReappliesVisibility()
    {
        GameObject camGo = new GameObject("TestCameraToggle");
        Camera cam = camGo.AddComponent<Camera>();
        camGo.transform.position = Vector3.zero;
        camGo.transform.rotation = Quaternion.identity; // olhando para +Z

        GameObject nearBehindGo = new GameObject("ChunkBehind");
        GameObject farFrontGo = new GameObject("ChunkFar");
        GameObject nearFrontGo = new GameObject("ChunkVisible");

        MeshRenderer rBehind = nearBehindGo.AddComponent<MeshRenderer>();
        MeshRenderer rFar = farFrontGo.AddComponent<MeshRenderer>();
        MeshRenderer rVisible = nearFrontGo.AddComponent<MeshRenderer>();

        List<GrassChunk> chunks = new List<GrassChunk>
        {
            new GrassChunk(nearBehindGo, rBehind, new Bounds(new Vector3(0f, 0f, -30f), new Vector3(10f, 2f, 10f)), new Vector3(0f, 0f, -30f)),
            new GrassChunk(farFrontGo, rFar, new Bounds(new Vector3(0f, 0f, 150f), new Vector3(10f, 2f, 10f)), new Vector3(0f, 0f, 150f)),
            new GrassChunk(nearFrontGo, rVisible, new Bounds(new Vector3(0f, 0f, 30f), new Vector3(10f, 2f, 10f)), new Vector3(0f, 0f, 30f))
        };

        try
        {
            GrassCullingSystem culling = new GrassCullingSystem();

            // 1. Ambos ligados
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: true, frustumPadding: 2f);
            Assert.IsFalse(rBehind.enabled, "Chunk atrás da câmera deve ser descartado pelo frustum.");
            Assert.IsFalse(rFar.enabled, "Chunk a 150 m deve ser descartado por distância.");
            Assert.IsTrue(rVisible.enabled, "Chunk a 30 m à frente deve estar visível.");
            Assert.AreEqual(1, culling.LastStats.VisibleChunks);
            Assert.AreEqual(1, culling.LastStats.DistanceCulledChunks);
            Assert.AreEqual(1, culling.LastStats.FrustumCulledChunks);

            // 2. Ambos desligados -> todos restaurados
            culling.UpdateCulling(chunks, cam, useDistanceCulling: false, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 2f);
            Assert.IsTrue(rBehind.enabled);
            Assert.IsTrue(rFar.enabled);
            Assert.IsTrue(rVisible.enabled);
            Assert.AreEqual(3, culling.LastStats.VisibleChunks);

            // 3. Reativa apenas Distance Culling
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 2f);
            Assert.IsTrue(rBehind.enabled, "Sem frustum culling, chunk próximo atrás deve permanecer ativo.");
            Assert.IsFalse(rFar.enabled, "Com distance culling reativado, chunk distante deve voltar a ser descartado.");
            Assert.IsTrue(rVisible.enabled);

            // 4. Reativa ambos -> estado original de descarte retorna
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: true, frustumPadding: 2f);
            Assert.IsFalse(rBehind.enabled);
            Assert.IsFalse(rFar.enabled);
            Assert.IsTrue(rVisible.enabled);
        }
        finally
        {
            Object.DestroyImmediate(nearBehindGo);
            Object.DestroyImmediate(farFrontGo);
            Object.DestroyImmediate(nearFrontGo);
            Object.DestroyImmediate(camGo);
        }
    }

    [Test]
    public void Phase1_RecoverChunksFromContainer_DetectsLegacyMeshesWithoutUV1()
    {
        GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
        GameObject legacyChunkGo = new GameObject("LegacyChunk");
        legacyChunkGo.transform.SetParent(container.transform);

        Mesh legacyMesh = new Mesh();
        legacyMesh.SetVertices(new List<Vector3> { Vector3.zero, Vector3.right, Vector3.up });
        legacyMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
        legacyMesh.RecalculateBounds();

        MeshFilter mf = legacyChunkGo.AddComponent<MeshFilter>();
        mf.sharedMesh = legacyMesh;
        legacyChunkGo.AddComponent<MeshRenderer>();

        try
        {
            GrassCullingSystem culling = new GrassCullingSystem();
            List<GrassChunk> recovered = new List<GrassChunk>();
            int count = culling.RecoverChunksFromContainer(container.transform, recovered, out bool hasLegacy);

            Assert.AreEqual(1, count);
            Assert.IsTrue(hasLegacy, "Mesh sem canal UV1 deve ser sinalizada como mesh antiga.");
            Assert.IsFalse(recovered[0].HasRootUV1);
        }
        finally
        {
            Object.DestroyImmediate(legacyMesh);
            Object.DestroyImmediate(container);
        }
    }

    [Test]
    public void Phase2_TerrainLayerUV_AppliesTileSizeAndOffsetCorrectly()
    {
        TerrainLayer layer = new TerrainLayer
        {
            tileSize = new Vector2(4f, 8f),
            tileOffset = new Vector2(1f, 2f)
        };

        try
        {
            Vector2 uv = TerrainDataProcessor.ComputeLayerDiffuseUV(localX: 7f, localZ: 14f, layer);
            Assert.AreEqual(2f, uv.x, 1e-4f);
            Assert.AreEqual(2f, uv.y, 1e-4f);
        }
        finally
        {
            Object.DestroyImmediate(layer);
        }
    }

    [Test]
    public void Phase2_DisplacedTerrain_ConvertsWorldCoordinatesAndLayersAccurately()
    {
        Vector3 terrainOrigin = new Vector3(-120f, 35f, 240f);
        CreateTestTerrain(terrainOrigin, new Vector3(32f, 20f, 32f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));
            processor.ConfigureAllowedLayers(new List<GrassLayerConfig>
            {
                new GrassLayerConfig(0, true),
                new GrassLayerConfig(1, false)
            });

            // Metade X < 16 = camada 0 (grama autorizada); metade X >= 16 = camada 1 (estrada bloqueada)
            Vector3 grassWorldPoint = terrainOrigin + new Vector3(6f, 0f, 16f);
            Vector3 roadWorldPoint = terrainOrigin + new Vector3(26f, 0f, 16f);
            Vector3 outsidePoint = terrainOrigin + new Vector3(-5f, 0f, 16f);

            Vector2 normGrass = processor.WorldToNormalized(grassWorldPoint);
            Assert.AreEqual(6f / 32f, normGrass.x, 1e-4f);
            Assert.AreEqual(0.5f, normGrass.y, 1e-4f);

            Assert.IsTrue(processor.IsInsideTerrainXZ(grassWorldPoint));
            Assert.IsFalse(processor.IsInsideTerrainXZ(outsidePoint));

            // Altura mundial deve incluir o deslocamento Y = 35
            float sampledY = processor.GetSampledHeight(grassWorldPoint);
            Assert.AreEqual(terrainOrigin.y, sampledY, 0.05f);

            Assert.IsTrue(processor.CanGenerateGrass(grassWorldPoint, 0.5f), "Área de grama no terreno deslocado deve permitir geração.");
            Assert.IsFalse(processor.CanGenerateGrass(roadWorldPoint, 0.5f), "Área de estrada não autorizada deve bloquear geração.");
            Assert.IsFalse(processor.CanGenerateGrass(outsidePoint, 0.5f), "Posição fora dos limites do Terrain deve retornar false.");

            TerrainColorMapGenerator.GetTerrainWorldParams(terrain, out Vector4 worldPos, out Vector4 worldSize);
            Assert.AreEqual(terrainOrigin.x, worldPos.x, 1e-4f);
            Assert.AreEqual(terrainOrigin.y, worldPos.y, 1e-4f);
            Assert.AreEqual(terrainOrigin.z, worldPos.z, 1e-4f);
            Assert.AreEqual(32f, worldSize.x, 1e-4f);
            Assert.AreEqual(32f, worldSize.z, 1e-4f);
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void Phase3_ColorMapMemoryEstimate_MatchesPlanTable()
    {
        const long MiB = 1024L * 1024L;
        Assert.AreEqual(1L * MiB, TerrainColorMapGenerator.EstimateMemoryBytes(512, includeMipmaps: false));
        Assert.AreEqual(4L * MiB, TerrainColorMapGenerator.EstimateMemoryBytes(1024, includeMipmaps: false));
        Assert.AreEqual(16L * MiB, TerrainColorMapGenerator.EstimateMemoryBytes(2048, includeMipmaps: false));
        Assert.AreEqual(64L * MiB, TerrainColorMapGenerator.EstimateMemoryBytes(4096, includeMipmaps: false));
    }

    [Test]
    public void Phase4_MeshBuilder_RootsInUV1TransformToWorldSurfaceOnDisplacedTerrain()
    {
        Vector3 terrainOrigin = new Vector3(-80f, 12f, 150f);
        CreateTestTerrain(terrainOrigin, new Vector3(32f, 10f, 32f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GameObject container = new GameObject("TestGrassContainer");
        container.transform.SetParent(terrainGo.transform, false);

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig>
            {
                new GrassLayerConfig(0, true),
                new GrassLayerConfig(1, false)
            };

            List<BladeSegment> segments = new List<BladeSegment>
            {
                new BladeSegment(0.03f, 0.5f),
                new BladeSegment(0.01f, 0.3f)
            };
            List<BladeType> bladeTypes = new List<BladeType>
            {
                new BladeType("TestBlade", new Vector2(0.06f, 0.8f), 5f, segments)
            };

            GrassMeshBuilder builder = new GrassMeshBuilder(processor, container.transform, null);
            List<GrassChunk> chunks = builder.BuildGrassChunksList(
                chunkSize: 32,
                grassDensity: 2,
                leafDispersion: 0.4f,
                grassLayersList: layers,
                bladeTypesList: bladeTypes,
                minTextureWeight: 0.5f,
                perlinNoiseScale: 0.1f,
                clumpingScale: 10f,
                minimumAcceptableNoise: 0f,
                maxVerticesPerChunk: 60000,
                terrainNormalBlend: 0.5f,
                minScaleMultiplier: 1f,
                maxScaleMultiplier: 1f,
                hasTerrainColorMap: true,
                deformationBoundsPadding: 1f,
                out GrassGenerationMetrics metrics
            );

            Assert.Greater(chunks.Count, 0, "Deve gerar ao menos um chunk na metade autorizada.");
            Assert.AreEqual((long)metrics.TotalVertices * 16L, metrics.EstimatedUV1MemoryBytes, "UV1 deve contabilizar exatamente 16 bytes por vértice.");

            // Cada lâmina com 2 segmentos possui 4*2 + 3 = 11 vértices
            const int verticesPerBlade = 11;
            List<Vector4> uv1 = new List<Vector4>();
            List<Color> colors = new List<Color>();

            foreach (GrassChunk chunk in chunks)
            {
                Mesh mesh = chunk.ChunkMeshFilter.sharedMesh;
                mesh.GetUVs(1, uv1);
                mesh.GetColors(colors);

                Assert.AreEqual(mesh.vertexCount, uv1.Count);
                Assert.AreEqual(0, mesh.vertexCount % verticesPerBlade);

                for (int b = 0; b < mesh.vertexCount; b += verticesPerBlade)
                {
                    Vector4 firstRoot = uv1[b];
                    Assert.GreaterOrEqual(firstRoot.w, 0f);
                    Assert.LessOrEqual(firstRoot.w, 1f);

                    // Todos os vértices da lâmina (inclusive a ponta) devem ter exatamente a mesma raiz e valor aleatório
                    for (int v = 1; v < verticesPerBlade; v++)
                    {
                        Assert.AreEqual(firstRoot.x, uv1[b + v].x, 1e-5f);
                        Assert.AreEqual(firstRoot.y, uv1[b + v].y, 1e-5f);
                        Assert.AreEqual(firstRoot.z, uv1[b + v].z, 1e-5f);
                        Assert.AreEqual(firstRoot.w, uv1[b + v].w, 1e-5f);
                    }

                    // A ponta deve ter Color.a == 1 e a base Color.a == 0
                    Assert.AreEqual(0f, colors[b].a, 1e-4f);
                    Assert.AreEqual(1f, colors[b + verticesPerBlade - 1].a, 1e-4f);

                    // Converter UV1.xyz (local do chunk) para mundo deve cair exatamente sobre a superfície da metade autorizada
                    Vector3 rootWorld = chunk.ChunkGameObject.transform.TransformPoint(new Vector3(firstRoot.x, firstRoot.y, firstRoot.z));
                    float expectedY = processor.GetSampledHeight(rootWorld);
                    Assert.AreEqual(expectedY, rootWorld.y, 0.02f, "Raiz reconstruída de UV1 deve coincidir com a altura mundial do terreno deslocado.");
                    Assert.IsTrue(processor.CanGenerateGrass(rootWorld, 0.5f), "Nenhuma lâmina pós-dispersão pode invadir a faixa de estrada.");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(container);
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void Phase5And6_ShaderMath_MatchesReferenceTableVariationAndNormals()
    {
        float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // 1. Curvas de referência (tabela de docs/plano-grama.md, variação = 0)
        Assert.AreEqual(1.00f, 1f - Smoothstep(50f, 90f, 30f), 0.01f);
        Assert.AreEqual(0.84f, 1f - Smoothstep(50f, 90f, 60f), 0.01f);
        Assert.AreEqual(0.50f, 1f - Smoothstep(50f, 90f, 70f), 0.01f);
        Assert.AreEqual(0.16f, 1f - Smoothstep(50f, 90f, 80f), 0.01f);
        Assert.AreEqual(0.00f, 1f - Smoothstep(50f, 90f, 90f), 0.01f);

        Assert.AreEqual(0.00f, Smoothstep(30f, 90f, 30f), 0.01f);
        Assert.AreEqual(0.07f, Smoothstep(30f, 90f, 40f), 0.01f);
        Assert.AreEqual(0.26f, Smoothstep(30f, 90f, 50f), 0.01f);
        Assert.AreEqual(0.50f, Smoothstep(30f, 90f, 60f), 0.01f);
        Assert.AreEqual(0.74f, Smoothstep(30f, 90f, 70f), 0.01f);
        Assert.AreEqual(0.93f, Smoothstep(30f, 90f, 80f), 0.01f);
        Assert.AreEqual(1.00f, Smoothstep(30f, 90f, 90f), 0.01f);

        // 2. Variação individual (4 m) antecipa o fade sem nunca ultrapassar FadeEnd = 90 m
        float scaleAt86MaxVar = 1f - Smoothstep(50f, 90f, 86f + 1.0f * 4f);
        float scaleAt90MinVar = 1f - Smoothstep(50f, 90f, 90f + 0.0f * 4f);
        Assert.AreEqual(0f, scaleAt86MaxVar, 1e-5f, "Folha com random=1 e variação=4 m deve zerar em 86 m.");
        Assert.AreEqual(0f, scaleAt90MinVar, 1e-5f, "Folha com random=0 deve zerar no máximo em 90 m.");

        // 3. Normal blending separado: raiz = 0.6 perto, distância = 1.0 a 90 m (100% terreno)
        Vector3 bladeNormal = new Vector3(1f, 0f, 0f);
        Vector3 terrainNormal = Vector3.up;

        float nearRootMask = 1f - Smoothstep(0f, 0.4f, 0f);
        float nearNormalT = Mathf.Clamp01(Mathf.Max(nearRootMask * 0.6f, 0f * 1f));
        Assert.AreEqual(0.6f, nearNormalT, 1e-4f, "Perto da câmera na raiz, influência da normal deve ser 0,6.");

        float farMaskAt90 = Smoothstep(30f, 90f, 90f);
        float farNormalT = Mathf.Clamp01(Mathf.Max(0f * 0.6f, farMaskAt90 * 1f));
        Vector3 farNormal = Vector3.Lerp(bladeNormal, terrainNormal, farNormalT).normalized;
        Assert.AreEqual(1f, farNormalT, 1e-4f, "A 90 m, influência da normal deve alcançar 100% do terreno.");
        Assert.AreEqual(0f, Vector3.Distance(terrainNormal, farNormal), 1e-4f);
    }

    [Test]
    public void Phase6_ColorModeCompatibility_PreventsDoubleDarkeningAndGrayFallback()
    {
        float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // Espelha exatamente a tabela 2x2 e as curvas smoothstep de EvaluateGrassTerrainBlend no GrassTerrainBlend.shadersubgraph
        Color EvaluateBlend(Color mapColor, bool hasMap, Color vcol, bool meshHasBakedColor, Color fallbackColor, float height01, float distance)
        {
            float hasColorMap = hasMap ? 1f : 0f;
            float baked = meshHasBakedColor ? 1f : 0f;

            Color fallbackTerrain = Color.Lerp(fallbackColor, vcol, baked);
            Color terrainColor = Color.Lerp(fallbackTerrain, mapColor, hasColorMap);
            Color bladeColor = Color.Lerp(terrainColor * vcol, vcol, baked);

            float rootMask = 1f - Smoothstep(0f, 0.4f, height01);
            float farMask = Smoothstep(30f, 90f, distance);

            Color nearColor = Color.Lerp(bladeColor, terrainColor, rootMask);
            return Color.Lerp(nearColor, terrainColor, farMask);
        }

        Color terrainGreen = new Color(0.3f, 0.6f, 0.2f, 1f);
        Color fallbackGreen = new Color(0.28f, 0.48f, 0.18f, 1f);
        Color neutralTipVCol = new Color(0.95f, 0.95f, 0.95f, 1f);
        Color bakedTipVCol = terrainGreen * 0.95f;

        // Caso 1: Mapa presente + mesh neutra -> ponta perto = terrain * neutralVCol
        Color c1 = EvaluateBlend(terrainGreen, true, neutralTipVCol, false, fallbackGreen, height01: 1f, distance: 10f);
        Assert.AreEqual(terrainGreen.g * 0.95f, c1.g, 1e-4f);

        // Verifica que a máscara da raiz é suavizada (smoothstep), não linear, em altura intermediária (0.1 -> t=0.25 -> 1 - 0.15625 = 0.84375)
        Color c1MidRoot = EvaluateBlend(terrainGreen, true, new Color(0.5f, 0.5f, 0.5f, 1f), false, fallbackGreen, height01: 0.1f, distance: 10f);
        float expectedMidRootG = Mathf.Lerp(terrainGreen.g * 0.5f, terrainGreen.g, 1f - Smoothstep(0f, 0.4f, 0.1f));
        Assert.AreEqual(expectedMidRootG, c1MidRoot.g, 1e-4f);

        // Caso 2: Mapa presente + mesh antiga com cor assada -> NÃO escurece duplamente (não faz terrainGreen * terrainGreen!)
        Color c2 = EvaluateBlend(terrainGreen, true, bakedTipVCol, true, fallbackGreen, height01: 1f, distance: 10f);
        Assert.AreEqual(bakedTipVCol.g, c2.g, 1e-4f, "Atribuir Color Map sobre mesh gerada sem mapa não deve multiplicar a cor duas vezes.");
        Color c2Far = EvaluateBlend(terrainGreen, true, bakedTipVCol, true, fallbackGreen, height01: 1f, distance: 90f);
        Assert.AreEqual(terrainGreen.g, c2Far.g, 1e-4f, "A 90 m deve convergir para a cor do Color Map mesmo em mesh gerada sem mapa.");

        // Caso 3: Mapa ausente + mesh com cor assada -> fallback exato para Vertex Color
        Color c3 = EvaluateBlend(Color.black, false, bakedTipVCol, true, fallbackGreen, height01: 1f, distance: 10f);
        Assert.AreEqual(bakedTipVCol.g, c3.g, 1e-4f);

        // Caso 4: Mapa ausente + mesh neutra -> usa FallbackGrassColor (nunca fica cinza/branco)
        Color c4 = EvaluateBlend(Color.black, false, neutralTipVCol, false, fallbackGreen, height01: 1f, distance: 10f);
        Assert.AreEqual(fallbackGreen.g * 0.95f, c4.g, 1e-4f);
        Assert.Greater(c4.g, c4.r, "Fallback de mesh neutra sem mapa deve manter tom de vegetação e não cinza neutro.");
    }

    [Test]
    public void Phase7_LegacyMeshWithoutUV1_AutomaticallyDisablesShaderDistanceFade()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(32f, 10f, 32f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        Shader grassShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GrassShaderGraph.shadergraph");
        Material testMat = grassShader != null ? new Material(grassShader) : new Material(Shader.Find("Universal Render Pipeline/Lit"));

        GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
        container.transform.SetParent(terrainGo.transform, false);

        GameObject legacyChunkGo = new GameObject("LegacyChunk");
        legacyChunkGo.transform.SetParent(container.transform, false);

        Mesh legacyMesh = new Mesh();
        legacyMesh.SetVertices(new List<Vector3> { Vector3.zero, Vector3.right, Vector3.up });
        legacyMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
        legacyMesh.RecalculateBounds();
        legacyChunkGo.AddComponent<MeshFilter>().sharedMesh = legacyMesh;
        legacyChunkGo.AddComponent<MeshRenderer>().sharedMaterial = testMat;

        try
        {
            GrassGenerationController controller = terrainGo.AddComponent<GrassGenerationController>();
            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(controller);
            so.FindProperty("_grassMaterial").objectReferenceValue = testMat;
            so.FindProperty("_isDistanceFadeEnabled").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            controller.RecoverExistingChunksIfNeeded();
            controller.SyncShaderProperties();

            Assert.IsTrue(controller.HasLegacyMeshesWithoutUV1, "Controller deve detectar mesh sem UV1.");
            if (grassShader != null)
            {
                Assert.AreEqual(0f, testMat.GetFloat("_DistanceFadeEnabled"), 1e-4f, "Com mesh antiga sem UV1, _DistanceFadeEnabled deve ser forçado a 0 no material.");
                Assert.IsTrue(grassShader.FindPropertyIndex("_RootNormalBlendStrength") >= 0);
                Assert.IsTrue(grassShader.FindPropertyIndex("_DistanceNormalBlendStrength") >= 0);
                Assert.IsTrue(grassShader.FindPropertyIndex("_MeshHasBakedTerrainColor") >= 0);
                Assert.IsTrue(grassShader.FindPropertyIndex("_FallbackGrassColor") >= 0);
                Assert.IsTrue(grassShader.FindPropertyIndex("_DistanceFadeVariation") >= 0);
            }
        }
        finally
        {
            Object.DestroyImmediate(legacyMesh);
            Object.DestroyImmediate(testMat);
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void MemoryStage2_UV1AttributeDescriptor_DistinguishesMissingDim2Dim4AndNonReadableMesh()
    {
        Mesh meshNoUV1 = new Mesh();
        meshNoUV1.SetVertices(new List<Vector3> { Vector3.zero, Vector3.right, Vector3.up });
        meshNoUV1.SetTriangles(new[] { 0, 1, 2 }, 0);

        Mesh meshUV1Dim2 = new Mesh();
        meshUV1Dim2.SetVertices(new List<Vector3> { Vector3.zero, Vector3.right, Vector3.up });
        meshUV1Dim2.SetTriangles(new[] { 0, 1, 2 }, 0);
        meshUV1Dim2.SetUVs(1, new List<Vector2> { Vector2.zero, Vector2.one, Vector2.up });

        Mesh meshUV1Dim4 = new Mesh();
        meshUV1Dim4.SetVertices(new List<Vector3> { Vector3.zero, Vector3.right, Vector3.up });
        meshUV1Dim4.SetTriangles(new[] { 0, 1, 2 }, 0);
        meshUV1Dim4.SetUVs(1, new List<Vector4> { Vector4.zero, Vector4.one, Vector4.one });

        try
        {
            Assert.IsFalse(GrassCullingSystem.HasValidRootUV1Layout(meshNoUV1), "Mesh sem UV1 não deve passar.");
            Assert.IsFalse(GrassCullingSystem.HasValidRootUV1Layout(meshUV1Dim2), "Mesh com UV1 de 2 componentes não deve passar.");
            Assert.IsTrue(GrassCullingSystem.HasValidRootUV1Layout(meshUV1Dim4), "Mesh com UV1 de 4 componentes deve passar.");

            // Mesmo após UploadMeshData(true) (sem cópia legível na CPU), a consulta ao atributo deve continuar funcionando
            meshUV1Dim4.UploadMeshData(markNoLongerReadable: true);
            Assert.IsFalse(meshUV1Dim4.isReadable);
            Assert.IsTrue(GrassCullingSystem.HasValidRootUV1Layout(meshUV1Dim4), "Detecção de UV1 via VertexAttribute deve funcionar sem leitura na CPU.");
        }
        finally
        {
            Object.DestroyImmediate(meshNoUV1);
            Object.DestroyImmediate(meshUV1Dim2);
            Object.DestroyImmediate(meshUV1Dim4);
        }
    }

    [Test]
    public void MemoryStage2_ClearAndRegenerate_DestroysOwnedMeshesAndPreservesSharedMeshes()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(16f, 10f, 16f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GameObject externalHolder = new GameObject("ExternalSharedMeshHolder");
        Mesh sharedExternalMesh = new Mesh { name = "SharedExternalMesh" };
        sharedExternalMesh.SetVertices(new List<Vector3> { Vector3.zero, Vector3.right, Vector3.up });
        sharedExternalMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
        externalHolder.AddComponent<MeshFilter>().sharedMesh = sharedExternalMesh;

        try
        {
            GrassGenerationController controller = AddLegacyController(terrainGo);
            controller.InjectDefaultTestData();

            // 5 ciclos consecutivos de regeneração (critério da Etapa 2)
            Mesh previousChunkMesh = null;
            for (int cycle = 0; cycle < 5; cycle++)
            {
                controller.GenerateGrass();
                Assert.Greater(controller.ActiveChunks.Count, 0);
                if (previousChunkMesh != null)
                {
                    Assert.IsTrue(previousChunkMesh == null, "Mesh própria da geração anterior deve ser destruída após regenerar.");
                }
                previousChunkMesh = controller.ActiveChunks[0].ChunkMeshFilter.sharedMesh;
                Assert.IsNotNull(controller.ActiveChunks[0].OwnershipTag);
                Assert.IsTrue(controller.ActiveChunks[0].OwnershipTag.OwnsMeshInstance);
            }

            // Injeta um filho usando uma mesh compartilhada externa (não deve ser destruída pelo ClearOldGrass)
            Transform container = terrainGo.transform.Find(GrassGenerationController.GrassContainerName);
            GameObject sharedChild = new GameObject("SharedChild");
            sharedChild.transform.SetParent(container, false);
            sharedChild.AddComponent<MeshFilter>().sharedMesh = sharedExternalMesh;
            sharedChild.AddComponent<GrassChunkOwnedMeshTag>().Initialize(true, 2, 0, 1, false);

            controller.ClearOldGrass();

            Assert.AreEqual(0, controller.ActiveChunks.Count);
            Assert.IsTrue(previousChunkMesh == null, "Mesh própria deve ser destruída ao limpar.");
            Assert.IsTrue(sharedExternalMesh != null, "Mesh compartilhada com outro objeto fora do container deve ser preservada.");
        }
        finally
        {
            Object.DestroyImmediate(externalHolder);
            if (sharedExternalMesh != null) Object.DestroyImmediate(sharedExternalMesh);
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void MemoryStage3_DeterministicSampler_IsIndependentOfOrderChunkSizeAndPartialReload()
    {
        Vector3 terrainOrigin = new Vector3(45f, 10f, -60f);
        CreateTestTerrain(terrainOrigin, new Vector3(32f, 10f, 32f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            List<BladeType> bladeTypes = new List<BladeType>
            {
                new BladeType("DetBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) })
            };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 16,
                GrassDensity = 3,
                LeafDispersion = 0.5f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.8f,
                MaxScaleMultiplier = 1.3f,
                HasTerrainColorMap = true,
                Seed = 4242
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(processor, layers, bladeTypes, settings);

            // Ordem direta: chunk (0,0) depois (0,1)
            List<GrassBladeSample> forward00 = new List<GrassBladeSample>();
            List<GrassBladeSample> forward01 = new List<GrassBladeSample>();
            sampler.SampleChunk(0, 0, 16, forward00, out _);
            sampler.SampleChunk(0, 1, 16, forward01, out _);

            // Ordem inversa: chunk (0,1) depois (0,0)
            List<GrassBladeSample> reverse01 = new List<GrassBladeSample>();
            List<GrassBladeSample> reverse00 = new List<GrassBladeSample>();
            sampler.SampleChunk(0, 1, 16, reverse01, out _);
            sampler.SampleChunk(0, 0, 16, reverse00, out _);

            Assert.Greater(forward00.Count, 0);
            Assert.AreEqual(forward00.Count, reverse00.Count);
            Assert.AreEqual(forward01.Count, reverse01.Count);

            for (int i = 0; i < forward00.Count; i++)
            {
                Assert.AreEqual(forward00[i].RootWorldPosition, reverse00[i].RootWorldPosition);
                Assert.AreEqual(forward00[i].Scale, reverse00[i].Scale);
                Assert.AreEqual(forward00[i].YawRadians, reverse00[i].YawRadians);
                Assert.AreEqual(forward00[i].BladeRandom01, reverse00[i].BladeRandom01);
            }

            // Tamanho de lote diferente: 1 chunk de 32m deve produzir a união exata dos 4 subchunks de 16m
            List<GrassBladeSample> forward10 = new List<GrassBladeSample>();
            List<GrassBladeSample> forward11 = new List<GrassBladeSample>();
            sampler.SampleChunk(1, 0, 16, forward10, out _);
            sampler.SampleChunk(1, 1, 16, forward11, out _);

            List<GrassBladeSample> chunk32 = new List<GrassBladeSample>();
            sampler.SampleChunk(0, 0, 32, chunk32, out _);
            Assert.AreEqual(
                forward00.Count + forward01.Count + forward10.Count + forward11.Count,
                chunk32.Count,
                "A distribuição deve ser independente do tamanho do chunk."
            );
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void MemoryStage4_GrassInstanceData_IsExactly32BytesAndRoundTripsAllFields()
    {
        Assert.AreEqual(32, System.Runtime.InteropServices.Marshal.SizeOf<GrassInstanceData>(), "GrassInstanceData deve ocupar exatamente 32 bytes.");
        Assert.AreEqual(0, (int)System.Runtime.InteropServices.Marshal.OffsetOf<GrassInstanceData>(nameof(GrassInstanceData.RootX)));
        Assert.AreEqual(12, (int)System.Runtime.InteropServices.Marshal.OffsetOf<GrassInstanceData>(nameof(GrassInstanceData.YawAndRandomPacked)));
        Assert.AreEqual(16, (int)System.Runtime.InteropServices.Marshal.OffsetOf<GrassInstanceData>(nameof(GrassInstanceData.Scale)));
        Assert.AreEqual(20, (int)System.Runtime.InteropServices.Marshal.OffsetOf<GrassInstanceData>(nameof(GrassInstanceData.ColorRGBA8)));
        Assert.AreEqual(24, (int)System.Runtime.InteropServices.Marshal.OffsetOf<GrassInstanceData>(nameof(GrassInstanceData.NormalOct16x2)));
        Assert.AreEqual(28, (int)System.Runtime.InteropServices.Marshal.OffsetOf<GrassInstanceData>(nameof(GrassInstanceData.ProfileAndFlags)));

        // 10 milhões de instâncias * 32 bytes ~= 305.18 MiB (dentro do orçamento < 500 MiB)
        double tenMillionMiB = (10_000_000d * GrassInstanceData.StrideBytes) / (1024d * 1024d);
        Assert.AreEqual(305.18d, tenMillionMiB, 0.05d);

        Vector3 terrainOrigin = new Vector3(-50f, 12f, 80f);
        GrassBladeSample sample = new GrassBladeSample
        {
            RootWorldPosition = terrainOrigin + new Vector3(123.45f, 4.5f, 67.89f),
            TerrainNormal = new Vector3(0.32f, 0.89f, -0.325f).normalized,
            YawRadians = 4.123f,
            Scale = 1.18f,
            BladeRandom01 = 0.731f,
            BaseColor = new Color(0.92f, 0.88f, 0.84f, 1f),
            BladeTypeIndex = 3
        };

        GrassInstanceData packed = GrassInstanceData.Pack(sample, terrainOrigin, terrainNormalBlend: 0.7f, hasBakedTerrainColor: true);

        Assert.AreEqual(123.45f, packed.RootX, 1e-4f);
        Assert.AreEqual(4.5f, packed.RootY, 1e-4f);
        Assert.AreEqual(67.89f, packed.RootZ, 1e-4f);
        Assert.AreEqual(1.18f, packed.Scale, 1e-5f);

        GrassInstanceData.UnpackYawAndRandom(packed.YawAndRandomPacked, out float yaw, out float rand01);
        Assert.AreEqual(sample.YawRadians, yaw, 1e-3f);
        Assert.AreEqual(sample.BladeRandom01, rand01, 1e-4f);

        Color unpackedCol = GrassInstanceData.UnpackColorRGBA8(packed.ColorRGBA8);
        Assert.AreEqual(sample.BaseColor.r, unpackedCol.r, 1f / 255f);
        Assert.AreEqual(sample.BaseColor.g, unpackedCol.g, 1f / 255f);
        Assert.AreEqual(sample.BaseColor.b, unpackedCol.b, 1f / 255f);

        Vector3 unpackedNormal = GrassInstanceData.UnpackNormalOctahedral(packed.NormalOct16x2);
        Assert.Less(Vector3.Angle(sample.TerrainNormal, unpackedNormal), 0.1f, "Codificação octaédrica de normal deve ter erro < 0.1 grau.");

        GrassInstanceData.UnpackProfileAndFlags(packed.ProfileAndFlags, out int profileIdx, out float nBlend, out bool baked);
        Assert.AreEqual(3, profileIdx);
        Assert.AreEqual(0.7f, nBlend, 1f / 255f);
        Assert.IsTrue(baked);
    }

    [Test]
    public void MemoryStage5_StreamingManager_HandlesHysteresisTeleportAndRegionInvalidation()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType blade = new BladeType("StreamBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            List<BladeType> bladeTypes = new List<BladeType> { blade };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 777
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(processor, layers, bladeTypes, settings);
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 64L * 1024L * 1024L));
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 1f);

            // Carrega ao redor de (16, 0, 16)
            for (int f = 0; f < 16; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), drawDistance: 40f, preloadRadius: 50f, unloadRadius: 70f,
                    maxBuildMsPerFrame: 16f, maxUploadBytesPerFrame: 16L * 1024L * 1024L, terrainNormalBlend: 0.7f, hasBakedTerrainColor: false);
            }

            int initialResident = streaming.ResidentChunkCount;
            int initialInstances = renderer.ResidentInstanceCount;
            Assert.Greater(initialResident, 0, "Streaming deve carregar chunks próximos.");
            Assert.Greater(initialInstances, 0);

            // Teleporta para longe (> unloadRadius) -> todos os chunks residentes devem ser descarregados
            streaming.UpdateStreaming(new Vector3(500f, 0f, 500f), drawDistance: 40f, preloadRadius: 50f, unloadRadius: 70f,
                maxBuildMsPerFrame: 16f, maxUploadBytesPerFrame: 16L * 1024L * 1024L, terrainNormalBlend: 0.7f, hasBakedTerrainColor: false);

            Assert.AreEqual(0, streaming.ResidentChunkCount, "Após teleporte além do raio de unload, chunks antigos devem ser liberados.");
            Assert.AreEqual(0, renderer.ResidentInstanceCount, "Pool GPU deve retornar a zero instâncias usadas sem vazamentos.");

            // Retorna à mesma região -> mesma contagem exata, sem duplicatas
            for (int f = 0; f < 16; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), drawDistance: 40f, preloadRadius: 50f, unloadRadius: 70f,
                    maxBuildMsPerFrame: 16f, maxUploadBytesPerFrame: 16L * 1024L * 1024L, terrainNormalBlend: 0.7f, hasBakedTerrainColor: false);
            }

            Assert.AreEqual(initialResident, streaming.ResidentChunkCount, "Retornar à região deve reproduzir a mesma residência sem duplicatas.");
            Assert.AreEqual(initialInstances, renderer.ResidentInstanceCount, "Retornar à região deve reproduzir exatamente a mesma contagem de folhas.");

            // Invalidação regional libera somente chunks afetados
            int invalidated = streaming.InvalidateRegion(new Bounds(new Vector3(16f, 0f, 16f), new Vector3(10f, 20f, 10f)));
            Assert.Greater(invalidated, 0, "InvalidateRegion deve marcar/descarregar chunks atingidos.");
        }
        finally
        {
            streaming.Reset();
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void MemoryStage4_IndirectCommandResize_PreservesAllPreviousCommandsBeyond64()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        BladeType blade = new BladeType("ResizeBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();

        try
        {
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 32L * 1024L * 1024L, blockCapacityInstances: 16384));

            // Aloca 70 pequenos chunks no mesmo bloco (> capacidade inicial de 64 comandos!)
            const int chunkCount = 70;
            const int instancesPerChunk = 10;
            List<GrassBladeSample> samples = new List<GrassBladeSample>(instancesPerChunk);
            for (int i = 0; i < instancesPerChunk; i++)
            {
                samples.Add(new GrassBladeSample
                {
                    RootWorldPosition = new Vector3(i * 0.2f, 0f, 0f),
                    TerrainNormal = Vector3.up,
                    Scale = 1f,
                    BladeRandom01 = 0.5f,
                    BaseColor = Color.white
                });
            }

            for (int c = 0; c < chunkCount; c++)
            {
                Bounds b = new Bounds(new Vector3(c * 2f, 0f, 0f), Vector3.one);
                Assert.IsTrue(renderer.TryAllocateAndUploadChunk(samples, b, Vector3.zero, 0.7f, false, out _));
            }

            Assert.AreEqual(1, renderer.BlockCount, "Todos os 70 chunks devem caber no mesmo bloco.");

            GrassCullingStats stats = default;
            renderer.RenderVisibleChunks(
                targetCamera: null,
                useDistanceCulling: false,
                maxRenderDistance: 95f,
                useFrustumCulling: false,
                frustumPadding: 2f,
                worldRenderBounds: new Bounds(Vector3.zero, Vector3.one * 500f),
                ref stats
            );

            Assert.AreEqual(chunkCount, renderer.LastVisibleChunkCount);
            Assert.AreEqual(chunkCount * instancesPerChunk, renderer.LastDrawnInstanceCount);

            GraphicsBuffer.IndirectDrawIndexedArgs[] cmds = new GraphicsBuffer.IndirectDrawIndexedArgs[chunkCount];
            int copied = renderer.CopyLastBlockCommands(0, cmds);
            Assert.AreEqual(chunkCount, copied, "Todos os 70 comandos devem estar presentes após o redimensionamento de 64 para 128.");

            // Verifica que os 64 primeiros comandos NÃO foram perdidos no resize
            for (int c = 0; c < chunkCount; c++)
            {
                Assert.AreEqual((uint)instancesPerChunk, cmds[c].instanceCount, $"Comando {c} perdeu instanceCount após resize.");
                Assert.AreEqual((uint)(c * instancesPerChunk), cmds[c].startInstance, $"Comando {c} perdeu startInstance após resize.");
            }
        }
        finally
        {
            renderer.Dispose();
        }
    }

    [Test]
    public void MemoryStage4_BlockPoolCoalescing_ReusesFreedSlotsWithoutNewBlockOrFragmentation()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        BladeType blade = new BladeType("PoolBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();

        try
        {
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 16L * 1024L * 1024L, blockCapacityInstances: 4096));

            List<GrassBladeSample> batch1000 = CreateDummySamples(1000);
            List<GrassBladeSample> batch2000 = CreateDummySamples(2000);

            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch1000, new Bounds(Vector3.zero, Vector3.one), Vector3.zero, 0.7f, false, out var hA));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch1000, new Bounds(Vector3.right * 10f, Vector3.one), Vector3.zero, 0.7f, false, out var hB));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch1000, new Bounds(Vector3.right * 20f, Vector3.one), Vector3.zero, 0.7f, false, out var hC));
            Assert.AreEqual(1, renderer.BlockCount);

            // Libera B e depois A -> faixas livres [0..1000) e [1000..2000) devem coalescer em [0..2000)
            renderer.ReleaseChunk(ref hB);
            renderer.ReleaseChunk(ref hA);

            Assert.AreEqual(2, renderer.GetBlockFreeRangeCount(0), "Deve haver apenas duas faixas livres: [0..2000) coalescida e [3000..4096).");

            // Alocar 2000 instâncias deve reutilizar [0..2000) no mesmo bloco, sem alocar bloco novo
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch2000, new Bounds(Vector3.forward * 10f, Vector3.one), Vector3.zero, 0.7f, false, out var hMerged));
            Assert.AreEqual(1, renderer.BlockCount, "Coalescência deve evitar alocação de novo bloco GPU.");
            Assert.AreEqual(0, hMerged.StartIndex, "Faixa coalescida [0..2000) deve ser reutilizada.");
            Assert.AreEqual(3000, renderer.ResidentInstanceCount);

            renderer.ReleaseChunk(ref hC);
            renderer.ReleaseChunk(ref hMerged);
            Assert.AreEqual(1, renderer.GetBlockFreeRangeCount(0), "Após liberar tudo, o bloco deve coalescer em 1 única faixa livre integral.");
            Assert.AreEqual(0, renderer.ResidentInstanceCount);
        }
        finally
        {
            renderer.Dispose();
        }
    }

    [Test]
    public void MemoryStage4_GlobalBudgetExhaustion_RespectsTotalMemoryCapIncludingOverhead()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        BladeType blade = new BladeType("BudgetBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();

        try
        {
            // Orçamento apertado de 2 MiB totais (inclui staging CPU + overhead externo + blocos GPU)
            const long tightBudgetBytes = 2L * 1024L * 1024L;
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: tightBudgetBytes, blockCapacityInstances: 16384));

            // Simula overhead externo de 1 MiB (ex.: grade de streaming + listas temporárias)
            renderer.ExternalOverheadBytes = 1024L * 1024L;

            List<GrassBladeSample> batch8k = CreateDummySamples(8192); // 256 KiB em GPU
            int succeeded = 0;
            for (int i = 0; i < 16; i++)
            {
                if (renderer.TryAllocateAndUploadChunk(batch8k, new Bounds(Vector3.right * i, Vector3.one), Vector3.zero, 0.7f, false, out _))
                {
                    succeeded++;
                }
                else
                {
                    break;
                }
            }

            Assert.Greater(succeeded, 0, "Deve alocar enquanto houver folga no orçamento global.");
            Assert.IsTrue(renderer.BudgetExceeded, "Ao esgotar o orçamento global, BudgetExceeded deve ser sinalizado.");
            Assert.LessOrEqual(renderer.TotalTrackedBudgetBytes, tightBudgetBytes, "Alocação total contabilizada não pode exceder o orçamento global.");
        }
        finally
        {
            renderer.Dispose();
        }
    }

    [Test]
    public void MemoryStage5_StrictPerFrameUploadBudget_SplitsLargeChunkAcrossFramesWithoutExceedingCap()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType blade = new BladeType("SliceBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            List<BladeType> bladeTypes = new List<BladeType> { blade };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 909
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(processor, layers, bladeTypes, settings);
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 64L * 1024L * 1024L));
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 1f);

            // Limite estrito de 4 KiB/frame (= 128 instâncias/frame), muito menor que um chunk (~2000 instâncias = ~64 KiB)
            const long strictCapBytes = 4096L;
            bool sawMultiFrameUpload = false;
            int safetyFrames = 0;

            while (streaming.ResidentChunkCount == 0 && safetyFrames < 64)
            {
                streaming.UpdateStreaming(
                    new Vector3(16f, 0f, 16f),
                    drawDistance: 40f,
                    preloadRadius: 45f,
                    unloadRadius: 70f,
                    maxBuildMsPerFrame: 16f,
                    maxUploadBytesPerFrame: strictCapBytes,
                    terrainNormalBlend: 0.7f,
                    hasBakedTerrainColor: false
                );

                Assert.LessOrEqual(
                    streaming.LastFrameUploadedBytes,
                    strictCapBytes,
                    $"Frame {safetyFrames} ultrapassou o limite estrito de upload ({streaming.LastFrameUploadedBytes} > {strictCapBytes})."
                );

                if (streaming.ResidentChunkCount == 0 && streaming.HasInProgressUpload)
                {
                    sawMultiFrameUpload = true;
                    Assert.AreEqual(0, renderer.ResidentInstanceCount, "Chunk em upload parcial não pode ser publicado/desenhado antes de concluir.");
                }

                safetyFrames++;
            }

            Assert.IsTrue(sawMultiFrameUpload, "Chunk grande deve ser dividido em múltiplos frames sob limite de 4 KiB/frame.");
            Assert.Greater(streaming.ResidentChunkCount, 0, "Chunk deve finalizar e ser commitado após todas as fatias.");
            Assert.Greater(renderer.ResidentInstanceCount, 128);

            // Testa cancelamento no meio do upload após teleporte (sem vazamento de slots reservados)
            streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), 40f, 45f, 70f, 16f, strictCapBytes, 0.7f, false);
            streaming.UpdateStreaming(new Vector3(500f, 0f, 500f), 40f, 45f, 70f, 16f, strictCapBytes, 0.7f, false);
            Assert.IsFalse(streaming.HasInProgressUpload);
            Assert.AreEqual(0, streaming.ResidentChunkCount);
            Assert.AreEqual(0, renderer.ResidentInstanceCount);
            Assert.AreEqual(1, renderer.GetBlockFreeRangeCount(0), "Reserva cancelada no teleporte deve coalescer de volta sem vazamento.");
        }
        finally
        {
            streaming.Reset();
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void MemoryStage4_CommandBufferGrowth_RespectsGlobalMemoryCap()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        BladeType blade = new BladeType("CmdBudgetBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();

        try
        {
            const long capBytes = 2L * 1024L * 1024L;
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: capBytes, blockCapacityInstances: 8192));

            List<GrassBladeSample> batch10 = CreateDummySamples(10);
            int admitted = 0;
            // Admite exatamente 64 chunks (capacidade inicial do buffer de comandos)
            for (int i = 0; i < 64; i++)
            {
                if (renderer.TryAllocateAndUploadChunk(batch10, new Bounds(Vector3.right * i, Vector3.one), Vector3.zero, 0.7f, false, out _))
                    admitted++;
            }
            Assert.AreEqual(64, admitted, "Os 64 primeiros chunks devem ser admitidos na capacidade inicial de comandos.");

            // Pressiona o overhead externo até deixar quase zero de folga antes da expansão do 65º comando
            long remainingBefore65th = System.Math.Max(0L, capBytes - renderer.TotalTrackedBudgetBytes);
            renderer.ExternalOverheadBytes = remainingBefore65th;

            // 65º chunk exigiria expandir o buffer de comandos além do teto -> deve ser recusado na admissão
            bool admitted65th = renderer.TryAllocateAndUploadChunk(batch10, new Bounds(Vector3.right * 100f, Vector3.one), Vector3.zero, 0.7f, false, out _);
            Assert.IsFalse(admitted65th, "65º chunk deve ser recusado na admissão quando expansão de comandos exceder o orçamento global.");

            GrassCullingStats stats = default;
            renderer.RenderVisibleChunks(null, false, 95f, false, 2f, new Bounds(Vector3.zero, Vector3.one * 200f), ref stats);

            Assert.LessOrEqual(renderer.TotalTrackedBudgetBytes, capBytes, "Crescimento do buffer de comandos não deve ultrapassar o orçamento global.");
            Assert.AreEqual(64, renderer.LastVisibleChunkCount, "Todos os 64 chunks admitidos devem permanecer visíveis e desenhados.");
            Assert.AreEqual(
                renderer.ResidentInstanceCount,
                renderer.LastDrawnInstanceCount,
                "Todos os chunks admitidos como residentes devem possuir comando garantido e ser desenhados (sem sumiço silencioso)."
            );
        }
        finally
        {
            renderer.Dispose();
        }
    }

    [Test]
    public void MemoryStage5_InvalidateRegion_RefreshesAlphamapCacheAfterDynamicTerrainPaint()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType blade = new BladeType("PaintBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            List<BladeType> bladeTypes = new List<BladeType> { blade };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 321
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(processor, layers, bladeTypes, settings);
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 32L * 1024L * 1024L));
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 1f);

            // Carrega chunk (0,0) (X em [0..32) = camada 0 grama autorizada)
            for (int f = 0; f < 10; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), 40f, 45f, 70f, 16f, 4L * 1024L * 1024L, 0.7f, false);
            }

            Assert.Greater(renderer.ResidentInstanceCount, 0);
            Assert.Greater(streaming.LastFrameTimings.TotalMs, 0f, "Telemetria de tempo total do streaming deve registrar o custo completo.");

            // Pinta TODA a metade com grama [0..16) em X e [0..32) em Z do alphamap como camada 1 (estrada bloqueada) em tempo de execução
            float[,,] paintedPatch = new float[32, 16, 2];
            for (int z = 0; z < 32; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    paintedPatch[z, x, 0] = 0f;
                    paintedPatch[z, x, 1] = 1f;
                }
            }
            terrainData.SetAlphamaps(0, 0, paintedPatch);

            // Invalida toda a metade repintada -> deve atualizar o cache de alphamaps e recarregar sem grama
            int invalidated = streaming.InvalidateRegion(new Bounds(new Vector3(16f, 0f, 32f), new Vector3(32f, 20f, 64f)));
            Assert.Greater(invalidated, 0);

            for (int f = 0; f < 10; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), 40f, 45f, 70f, 16f, 4L * 1024L * 1024L, 0.7f, false);
            }

            Assert.IsFalse(processor.CanGenerateGrass(new Vector3(10f, 0f, 10f), 0.5f), "Cache regional de alphamap deve refletir a estrada pintada dinamicamente.");
            Assert.AreEqual(0, renderer.ResidentInstanceCount, "Chunks repintados como estrada devem recarregar sem grama.");
        }
        finally
        {
            streaming.Reset();
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void VegetationStage0_InvalidateRegion_PaintingEmptyHalfOfPartiallyOccupiedChunkInvalidatesOnlyThatChunk()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            // Configura chunk (0,0) [X:0..32, Z:0..32] com grama APENAS em X em [0..16), deixando X em [16..32) vazio;
            // e chunk (0,1) [X:0..32, Z:32..64] com grama em X em [0..28) (longe da fronteira X=32 dos chunks (1,*)).
            float[,,] alphamaps = new float[32, 32, 2];
            for (int z = 0; z < 32; z++)
            {
                for (int x = 0; x < 32; x++)
                {
                    bool allow = (z < 16) ? (x < 8) : (x < 14);
                    alphamaps[z, x, 0] = allow ? 1f : 0f;
                    alphamaps[z, x, 1] = allow ? 0f : 1f;
                }
            }
            terrainData.SetAlphamaps(0, 0, alphamaps);

            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType blade = new BladeType("BoundsBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            List<BladeType> bladeTypes = new List<BladeType> { blade };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 777
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(processor, layers, bladeTypes, settings);
            Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 32L * 1024L * 1024L));
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 1f);

            for (int f = 0; f < 16; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 32f), 80f, 90f, 120f, 16f, 4L * 1024L * 1024L, 0.7f, false);
            }

            int beforeInstances = renderer.ResidentInstanceCount;
            Assert.AreEqual(2, streaming.ResidentChunkCount, "Dois chunks (0,0) e (0,1) devem estar residentes.");
            Assert.Greater(beforeInstances, 0);

            // Pinta grama na metade VAZIA do chunk (0,0): X em [20..30], Z em [4..12] (fora dos RenderBounds apertados, mas dentro dos PermanentCellBounds!)
            float[,,] newGrassPatch = new float[8, 8, 2];
            for (int z = 0; z < 8; z++)
                for (int x = 0; x < 8; x++)
                {
                    newGrassPatch[z, x, 0] = 1f;
                    newGrassPatch[z, x, 1] = 0f;
                }
            terrainData.SetAlphamaps(8, 0, newGrassPatch);

            int invalidated = streaming.InvalidateRegion(new Bounds(new Vector3(24f, 0f, 8f), new Vector3(8f, 10f, 8f)));
            Assert.AreEqual(1, invalidated, "Apenas o chunk (0,0) cujo PermanentCellBounds intercepta a região pintada deve ser invalidado.");
            Assert.AreEqual(1, streaming.ResidentChunkCount, "O chunk vizinho (0,1) deve permanecer residente sem recarga desnecessária.");

            for (int f = 0; f < 16; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 32f), 80f, 90f, 120f, 16f, 4L * 1024L * 1024L, 0.7f, false);
            }

            Assert.AreEqual(2, streaming.ResidentChunkCount);
            Assert.Greater(renderer.ResidentInstanceCount, beforeInstances, "Chunk (0,0) recarregado deve incluir a grama pintada na área antes vazia.");
        }
        finally
        {
            streaming.Reset();
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void VegetationStage1_InspectorCoversAllSerializedControllerFields()
    {
        HashSet<string> covered = new HashSet<string>(TerrainGrassGeneratorEditor.CoveredSerializedFields);
        HashSet<string> excluded = new HashSet<string>(TerrainGrassGeneratorEditor.ExcludedInternalSerializedFields);

        Assert.AreEqual(
            TerrainGrassGeneratorEditor.CoveredSerializedFields.Length,
            covered.Count,
            "Não deve haver campos duplicados em CoveredSerializedFields."
        );

        System.Reflection.FieldInfo[] fields = typeof(GrassGenerationController).GetFields(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
        );

        List<string> missing = new List<string>();
        foreach (System.Reflection.FieldInfo fi in fields)
        {
            bool isSerialized = fi.IsPublic
                ? !System.Attribute.IsDefined(fi, typeof(System.NonSerializedAttribute))
                : System.Attribute.IsDefined(fi, typeof(SerializeField));

            if (!isSerialized) continue;

            if (!covered.Contains(fi.Name) && !excluded.Contains(fi.Name))
            {
                missing.Add(fi.Name);
            }
        }

        Assert.IsEmpty(
            missing,
            "Todos os campos serializados de GrassGenerationController devem estar cobertos no Inspector ou explicitamente excluídos: " + string.Join(", ", missing)
        );
    }

    [Test]
    public void VegetationStage1_LocalPreview_UsesSameSeedHidesOverlappingChunksAndCleansUp()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            GrassGenerationController controller = AddLegacyController(terrainGo);
            controller.GrassLayersList.Clear();
            controller.GrassLayersList.Add(new GrassLayerConfig(0, true));
            controller.GrassLayersList.Add(new GrassLayerConfig(1, false));
            controller.BladeTypesList.Clear();
            controller.BladeTypesList.Add(new BladeType("PreviewBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }));

            // Gera campo completo convencional (ChunkMeshes) primeiro
            controller.GenerateGrass();
            Assert.Greater(controller.ActiveChunks.Count, 0, "Campo completo deve gerar ao menos um chunk.");

            // Garante que todos os chunks estão inicialmente visíveis
            foreach (GrassChunk ch in controller.ActiveChunks)
            {
                if (ch.ChunkRenderer != null) ch.ChunkRenderer.enabled = true;
            }

            // Gera prévia local de 24×24 m sobre o centro da área com grama (X=16, Z=16)
            bool ok = controller.BuildLocalPreview(new Vector3(16f, 0f, 16f), 24f);
            Assert.IsTrue(ok, "Prévia local deve ser construída com sucesso.");
            Assert.IsTrue(controller.HasLocalPreview);
            Assert.Greater(controller.LocalPreviewBladeCount, 0);

            Transform previewTransform = terrainGo.transform.Find(GrassGenerationController.GrassPreviewContainerName);
            Assert.IsNotNull(previewTransform);
            Assert.AreNotEqual(0, (int)(previewTransform.gameObject.hideFlags & HideFlags.DontSave), "Prévia local nunca deve ser marcada para gravação na cena.");

            // Verifica se ao menos um chunk sobreposto foi ocultado para evitar desenho duplicado
            bool anyHidden = false;
            foreach (GrassChunk ch in controller.ActiveChunks)
            {
                if (ch.ChunkRenderer != null && !ch.ChunkRenderer.enabled)
                {
                    anyHidden = true;
                    break;
                }
            }
            Assert.IsTrue(anyHidden, "Chunks do campo completo sobrepostos à prévia local devem ser ocultados durante a prévia.");

            // Limpeza da prévia deve restaurar visibilidade dos chunks e destruir o container temporário
            controller.ClearLocalPreview();
            Assert.IsFalse(controller.HasLocalPreview);
            Assert.IsNull(terrainGo.transform.Find(GrassGenerationController.GrassPreviewContainerName));

            foreach (GrassChunk ch in controller.ActiveChunks)
            {
                if (ch.ChunkRenderer != null)
                {
                    Assert.IsTrue(ch.ChunkRenderer.enabled, "Limpar a prévia local deve restaurar a visibilidade dos chunks do campo completo.");
                }
            }
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void VegetationStage1_LiveColorChange_DoesNotInvalidateGenerationHash()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            GrassGenerationController controller = terrainGo.AddComponent<GrassGenerationController>();
            controller.GrassLayersList.Clear();
            controller.GrassLayersList.Add(new GrassLayerConfig(0, true));
            controller.BladeTypesList.Clear();
            BladeType sp = new BladeType("LiveBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            controller.BladeTypesList.Add(sp);

            controller.GenerateGrass();
            Assert.IsTrue(controller.IsFieldUpToDate, "Logo após gerar, o campo deve constar como Atualizado.");

            // Alteração puramente visual (paleta / preset de cor) não altera hash estrutural de geração
            sp.Appearance.ApplyPreset(GrassAppearancePreset.Autumn);
            controller.RebuildPaletteLut();
            controller.SyncShaderProperties();
            Assert.IsTrue(controller.IsFieldUpToDate, "Mudanças de cor/paleta ao vivo não devem marcar o campo como Desatualizado.");

            // Alteração estrutural (seed) deve marcar imediatamente como Desatualizado
            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(controller);
            so.FindProperty("_randomSeed").intValue = 9999;
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.IsFalse(controller.IsFieldUpToDate, "Alteração de seed estrutural deve marcar o campo como Desatualizado.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void VegetationStage2_PaletteLut_SamplesExactRowCentersWithoutCrossSpeciesBleeding()
    {
        BladeType spRed = new BladeType("RedSpecies", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        BladeType spGreen = new BladeType("GreenSpecies", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        BladeType spBlue = new BladeType("BlueSpecies", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });

        Gradient gRed = new Gradient();
        gRed.SetKeys(new[] { new GradientColorKey(Color.red, 0f), new GradientColorKey(Color.red, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        spRed.Appearance.HeightGradient = gRed;

        Gradient gGreen = new Gradient();
        gGreen.SetKeys(new[] { new GradientColorKey(Color.green, 0f), new GradientColorKey(Color.green, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        spGreen.Appearance.HeightGradient = gGreen;

        Gradient gBlue = new Gradient();
        gBlue.SetKeys(new[] { new GradientColorKey(Color.blue, 0f), new GradientColorKey(Color.blue, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        spBlue.Appearance.HeightGradient = gBlue;

        Texture2D lut = null;
        Vector4[] colorParams = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
        Vector4[] varParams = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];

        try
        {
            GrassPaletteLutBuilder.BuildOrUpdateLut(new List<BladeType> { spRed, spGreen, spBlue }, ref lut, colorParams, varParams);

            Assert.IsNotNull(lut);
            Assert.AreEqual(256, lut.width);
            Assert.AreEqual(3, lut.height);

            // Verifica que cada linha contém exatamente a cor da espécie correspondente (sem vazamento)
            // e que a coordenada vertical usada na GPU v = (row + 0.5)/height mapeia para o texel inteiro exato (v * height - 0.5 == row)
            Color[] expected = { Color.red, Color.green, Color.blue };
            for (int row = 0; row < 3; row++)
            {
                float gpuV = (row + 0.5f) / lut.height;
                float gpuTexelY = gpuV * lut.height - 0.5f;
                Assert.AreEqual(row, gpuTexelY, 1e-5f, "Coordenada V da GPU deve cair no centro exato da linha (peso zero das linhas adjacentes).");

                Color cStart = lut.GetPixel(0, row);
                Color cMid = lut.GetPixel(128, row);
                Color cEnd = lut.GetPixel(255, row);

                Assert.AreEqual(expected[row].r, cStart.r, 0.01f);
                Assert.AreEqual(expected[row].g, cStart.g, 0.01f);
                Assert.AreEqual(expected[row].b, cStart.b, 0.01f);
                Assert.AreEqual(expected[row].r, cMid.r, 0.01f);
                Assert.AreEqual(expected[row].g, cMid.g, 0.01f);
                Assert.AreEqual(expected[row].b, cMid.b, 0.01f);
                Assert.AreEqual(expected[row].r, cEnd.r, 0.01f);
                Assert.AreEqual(expected[row].g, cEnd.g, 0.01f);
                Assert.AreEqual(expected[row].b, cEnd.b, 0.01f);
            }
        }
        finally
        {
            if (lut != null) Object.DestroyImmediate(lut);
        }
    }

    [Test]
    public void VegetationStage3_ClumpDistribution_MatchesTargetDensityWithin5PercentAndReducesRecords()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(100f, 10f, 100f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            // Terreno 100×100 m 100% autorizado para grama (10.000 m²)
            float[,,] fullGrass = new float[32, 32, 2];
            for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++)
                    fullGrass[z, x, 0] = 1f;
            terrainData.SetAlphamaps(0, 0, fullGrass);

            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            BladeType sp5 = new BladeType("Clump5", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            sp5.ClumpSettings.BladesPerClump = 5;
            sp5.ClumpSettings.ClumpRadius = 0.22f;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 25,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.8f,
                MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true,
                Seed = 2026
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(
                processor,
                new List<GrassLayerConfig> { new GrassLayerConfig(0, true) },
                new List<BladeType> { sp5 },
                settings
            );

            List<GrassBladeSample> forward = new List<GrassBladeSample>();
            sampler.SampleCellRange(0, 100, 0, 100, forward, out _);

            // 10.000 m² × 12 folhas/m² = 120.000 folhas esperadas; com 5 folhas/tufo = ~24.000 registros de tufo
            long totalBlades = 0;
            for (int i = 0; i < forward.Count; i++) totalBlades += forward[i].ClumpBladeCount;

            Assert.That(totalBlades, Is.InRange(114000L, 126000L), $"Densidade em folhas/m² deve ficar dentro de ±5% de 120.000 (obtido: {totalBlades}).");
            Assert.That(forward.Count, Is.InRange(22800, 25200), $"Número de registros de instância deve cair ~5× (~24.000, obtido: {forward.Count}).");

            // Verifica determinismo em chunks de tamanho diferente e ordem inversa
            List<GrassBladeSample> reverseA = new List<GrassBladeSample>();
            List<GrassBladeSample> reverseB = new List<GrassBladeSample>();
            sampler.SampleCellRange(50, 100, 0, 100, reverseB, out _);
            sampler.SampleCellRange(0, 50, 0, 100, reverseA, out _);
            Assert.AreEqual(forward.Count, reverseA.Count + reverseB.Count, "Particionamento em chunks não pode alterar a contagem determinística de tufos.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void VegetationStage4_Compact16ByteInstance_SizeOffsetsAndHalfStepQuantizationAccuracy()
    {
        Assert.AreEqual(16, System.Runtime.InteropServices.Marshal.SizeOf<GrassCompactInstanceData>(), "GrassCompactInstanceData deve ter exatamente 16 bytes.");
        Assert.AreEqual(32, System.Runtime.InteropServices.Marshal.SizeOf<GrassChunkQuantizationTransform>(), "GrassChunkQuantizationTransform deve ter exatamente 32 bytes.");

        // Caso 1: terreno deslocado com extensão 3D real
        Vector3 terrainOrigin = new Vector3(-250f, 12.5f, 400f);
        Bounds chunkBounds = new Bounds(terrainOrigin + new Vector3(16f, 25f, 48f), new Vector3(32f, 50f, 32f));
        GrassChunkQuantizationTransform tx = GrassChunkQuantizationTransform.FromWorldBounds(chunkBounds, terrainOrigin, 0.8f, 1.3f);

        GrassBladeSample sample = new GrassBladeSample
        {
            RootWorldPosition = terrainOrigin + new Vector3(11.3456f, 19.8765f, 39.1234f),
            TerrainNormal = new Vector3(0.25f, 0.92f, -0.3f).normalized,
            YawRadians = 2.41f,
            Scale = 1.07f,
            BladeRandom01 = 0.63f,
            BladeTypeIndex = 3
        };

        GrassCompactInstanceData packed = GrassCompactInstanceData.Pack(sample, terrainOrigin, tx, 0.7f);
        GrassCompactInstanceData.Unpack(
            packed,
            terrainOrigin,
            tx,
            out Vector3 decodedPos,
            out float decodedYaw,
            out float decodedScale,
            out float decodedVar,
            out int decodedProfile,
            out float decodedNormalBlend,
            out Vector3 decodedNormal
        );

        // Erro máximo teórico = meio passo de quantização (extent / 65535 * 0.5) + folga de float
        Assert.AreEqual(sample.RootWorldPosition.x, decodedPos.x, 0.5f * (32f / 65535f) + 1e-4f);
        Assert.AreEqual(sample.RootWorldPosition.y, decodedPos.y, 0.5f * (50f / 65535f) + 1e-4f);
        Assert.AreEqual(sample.RootWorldPosition.z, decodedPos.z, 0.5f * (32f / 65535f) + 1e-4f);
        Assert.AreEqual(sample.YawRadians, decodedYaw, 0.002f);
        Assert.AreEqual(sample.Scale, decodedScale, 0.004f);
        Assert.AreEqual(sample.BladeRandom01, decodedVar, 0.005f);
        Assert.AreEqual(3, decodedProfile);
        Assert.AreEqual(0.7f, decodedNormalBlend, 0.005f);
        Assert.Greater(Vector3.Dot(sample.TerrainNormal, decodedNormal), 0.9999f);

        // Caso 2: extensão vertical zero (terreno perfeitamente plano) não deve gerar NaN/Infinity
        Bounds flatBounds = new Bounds(terrainOrigin + new Vector3(16f, 0f, 16f), new Vector3(32f, 0f, 32f));
        GrassChunkQuantizationTransform flatTx = GrassChunkQuantizationTransform.FromWorldBounds(flatBounds, terrainOrigin, 1f, 1f);
        GrassBladeSample flatSample = sample;
        flatSample.RootWorldPosition = terrainOrigin + new Vector3(10f, 0f, 20f);
        flatSample.Scale = 1f;
        GrassCompactInstanceData flatPacked = GrassCompactInstanceData.Pack(flatSample, terrainOrigin, flatTx, 0.5f);
        GrassCompactInstanceData.Unpack(flatPacked, terrainOrigin, flatTx, out Vector3 flatPos, out _, out float flatScale, out _, out _, out _, out _);
        Assert.IsFalse(float.IsNaN(flatPos.y) || float.IsInfinity(flatPos.y));
        Assert.AreEqual(flatSample.RootWorldPosition.y, flatPos.y, 1e-3f);
        Assert.AreEqual(1f, flatScale, 1e-3f);

        // Caso 3: GrassIndirectRenderer em modo Compact16Bytes com múltiplos chunks no mesmo bloco
        if (GrassIndirectRenderer.IsPlatformSupported())
        {
            BladeType blade = new BladeType("CompactBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            GrassIndirectRenderer renderer = new GrassIndirectRenderer();
            try
            {
                GrassInstanceLayoutInfo layout = GrassInstanceLayoutInfo.Create(GrassInstanceFormat.Compact16Bytes, requiresPerInstanceBakedColor: false);
                Assert.IsTrue(layout.IsCompact16);
                Assert.AreEqual(16, layout.StrideBytes);

                Assert.IsTrue(renderer.Initialize(
                    blade,
                    null,
                    maxPoolBudgetBytes: 16L * 1024L * 1024L,
                    blockCapacityInstances: 4096,
                    requestedFormat: GrassInstanceFormat.Compact16Bytes,
                    requiresPerInstanceBakedColor: false));
                Assert.AreEqual(16, renderer.ActiveLayout.StrideBytes);

                List<GrassBladeSample> batch = CreateDummySamples(200);
                Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch, new Bounds(Vector3.zero, new Vector3(32f, 4f, 32f)), Vector3.zero, 0.7f, false, out var h0));
                Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch, new Bounds(new Vector3(32f, 0f, 0f), new Vector3(32f, 4f, 32f)), Vector3.zero, 0.7f, false, out var h1));

                GrassCullingStats stats = default;
                renderer.RenderVisibleChunks(null, false, 95f, false, 2f, new Bounds(Vector3.zero, Vector3.one * 200f), ref stats);
                Assert.AreEqual(400, renderer.LastDrawnInstanceCount);
                Assert.Greater(renderer.TotalChunkTransformTableBytes, 0);

                renderer.ReleaseChunk(ref h0);
                renderer.ReleaseChunk(ref h1);
                Assert.AreEqual(0, renderer.ResidentInstanceCount);
            }
            finally
            {
                renderer.Dispose();
            }
        }
    }

    [Test]
    public void VegetationStage5_LodNestedSubsetsAndGeometryTiers_ReduceTrianglesAndPreserveStability()
    {
        // 1. Verifica subconjuntos aninhados (prefixo) por LodPriority01
        List<GrassBladeSample> samples = new List<GrassBladeSample>(100);
        for (int i = 0; i < 100; i++)
        {
            samples.Add(new GrassBladeSample
            {
                RootWorldPosition = new Vector3(i, 0f, 0f),
                SourceCellX = i,
                SourceCellZ = 0,
                LodPriority01 = ((i * 37) % 100) / 100f,
                ClumpBladeCount = 5
            });
        }

        GrassDistributionSampler.SortSamplesByLodPriority(samples);
        GrassLodSettings lod = new GrassLodSettings();

        int countBand0 = Mathf.CeilToInt(samples.Count * lod.GetBand(0).DensityFraction); // 100%
        int countBand1 = Mathf.CeilToInt(samples.Count * lod.GetBand(1).DensityFraction); // 60%
        int countBand2 = Mathf.CeilToInt(samples.Count * lod.GetBand(2).DensityFraction); // 30%
        int countBand3 = Mathf.CeilToInt(samples.Count * lod.GetBand(3).DensityFraction); // 15%
        int countBand4 = Mathf.CeilToInt(samples.Count * lod.GetBand(4).DensityFraction); // 5%

        Assert.Greater(countBand0, countBand1);
        Assert.Greater(countBand1, countBand2);
        Assert.Greater(countBand2, countBand3);
        Assert.Greater(countBand3, countBand4);

        // Todo elemento mantido numa faixa distante deve estar no prefixo exato da faixa mais próxima
        for (int i = 0; i < countBand4; i++)
        {
            Assert.LessOrEqual(samples[i].LodPriority01, samples[countBand3 - 1].LodPriority01);
        }

        // 2. Verifica geometria por tier (5, 3 e 1 triângulo por folha × 5 folhas por tufo)
        BladeType blade = new BladeType(
            "LodBlade",
            new Vector2(0.06f, 0.8f),
            1f,
            new List<BladeSegment>
            {
                new BladeSegment(0.04f, 0.35f),
                new BladeSegment(0.02f, 0.35f)
            });
        blade.ClumpSettings.ClumpRadius = 0.22f;
        Mesh tier0 = GrassMeshBuilder.BuildSharedLodReferenceMesh(blade, geometryTier: 0, clumpBladeCount: 5, variantSeed: 1);
        Mesh tier1 = GrassMeshBuilder.BuildSharedLodReferenceMesh(blade, geometryTier: 1, clumpBladeCount: 5, variantSeed: 1);
        Mesh tier2 = GrassMeshBuilder.BuildSharedLodReferenceMesh(blade, geometryTier: 2, clumpBladeCount: 5, variantSeed: 1);

        try
        {
            Assert.AreEqual(5 * 5, tier0.triangles.Length / 3, "Tier 0 deve gerar 5 triângulos por folha × 5 folhas = 25 triângulos.");
            Assert.AreEqual(3 * 5, tier1.triangles.Length / 3, "Tier 1 deve gerar 3 triângulos por folha × 5 folhas = 15 triângulos.");
            Assert.AreEqual(1 * 5, tier2.triangles.Length / 3, "Tier 2 deve gerar 1 triângulo por folha × 5 folhas = 5 triângulos.");
        }
        finally
        {
            Object.DestroyImmediate(tier0);
            Object.DestroyImmediate(tier1);
            Object.DestroyImmediate(tier2);
        }

        // 3. Verifica histerese de troca de faixa (evita cintilação em fronteira de 20 m com histerese de 4 m)
        int bandAt19 = lod.EvaluateBandIndex(19f, previousBandIndex: -1);
        Assert.AreEqual(0, bandAt19);
        Assert.AreEqual(0, lod.EvaluateBandIndex(22f, previousBandIndex: 0), "Dentro da margem de histerese (+4 m), deve permanecer na faixa 0.");
        Assert.AreEqual(1, lod.EvaluateBandIndex(25f, previousBandIndex: 0), "Além da margem de histerese (> 24 m), deve migrar para faixa 1.");
        Assert.AreEqual(1, lod.EvaluateBandIndex(18f, previousBandIndex: 1), "Ao voltar dentro da histerese (-4 m), deve permanecer na faixa 1.");
        Assert.AreEqual(0, lod.EvaluateBandIndex(15f, previousBandIndex: 1), "Ao cruzar abaixo da histerese (< 16 m), deve retornar à faixa 0.");

        // 4. Verifica liberação de blocos finais vazios (TrimTrailingEmptyBlocks)
        if (GrassIndirectRenderer.IsPlatformSupported())
        {
            GrassIndirectRenderer renderer = new GrassIndirectRenderer();
            try
            {
                Assert.IsTrue(renderer.Initialize(blade, null, maxPoolBudgetBytes: 32L * 1024L * 1024L, blockCapacityInstances: 4096));
                List<GrassBladeSample> batch3000 = CreateDummySamples(3000);
                Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch3000, new Bounds(Vector3.zero, Vector3.one), Vector3.zero, 0.7f, false, out var h0));
                Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch3000, new Bounds(Vector3.right * 10f, Vector3.one), Vector3.zero, 0.7f, false, out var h1));
                Assert.AreEqual(2, renderer.BlockCount);

                long bytesBeforeTrim = renderer.TotalAllocatedInstanceBufferBytes;
                renderer.ReleaseChunk(ref h1);
                int trimmed = renderer.TrimTrailingEmptyBlocks(maxRetainedEmptyBlocks: 0);
                Assert.AreEqual(1, trimmed, "Bloco final vazio deve ser desalocado por TrimTrailingEmptyBlocks.");
                Assert.AreEqual(1, renderer.BlockCount);
                Assert.Less(renderer.TotalAllocatedInstanceBufferBytes, bytesBeforeTrim);

                renderer.ReleaseChunk(ref h0);
            }
            finally
            {
                renderer.Dispose();
            }
        }
    }

    [Test]
    public void VegetationStage2_Shaders_CompileWithoutErrors()
    {
        Shader graphShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GrassShaderGraph.shadergraph");
        Assert.IsNotNull(graphShader, "GrassShaderGraph.shadergraph deve estar presente e carregável como Shader.");
        Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(graphShader), "GrassShaderGraph.shadergraph não deve conter erros de compilação.");

        Shader indirectShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GrassIndirectURP.shader");
        Assert.IsNotNull(indirectShader, "GrassIndirectURP.shader deve estar presente e carregável como Shader.");
        Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(indirectShader), "GrassIndirectURP.shader não deve conter erros de compilação.");
    }

    [Test]
    public void VegetationStage3_MultiSpeciesIndirect_GeneratesIndependentMeshesExactBladesAndDistinctCommands()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        List<BladeSegment> twoSegs = new List<BladeSegment>
        {
            new BladeSegment(0.04f, 0.35f),
            new BladeSegment(0.02f, 0.35f)
        };

        BladeType shortGrass = new BladeType("Rasteira", new Vector2(0.04f, 0.15f), 1f, twoSegs);
        shortGrass.ClumpSettings.BladesPerClump = 8;

        BladeType mediumGrass = new BladeType("Comum", new Vector2(0.06f, 0.50f), 1f, twoSegs);
        mediumGrass.ClumpSettings.BladesPerClump = 5;

        BladeType tallGrass = new BladeType("Alta", new Vector2(0.08f, 1.20f), 1f, twoSegs);
        tallGrass.ClumpSettings.BladesPerClump = 3;

        List<BladeType> species = new List<BladeType> { shortGrass, mediumGrass, tallGrass };
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();

        try
        {
            Assert.IsTrue(renderer.Initialize(
                species,
                null,
                maxPoolBudgetBytes: 32L * 1024L * 1024L,
                blockCapacityInstances: 4096,
                requestedFormat: GrassInstanceFormat.Compact16Bytes,
                requiresPerInstanceBakedColor: false,
                distributionMode: GrassDistributionMode.Clumps));

            Assert.AreEqual(3, renderer.SpeciesCount);

            // Verifica geometrias e alturas independentes por espécie em todos os 3 níveis geométricos
            Assert.AreEqual(8 * 5, renderer.GetLodReferenceMesh(0, 0).triangles.Length / 3);
            Assert.AreEqual(5 * 5, renderer.GetLodReferenceMesh(1, 0).triangles.Length / 3);
            Assert.AreEqual(3 * 5, renderer.GetLodReferenceMesh(2, 0).triangles.Length / 3);

            Assert.AreEqual(8 * 3, renderer.GetLodReferenceMesh(0, 1).triangles.Length / 3);
            Assert.AreEqual(5 * 3, renderer.GetLodReferenceMesh(1, 1).triangles.Length / 3);
            Assert.AreEqual(3 * 3, renderer.GetLodReferenceMesh(2, 1).triangles.Length / 3);

            Assert.AreEqual(8 * 1, renderer.GetLodReferenceMesh(0, 2).triangles.Length / 3);
            Assert.AreEqual(5 * 1, renderer.GetLodReferenceMesh(1, 2).triangles.Length / 3);
            Assert.AreEqual(3 * 1, renderer.GetLodReferenceMesh(2, 2).triangles.Length / 3);

            Assert.Less(renderer.GetLodReferenceMesh(0, 0).bounds.size.y, renderer.GetLodReferenceMesh(1, 0).bounds.size.y);
            Assert.Less(renderer.GetLodReferenceMesh(1, 0).bounds.size.y, renderer.GetLodReferenceMesh(2, 0).bounds.size.y);

            // Mistura fora de ordem: 10 tufos da espécie 0 (80 folhas), 20 da espécie 1 (100 folhas), 30 da espécie 2 (90 folhas) = 270 folhas
            List<GrassBladeSample> mixed = new List<GrassBladeSample>(60);
            for (int i = 0; i < 30; i++)
                mixed.Add(new GrassBladeSample { RootWorldPosition = new Vector3(i * 0.2f, 0f, 0f), TerrainNormal = Vector3.up, Scale = 1f, BladeTypeIndex = 2, ClumpBladeCount = 3, LodPriority01 = i / 30f });
            for (int i = 0; i < 10; i++)
                mixed.Add(new GrassBladeSample { RootWorldPosition = new Vector3(i * 0.2f, 0f, 2f), TerrainNormal = Vector3.up, Scale = 1f, BladeTypeIndex = 0, ClumpBladeCount = 8, LodPriority01 = i / 10f });
            for (int i = 0; i < 20; i++)
                mixed.Add(new GrassBladeSample { RootWorldPosition = new Vector3(i * 0.2f, 0f, 4f), TerrainNormal = Vector3.up, Scale = 1f, BladeTypeIndex = 1, ClumpBladeCount = 5, LodPriority01 = i / 20f });

            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(mixed, new Bounds(Vector3.zero, new Vector3(32f, 4f, 32f)), Vector3.zero, 0.7f, false, out var handle));
            Assert.AreEqual(60, renderer.ResidentInstanceCount);
            Assert.AreEqual(270, renderer.ResidentBladesCount, "Contagem residente de folhas deve somar 10×8 + 20×5 + 30×3 = 270.");

            GrassCullingStats stats = default;
            renderer.RenderVisibleChunks(null, false, 95f, false, 2f, new Bounds(Vector3.zero, Vector3.one * 200f), ref stats);

            Assert.AreEqual(3, renderer.LastDrawCallCount, "Cada espécie presente deve emitir sua própria chamada indireta com sua mesh independente.");
            Assert.AreEqual(60, renderer.LastDrawnInstanceCount);
            Assert.AreEqual(270, renderer.LastDrawnBladesCount);
            Assert.AreEqual(10L * 40L + 20L * 25L + 30L * 15L, renderer.LastEstimatedDrawnTriangles);

            GraphicsBuffer.IndirectDrawIndexedArgs[] cmds = new GraphicsBuffer.IndirectDrawIndexedArgs[8];
            int cmdCount = renderer.CopyLastBlockCommands(0, cmds);
            Assert.AreEqual(3, cmdCount);
            Assert.AreEqual(8u * 5u * 3u, cmds[0].indexCountPerInstance);
            Assert.AreEqual(10u, cmds[0].instanceCount);
            Assert.AreEqual(5u * 5u * 3u, cmds[1].indexCountPerInstance);
            Assert.AreEqual(20u, cmds[1].instanceCount);
            Assert.AreEqual(3u * 5u * 3u, cmds[2].indexCountPerInstance);
            Assert.AreEqual(30u, cmds[2].instanceCount);

            renderer.ReleaseChunk(ref handle);
            Assert.AreEqual(0, renderer.ResidentInstanceCount);
            Assert.AreEqual(0, renderer.ResidentBladesCount);
        }
        finally
        {
            renderer.Dispose();
        }
    }

    [Test]
    public void VegetationStage4_Compact16ByteMultiCommand_TransformsMatchEveryCommandOffsetAndGpuRender()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.25f, 0.5f) };
        BladeType sp0 = new BladeType("SpLeftCenter", new Vector2(0.8f, 1.5f), 1f, segs);
        BladeType sp1 = new BladeType("SpRight", new Vector2(0.8f, 1.5f), 1f, segs);

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GameObject camGo = new GameObject("GpuCompactVerifyCam");
        RenderTexture rt = null;
        Texture2D readback = null;

        try
        {
            Assert.IsTrue(renderer.Initialize(
                new[] { sp0, sp1 },
                null,
                maxPoolBudgetBytes: 16L * 1024L * 1024L,
                blockCapacityInstances: 4096,
                requestedFormat: GrassInstanceFormat.Compact16Bytes,
                requiresPerInstanceBakedColor: false,
                distributionMode: GrassDistributionMode.LegacyIndividual));

            // 3 chunks no MESMO bloco GPU em posições mundiais completamente separadas:
            // Chunk A (X = -10, espécie 0 -> cmd 0, startCommand 0)
            // Chunk B (X =   0, espécie 0 -> cmd 1, 2º comando da mesma chamada RenderMeshIndirect)
            // Chunk C (X = +10, espécie 1 -> cmd 2, startCommand = 2 > 0)
            List<GrassBladeSample> batchA = new List<GrassBladeSample>();
            List<GrassBladeSample> batchB = new List<GrassBladeSample>();
            List<GrassBladeSample> batchC = new List<GrassBladeSample>();
            for (int ix = -2; ix <= 2; ix++)
            {
                for (int iz = -2; iz <= 2; iz++)
                {
                    batchA.Add(new GrassBladeSample { RootWorldPosition = new Vector3(-10f + ix * 0.4f, 0f, iz * 0.4f), TerrainNormal = Vector3.up, Scale = 1f, BladeTypeIndex = 0, ClumpBladeCount = 1, YawRadians = 0f });
                    batchB.Add(new GrassBladeSample { RootWorldPosition = new Vector3(0f + ix * 0.4f, 0f, iz * 0.4f), TerrainNormal = Vector3.up, Scale = 1f, BladeTypeIndex = 0, ClumpBladeCount = 1, YawRadians = 0f });
                    batchC.Add(new GrassBladeSample { RootWorldPosition = new Vector3(10f + ix * 0.4f, 0f, iz * 0.4f), TerrainNormal = Vector3.up, Scale = 1f, BladeTypeIndex = 1, ClumpBladeCount = 1, YawRadians = 0f });
                }
            }

            Bounds boundsA = new Bounds(new Vector3(-10f, 1f, 0f), new Vector3(4f, 4f, 4f));
            Bounds boundsB = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(4f, 4f, 4f));
            Bounds boundsC = new Bounds(new Vector3(10f, 1f, 0f), new Vector3(4f, 4f, 4f));

            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batchA, boundsA, Vector3.zero, 0.7f, false, out var hA));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batchB, boundsB, Vector3.zero, 0.7f, false, out var hB));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batchC, boundsC, Vector3.zero, 0.7f, false, out var hC));
            Assert.AreEqual(1, renderer.BlockCount);

            // Configura câmera ortográfica olhando para os 3 chunks (esquerda = -10, centro = 0, direita = +10)
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 8f;
            cam.aspect = 2f; // largura mundial = 32 m (X em [-16, +16])
            cam.transform.position = new Vector3(0f, 0.75f, -15f);
            cam.transform.rotation = Quaternion.identity;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;

            rt = new RenderTexture(128, 64, 16, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;

            // Configura material para renderizar cor viva constante (modo debug FadeFactor ou fallback branco, sem vento/fade)
            renderer.IndirectMaterial.SetFloat("_DistanceFadeEnabled", 0f);
            renderer.IndirectMaterial.SetFloat("_WindStrength", 0f);
            renderer.IndirectMaterial.SetFloat("_ColorSourceMode", 0f);
            renderer.IndirectMaterial.SetFloat("_HasTerrainColorMap", 0f);
            renderer.IndirectMaterial.SetFloat("_MeshHasBakedTerrainColor", 0f);
            renderer.IndirectMaterial.SetColor("_FallbackGrassColor", Color.white);
            renderer.IndirectMaterial.SetFloat("_DebugVisualizationMode", 1f); // TerrainColor -> branco sólido independente da luz

            GrassCullingStats stats = default;
            renderer.RenderVisibleChunks(cam, false, 95f, false, 2f, new Bounds(Vector3.zero, Vector3.one * 100f), ref stats);

            // Valida correspondência 1:1 entre CommandStaging[i] e TransformStaging[i] em múltiplos comandos e offsets > 0
            GraphicsBuffer.IndirectDrawIndexedArgs[] cmds = new GraphicsBuffer.IndirectDrawIndexedArgs[8];
            GrassChunkQuantizationTransform[] xfs = new GrassChunkQuantizationTransform[8];
            int count = renderer.CopyLastBlockCommands(0, cmds);
            int xfCount = renderer.CopyLastBlockTransforms(0, xfs);
            Assert.AreEqual(3, count);
            Assert.AreEqual(3, xfCount);
            Assert.AreEqual(boundsA.min.x, xfs[0].OriginAndScaleMin.x, 1e-4f, "Transform do comando 0 deve corresponder ao Chunk A (X=-10).");
            Assert.AreEqual(boundsB.min.x, xfs[1].OriginAndScaleMin.x, 1e-4f, "Transform do comando 1 deve corresponder ao Chunk B (X=0).");
            Assert.AreEqual(boundsC.min.x, xfs[2].OriginAndScaleMin.x, 1e-4f, "Transform do comando 2 (startCommand=2) deve corresponder ao Chunk C (X=+10).");

            // Renderiza na GPU real (quando dispositivo gráfico não for Null) e confirma os 3 clusters nas regiões esquerda/centro/direita
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                readback = new Texture2D(128, 64, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, 128, 64), 0, 0);
                readback.Apply();
                RenderTexture.active = prev;

                int totalLit = CountLitPixels(readback, 0, 128, 0, 64, out int minX, out int maxX, out int minY, out int maxY);
                bool hitLeft = HasLitPixelInRect(readback, 8, 40, 16, 48);     // X ~ -10 (u ~ 0.1875 -> px ~ 24)
                bool hitCenter = HasLitPixelInRect(readback, 48, 80, 16, 48);  // X ~   0 (u ~ 0.5000 -> px ~ 64)
                bool hitRight = HasLitPixelInRect(readback, 88, 120, 16, 48);  // X ~ +10 (u ~ 0.8125 -> px ~ 104)

                string diag = $"[API={SystemInfo.graphicsDeviceType}, totalLit16={totalLit}, litBBox=({minX}..{maxX}, {minY}..{maxY}), L={hitLeft}, C={hitCenter}, R={hitRight}]";
                Assert.IsTrue(hitLeft, "GPU deve reconstruir e renderizar o Chunk A compactado em X=-10 (cmdId=0). " + diag);
                Assert.IsTrue(hitCenter, "GPU deve reconstruir e renderizar o Chunk B compactado em X=0 (cmdId=1). " + diag);
                Assert.IsTrue(hitRight, "GPU deve reconstruir e renderizar o Chunk C compactado em X=+10 (cmdId=2 com startCommand=2). " + diag);
            }

            renderer.ReleaseChunk(ref hA);
            renderer.ReleaseChunk(ref hB);
            renderer.ReleaseChunk(ref hC);
        }
        finally
        {
            renderer.Dispose();
            if (camGo != null) Object.DestroyImmediate(camGo);
            if (rt != null) Object.DestroyImmediate(rt);
            if (readback != null) Object.DestroyImmediate(readback);
        }
    }

    [Test]
    public void VegetationStage5_RenderVisibleChunks_ZeroSteadyStateHeapAllocations()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };
        BladeType sp0 = new BladeType("ZeroAlloc0", new Vector2(0.06f, 0.8f), 1f, segs);
        BladeType sp1 = new BladeType("ZeroAlloc1", new Vector2(0.06f, 1.0f), 1f, segs);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassLodSettings lod = new GrassLodSettings();

        try
        {
            Assert.IsTrue(renderer.Initialize(
                new[] { sp0, sp1 },
                null,
                maxPoolBudgetBytes: 16L * 1024L * 1024L,
                blockCapacityInstances: 4096,
                requestedFormat: GrassInstanceFormat.Compact16Bytes,
                distributionMode: GrassDistributionMode.Clumps));

            List<GrassBladeSample> batch = CreateDummySamples(40);
            for (int i = 20; i < 40; i++)
            {
                GrassBladeSample s = batch[i];
                s.BladeTypeIndex = 1;
                batch[i] = s;
            }

            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch, new Bounds(Vector3.zero, new Vector3(16f, 4f, 16f)), Vector3.zero, 0.7f, false, out var h0));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch, new Bounds(new Vector3(45f, 0f, 0f), new Vector3(16f, 4f, 16f)), Vector3.zero, 0.7f, false, out var h1));

            GrassCullingStats stats = default;
            Bounds renderBounds = new Bounds(Vector3.zero, Vector3.one * 200f);

            // Warm-up (garante JIT e buffers internos prontos)
            renderer.RenderVisibleChunks(null, false, 95f, false, 2f, renderBounds, ref stats, lod, true);
            renderer.RenderVisibleChunks(null, false, 95f, false, 2f, renderBounds, ref stats, lod, true);

            long beforeBytes = System.GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 20; f++)
            {
                renderer.RenderVisibleChunks(null, false, 95f, false, 2f, renderBounds, ref stats, lod, true);
            }
            long allocatedBytes = System.GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

            Assert.AreEqual(0L, allocatedBytes, $"RenderVisibleChunks não deve gerar alocações de heap por frame (alocou {allocatedBytes} B em 20 frames).");

            renderer.ReleaseChunk(ref h0);
            renderer.ReleaseChunk(ref h1);
        }
        finally
        {
            renderer.Dispose();
        }
    }

    [Test]
    public void VegetationStage5_LodTransitionUnderTightMemory_PreservesResidentChunkWithoutHole()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType blade = new BladeType("LodSwapBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 5150
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(processor, layers, new List<BladeType> { blade }, settings);
            const long budgetBytes = 4L * 1024L * 1024L;
            Assert.IsTrue(renderer.Initialize(
                new[] { blade },
                null,
                maxPoolBudgetBytes: budgetBytes,
                blockCapacityInstances: 8192,
                requestedFormat: GrassInstanceFormat.Compact16Bytes));
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 1f);

            GrassLodSettings lod = new GrassLodSettings();

            // 1. Câmera a ~50 m de distância do chunk (0,0) -> carrega em faixa distante (LOD Band 2 = 30%)
            for (int f = 0; f < 10; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, -50f), 95f, 110f, 140f, 16f, 4L * 1024L * 1024L, 0.7f, false, lod);
            }

            int distantResidentChunks = streaming.ResidentChunkCount;
            int distantInstances = renderer.ResidentInstanceCount;
            Assert.Greater(distantResidentChunks, 0);
            Assert.Greater(distantInstances, 0);

            // 2. Satura completamente o orçamento global antes da transição para Band 0 (100%)
            renderer.ExternalOverheadBytes = budgetBytes;

            // Câmera aproxima para 5 m (pede upgrade para Band 0 = 100%) com upload fatiado
            for (int f = 0; f < 6; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), 95f, 110f, 140f, 16f, 4096L, 0.7f, false, lod);
                Assert.GreaterOrEqual(streaming.ResidentChunkCount, distantResidentChunks, "Transição de LOD sem memória nunca pode descarregar o nível anterior deixando buraco.");
                Assert.GreaterOrEqual(renderer.ResidentInstanceCount, distantInstances, "Instâncias do nível anterior devem permanecer visíveis durante falta de orçamento.");
            }

            // 3. Libera o overhead externo e verifica troca atômica (sem cair a zero em nenhum frame) até Band 0 (100%)
            renderer.ExternalOverheadBytes = 0L;
            for (int f = 0; f < 40; f++)
            {
                streaming.UpdateStreaming(new Vector3(16f, 0f, 16f), 95f, 110f, 140f, 16f, 4096L, 0.7f, false, lod);
                Assert.Greater(renderer.ResidentInstanceCount, 0, "Em nenhum frame da troca atômica de LOD o chunk pode desaparecer.");
            }

            Assert.Greater(renderer.ResidentInstanceCount, distantInstances, "Após liberar memória, a transição atômica deve elevar a densidade residente para Band 0.");
        }
        finally
        {
            streaming.Reset();
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void ContinuousStage1_RootFillBlades_PreservePrimaryPositionsAndInstanceCountWithoutExpandingGpuStruct()
    {
        Assert.AreEqual(16, System.Runtime.InteropServices.Marshal.SizeOf<GrassCompactInstanceData>());
        Assert.AreEqual(32, System.Runtime.InteropServices.Marshal.SizeOf<GrassInstanceData>());

        CreateTestTerrain(Vector3.zero, new Vector3(32f, 10f, 32f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<BladeSegment> twoSegs = new List<BladeSegment>
            {
                new BladeSegment(0.04f, 0.35f),
                new BladeSegment(0.02f, 0.35f)
            };
            BladeType sp = new BladeType("ContinuousBlade", new Vector2(0.06f, 0.8f), 1f, twoSegs);
            sp.ClumpSettings.BladesPerClump = 5;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.8f,
                MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            // 1. Sem preenchimento de raiz
            sp.ClumpSettings.RootFill.Enabled = false;
            GrassDistributionSampler samplerOff = new GrassDistributionSampler(processor, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, new List<BladeType> { sp }, settings);
            List<GrassBladeSample> batchOff = new List<GrassBladeSample>();
            samplerOff.SampleChunk(0, 0, 32, batchOff, out _);

            // 2. Com preenchimento de raiz (7 folhas curtas) -> população de tufos e posições principais DEVEM ser idênticas
            sp.ClumpSettings.RootFill.Enabled = true;
            sp.ClumpSettings.RootFill.MaxFillBlades = 7;
            GrassDistributionSampler samplerOn = new GrassDistributionSampler(processor, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, new List<BladeType> { sp }, settings);
            List<GrassBladeSample> batchOn = new List<GrassBladeSample>();
            samplerOn.SampleChunk(0, 0, 32, batchOn, out _);

            Assert.Greater(batchOff.Count, 0);
            Assert.AreEqual(batchOff.Count, batchOn.Count, "Ativar preenchimento de raízes não pode reduzir ou alterar a população de tufos.");
            for (int i = 0; i < batchOff.Count; i++)
            {
                Assert.AreEqual(batchOff[i].RootWorldPosition, batchOn[i].RootWorldPosition);
                Assert.AreEqual(batchOff[i].YawRadians, batchOn[i].YawRadians);
            }

            // 3. Mesh de referência: 5 principais (5 tri) + 7 preenchimento (1 tri) = 32 triângulos, com UV2.x separando preenchimento
            Mesh meshNoFill = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: 0, clumpBladeCount: 5, variantSeed: 1, fillBladeCount: 0);
            Mesh meshWithFill = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: 0, clumpBladeCount: 5, variantSeed: 1, fillBladeCount: 7, nextBandPrimaryCount: 5, nextBandFillCount: 3, shrinkStartDist: 7.5f, shrinkEndDist: 10.5f);
            try
            {
                Assert.AreEqual(25, meshNoFill.triangles.Length / 3);
                Assert.AreEqual(32, meshWithFill.triangles.Length / 3, "5 principais (5 tri) + 7 preenchimento (1 tri) = 32 triângulos.");

                List<Vector4> uv2 = new List<Vector4>();
                meshWithFill.GetUVs(2, uv2);
                Assert.AreEqual(meshWithFill.vertexCount, uv2.Count);

                int primaryVerts = 0;
                int fillVerts = 0;
                int shrinkingFillVerts = 0;
                for (int i = 0; i < uv2.Count; i++)
                {
                    if (uv2[i].x > 0.5f)
                    {
                        fillVerts++;
                        Assert.Less(uv2[i].y, 0.99f, "Folhas de preenchimento devem ter resposta ao vento reduzida.");
                        if (uv2[i].z < 100f) shrinkingFillVerts++;
                    }
                    else
                    {
                        primaryVerts++;
                    }
                }
                Assert.Greater(primaryVerts, 0);
                Assert.AreEqual(7 * 3, fillVerts, "7 folhas de preenchimento × 3 vértices (1 triângulo) = 21 vértices.");
                Assert.AreEqual(4 * 3, shrinkingFillVerts, "Apenas as 4 folhas extras que saem (7 -> 3) devem receber janela de encolhimento.");
            }
            finally
            {
                Object.DestroyImmediate(meshNoFill);
                Object.DestroyImmediate(meshWithFill);
            }
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void ContinuousStage2_SevenBandLodPreset_PreservesBladeSubsetsAndDeduplicatesReferenceMeshes()
    {
        List<BladeSegment> twoSegs = new List<BladeSegment>
        {
            new BladeSegment(0.04f, 0.35f),
            new BladeSegment(0.02f, 0.35f)
        };
        BladeType sp = new BladeType("Preset7Blade", new Vector2(0.06f, 0.8f), 1f, twoSegs);
        sp.ClumpSettings.BladesPerClump = 5;
        sp.ClumpSettings.RootFill.Enabled = true;
        sp.ClumpSettings.RootFill.MaxFillBlades = 7;

        GrassLodSettings lod = new GrassLodSettings();
        lod.ApplyPreset(GrassLodPreset.ContinuousField7Bands, targetFadeEnd: 200f);
        Assert.AreEqual(7, lod.ActiveBandCount);

        // Confirma tabela experimental exata de triângulos por tufo: 32, 28, 15, 12, 3, 2, 1
        int[] expectedTris = { 32, 28, 15, 12, 3, 2, 1 };
        for (int b = 0; b < 7; b++)
        {
            int actual = lod.GetBand(b).EstimateTrianglesPerClump(5, 7, true);
            Assert.AreEqual(expectedTris[b], actual, $"Faixa {b} deve estimar exatamente {expectedTris[b]} triângulos/tufo.");
        }

        // Subconjuntos exatos de folhas principais (5 -> 4 -> 3 -> 2 -> 1) e preenchimento (7 -> 3)
        ClumpBladeLayout[] prim5 = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, variantSeed: 42, primaryOverrideCount: 5);
        ClumpBladeLayout[] prim3 = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, variantSeed: 42, primaryOverrideCount: 3);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(prim5[i].LocalRootOffset, prim3[i].LocalRootOffset, "Folhas principais mantidas no LOD distante devem ser prefixo exato.");
        }

        ClumpBladeLayout[] fill7 = GrassDistributionSampler.ComputeClumpFillBladeLayouts(sp.ClumpSettings, 7, variantSeed: 42);
        ClumpBladeLayout[] fill3 = GrassDistributionSampler.ComputeClumpFillBladeLayouts(sp.ClumpSettings, 3, variantSeed: 42);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(fill7[i].LocalRootOffset, fill3[i].LocalRootOffset, "Folhas de preenchimento mantidas (7 -> 3) devem ser prefixo exato.");
        }

        // Verifica deduplicação de meshes no GrassIndirectRenderer quando duas faixas compartilham geometria idêntica
        if (GrassIndirectRenderer.IsPlatformSupported())
        {
            GrassLodSettings dedupeLod = new GrassLodSettings();
            dedupeLod.Bands = new[]
            {
                new GrassLodBand(20f, 1.0f, 0, 1.0f, 0.0f),
                new GrassLodBand(40f, 0.6f, 0, 1.0f, 0.0f), // Mesma geometria e sem saída de folhas -> compartilha o mesmo Mesh da faixa 0!
                new GrassLodBand(60f, 0.3f, 1, 1.0f, 0.0f),
                new GrassLodBand(80f, 0.15f, 2, 0.4f, 0.0f)
            };

            GrassIndirectRenderer renderer = new GrassIndirectRenderer();
            try
            {
                sp.ClumpSettings.RootFill.Enabled = false;
                Assert.IsTrue(renderer.Initialize(
                    new[] { sp },
                    null,
                    maxPoolBudgetBytes: 16L * 1024L * 1024L,
                    blockCapacityInstances: 4096,
                    requestedFormat: GrassInstanceFormat.Compact16Bytes,
                    distributionMode: GrassDistributionMode.Clumps,
                    lodSettings: dedupeLod));

                Assert.AreEqual(4, renderer.ActiveBandCount);
                Assert.AreSame(
                    renderer.GetBandReferenceMesh(0, 0),
                    renderer.GetBandReferenceMesh(0, 1),
                    "Faixas com mesma configuração geométrica devem compartilhar exatamente a mesma instância de Mesh."
                );
                Assert.Less(renderer.UniqueReferenceMeshCount, renderer.ActiveBandCount, "Deduplicação deve criar menos meshes únicas do que o número total de faixas.");

                // Valida também o preset de 7 faixas com 0 alocações por frame
                sp.ClumpSettings.RootFill.Enabled = true;
                Assert.IsTrue(renderer.Initialize(
                    new[] { sp },
                    null,
                    maxPoolBudgetBytes: 16L * 1024L * 1024L,
                    blockCapacityInstances: 4096,
                    requestedFormat: GrassInstanceFormat.Compact16Bytes,
                    distributionMode: GrassDistributionMode.Clumps,
                    lodSettings: lod));

                Assert.AreEqual(7, renderer.ActiveBandCount);
                Assert.AreEqual(32, renderer.GetBandReferenceMesh(0, 0).triangles.Length / 3);
                Assert.AreEqual(28, renderer.GetBandReferenceMesh(0, 1).triangles.Length / 3);
                Assert.AreEqual(15, renderer.GetBandReferenceMesh(0, 2).triangles.Length / 3);
                Assert.AreEqual(12, renderer.GetBandReferenceMesh(0, 3).triangles.Length / 3);
                Assert.AreEqual(3, renderer.GetBandReferenceMesh(0, 4).triangles.Length / 3);
                Assert.AreEqual(2, renderer.GetBandReferenceMesh(0, 5).triangles.Length / 3);
                Assert.AreEqual(1, renderer.GetBandReferenceMesh(0, 6).triangles.Length / 3);
            }
            finally
            {
                renderer.Dispose();
            }
        }
    }

    [Test]
    public void ContinuousStage3_CoverageMap_IsCameraIndependentExcludesNarrowRoadsAndUpdatesRegionally()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        Texture2D covA = null;
        Texture2D meanA = null;
        Texture2D covB = null;
        Texture2D meanB = null;

        try
        {
            // Terreno todo grama EXCETO uma estrada estreita na coluna central x = 16 do alphamap
            float[,,] alphamaps = new float[32, 32, 2];
            for (int z = 0; z < 32; z++)
            {
                for (int x = 0; x < 32; x++)
                {
                    bool isRoad = (x == 15 || x == 16);
                    alphamaps[z, x, 0] = isRoad ? 0f : 1f;
                    alphamaps[z, x, 1] = isRoad ? 1f : 0f;
                }
            }
            terrainData.SetAlphamaps(0, 0, alphamaps);

            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType sp = new BladeType("CovBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }, GrassAppearancePreset.GreenMeadow);
            sp.ClumpSettings.BladesPerClump = 5;
            sp.ClumpSettings.RootFill.Enabled = true;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 8080
            };

            var resA = GrassCoverageMapGenerator.GenerateFullMaps(processor, layers, new List<BladeType> { sp }, settings, resolution: 64, generateMeanColorMap: true);
            var resB = GrassCoverageMapGenerator.GenerateFullMaps(processor, layers, new List<BladeType> { sp }, settings, resolution: 64, generateMeanColorMap: true);
            covA = resA.CoverageMap;
            meanA = resA.MeanColorMap;
            covB = resB.CoverageMap;
            meanB = resB.MeanColorMap;

            Assert.IsNotNull(covA);
            Assert.AreEqual(64, covA.width);
            Assert.IsNotNull(meanA);

            // 1. Determinismo total (independente de câmera/streaming)
            Color32[] pixA = covA.GetPixels32();
            Color32[] pixB = covB.GetPixels32();
            for (int i = 0; i < pixA.Length; i++)
            {
                Assert.AreEqual(pixA[i], pixB[i], "Mapa de cobertura deve ser determinístico e independente de câmera/streaming.");
            }

            // 2. Calibração Beer-Lambert em área apta (0 < R < 255) e exclusão estrita na estrada (A == 0, R == 0)
            Color32 grassPixel = covA.GetPixel(8, 8);
            Assert.AreEqual(255, grassPixel.a);
            Assert.Greater(grassPixel.r, 10, "Área apta deve registrar cobertura positiva calibrada pela área projetada.");
            Assert.Less(grassPixel.r, 255, "Calibração Beer-Lambert não deve saturar em 100% com densidade moderada.");

            Color32 roadPixel = covA.GetPixel(32, 32); // Centro da estrada estreita
            Assert.AreEqual(0, roadPixel.a, "Camada excluída (estrada) deve ter permissão A == 0 após filtragem.");
            Assert.AreEqual(0, roadPixel.r, "Camada excluída (estrada) não pode receber vazamento de cobertura R.");

            // 3. Atualização regional após pintura local preserva pixel distante bit-a-bit
            Color32 farPixelBefore = covA.GetPixel(58, 58);
            float[,,] newRoad = new float[8, 8, 2];
            for (int z = 0; z < 8; z++)
                for (int x = 0; x < 8; x++)
                    newRoad[z, x, 1] = 1f;
            terrainData.SetAlphamaps(0, 0, newRoad);
            Bounds paintedBounds = new Bounds(new Vector3(8f, 0f, 8f), new Vector3(16f, 10f, 16f));
            processor.RefreshAlphamapRegion(paintedBounds);

            Assert.IsTrue(GrassCoverageMapGenerator.UpdateCoverageRegion(covA, meanA, paintedBounds, processor, layers, new List<BladeType> { sp }, settings));

            Color32 paintedPixelAfter = covA.GetPixel(4, 4);
            Color32 farPixelAfter = covA.GetPixel(58, 58);
            Assert.AreEqual(0, paintedPixelAfter.a, "Região pintada como estrada deve atualizar para excluída.");
            Assert.AreEqual(farPixelBefore, farPixelAfter, "Atualização regional não pode alterar regiões distantes.");

            // 4. Recalcular apenas a cor média após troca de paleta preserva CoverageMap intacto
            Color32 meanBefore = meanA.GetPixel(8, 8);
            sp.Appearance.ApplyPreset(GrassAppearancePreset.Autumn);
            meanA = GrassCoverageMapGenerator.RebuildMeanColorMapOnly(processor, layers, new List<BladeType> { sp }, settings, 64, meanA);
            Color32 meanAfter = meanA.GetPixel(8, 8);
            Assert.AreNotEqual(meanBefore, meanAfter, "Recálculo só de cor média deve refletir o novo gradiente da paleta.");
        }
        finally
        {
            if (covA != null) Object.DestroyImmediate(covA);
            if (meanA != null) Object.DestroyImmediate(meanA);
            if (covB != null) Object.DestroyImmediate(covB);
            if (meanB != null) Object.DestroyImmediate(meanB);
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void ContinuousStage4_TerrainAndGrassContinuousShaders_CompileWithoutErrors()
    {
        Shader terrainCont = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GrassTerrainContinuousLit.shader");
        Assert.IsNotNull(terrainCont, "GrassTerrainContinuousLit.shader deve estar presente.");
        Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(terrainCont), "GrassTerrainContinuousLit.shader não deve conter erros de compilação.");

        Shader terrainBase = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GrassTerrainContinuousLitBase.shader");
        Assert.IsNotNull(terrainBase, "GrassTerrainContinuousLitBase.shader deve estar presente.");
        Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(terrainBase), "GrassTerrainContinuousLitBase.shader não deve conter erros de compilação.");
    }

    [Test]
    public void ContinuousStage5_ContinuousFieldPreset_IsReversibleScalesRangesAndValidatesOrdering()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);

        try
        {
            GrassGenerationController controller = terrainGo.AddComponent<GrassGenerationController>();
            controller.BladeTypesList.Clear();
            controller.BladeTypesList.Add(new BladeType("ReversibleBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }));

            GrassRenderingMode origMode = controller.RenderingMode;
            float origRange = controller.MaxRenderDistance;
            bool origCont = controller.ContinuousFieldEnabled;

            // Aplica preset Campo Contínuo (205 m)
            controller.ApplyContinuousFieldPreset(205f);
            Assert.IsTrue(controller.ContinuousFieldEnabled);
            Assert.IsTrue(controller.HasSavedPresetSnapshot);
            Assert.AreEqual(7, controller.LodSettings.ActiveBandCount);
            Assert.IsTrue(controller.BladeTypesList[0].ClumpSettings.RootFill.Enabled);

            // Testa os 4 passos de alcance (95, 130, 160, 205 m) e invariantes de ordenação
            float[] steps = { 95f, 130f, 160f, 205f };
            foreach (float step in steps)
            {
                controller.ScaleRangeToStep(step);
                Assert.LessOrEqual(controller.ColorBlendEnd, controller.DistanceFadeEnd, $"Passo {step}m: ColorBlendEnd <= DistanceFadeEnd.");
                Assert.LessOrEqual(controller.DistanceFadeEnd, controller.MaxRenderDistance, $"Passo {step}m: DistanceFadeEnd <= MaxRenderDistance.");
                Assert.LessOrEqual(controller.MaxRenderDistance, controller.StreamingPreloadRadius, $"Passo {step}m: MaxRenderDistance <= Preload.");
                Assert.Less(controller.StreamingPreloadRadius, controller.StreamingUnloadRadius, $"Passo {step}m: Preload < Unload.");
            }

            // Reverte completamente ao estado anterior
            Assert.IsTrue(controller.RestorePreviousPreset());
            Assert.AreEqual(origMode, controller.RenderingMode);
            Assert.AreEqual(origRange, controller.MaxRenderDistance, 0.01f);
            Assert.AreEqual(origCont, controller.ContinuousFieldEnabled);
            Assert.IsFalse(controller.BladeTypesList[0].ClumpSettings.RootFill.Enabled);
        }
        finally
        {
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void ContinuousStage6_RegionalCoverageUpdate_AvoidsFullTextureAllocations()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData terrainData, out TerrainLayer grassLayer, out TerrainLayer roadLayer);
        Texture2D cov = null;
        Texture2D mean = null;

        try
        {
            TerrainDataProcessor processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, false) };
            BladeType sp0 = new BladeType("AllocSp0", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }, GrassAppearancePreset.GreenMeadow);
            BladeType sp1 = new BladeType("AllocSp1", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }, GrassAppearancePreset.DryVegetation);
            List<BladeType> species = new List<BladeType> { sp0, sp1 };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 7070
            };

            // Mapa 512×512 (1 MiB cada textura -> cópias integrais anteriores alocariam >= 3 MiB!)
            var res = GrassCoverageMapGenerator.GenerateFullMaps(processor, layers, species, settings, resolution: 512, generateMeanColorMap: true);
            cov = res.CoverageMap;
            mean = res.MeanColorMap;
            Assert.AreEqual(512, cov.width);

            Bounds smallPatch = new Bounds(new Vector3(16f, 0f, 16f), new Vector3(8f, 10f, 8f));
            Color32 farBefore = cov.GetPixel(480, 480);

            // Warm-up do buffer regional reutilizável
            Assert.IsTrue(GrassCoverageMapGenerator.UpdateCoverageRegion(cov, mean, smallPatch, processor, layers, species, settings));

            // Medição real de heap durante atualização regional repetida (nunca deve alocar cópia integral de 1+ MiB!)
            long beforeAlloc = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.IsTrue(GrassCoverageMapGenerator.UpdateCoverageRegion(cov, mean, smallPatch, processor, layers, species, settings));
            long allocatedBytes = System.GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;

            Assert.Less(allocatedBytes, 64L * 1024L, $"Atualização regional não deve alocar cópias integrais da textura (alocou {allocatedBytes:N0} B).");
            Assert.AreEqual(farBefore, (Color32)cov.GetPixel(480, 480), "Pixel distante deve permanecer bit-a-bit idêntico após atualização regional.");
        }
        finally
        {
            if (cov != null) Object.DestroyImmediate(cov);
            if (mean != null) Object.DestroyImmediate(mean);
            CleanupTestTerrain(terrainGo, terrainData, grassLayer, roadLayer);
        }
    }

    [Test]
    public void ContinuousStage6_UnifiedDistanceMetric_ConsistentAcrossCullingStreamingLodAndElevatedCamera()
    {
        // Chunk no solo em (0, 0, 0) [tamanho 10×2×10], câmera elevada a 150 m de altura diretamente acima (X=0, Y=150, Z=0)
        Bounds chunkBounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(10f, 2f, 10f));
        Vector3 elevatedCamPos = new Vector3(0f, 150f, 0f);

        float dist3D = Mathf.Sqrt(GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in chunkBounds, elevatedCamPos, GrassDistanceMetric.Distance3D));
        float distXZ = Mathf.Sqrt(GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in chunkBounds, elevatedCamPos, GrassDistanceMetric.HorizontalXZ));

        Assert.AreEqual(148f, dist3D, 0.01f, "Métrica 3D deve refletir a altura real da câmera elevada (150 - 2 = 148 m).");
        Assert.AreEqual(0f, distXZ, 0.01f, "Métrica Horizontal XZ deve medir 0 m quando a câmera está diretamente acima do chunk.");

        // Confirma consistência no GrassCullingSystem com maxRenderDistance = 95 m
        GameObject camGo = new GameObject("ElevatedMetricCam");
        GameObject chunkGo = new GameObject("ElevatedTestChunk");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = elevatedCamPos;
            MeshRenderer mr = chunkGo.AddComponent<MeshRenderer>();
            List<GrassChunk> chunks = new List<GrassChunk>
            {
                new GrassChunk(chunkGo, mr, chunkBounds, chunkBounds.center, hasRootUV1: true)
            };

            GrassCullingSystem culling = new GrassCullingSystem();

            // Em Distance3D (148 m > 95 m) -> descartado!
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 0f, distanceMetric: GrassDistanceMetric.Distance3D);
            Assert.IsFalse(chunks[0].IsVisible, "Em métrica 3D, câmera a 150 m de altura deve descartar chunk além de 95 m.");

            // Em HorizontalXZ (0 m <= 95 m) -> mantido visível!
            culling.UpdateCulling(chunks, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 0f, distanceMetric: GrassDistanceMetric.HorizontalXZ);
            Assert.IsTrue(chunks[0].IsVisible, "Em métrica HorizontalXZ, câmera diretamente acima deve manter o chunk visível.");

            // Confirma consistência no GrassIndirectRenderer (mesma câmera elevada a 150 m)
            if (GrassIndirectRenderer.IsPlatformSupported())
            {
                BladeType blade = new BladeType("MetricBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
                GrassIndirectRenderer renderer = new GrassIndirectRenderer();
                try
                {
                    Assert.IsTrue(renderer.Initialize(blade, null, 16L * 1024L * 1024L, 4096, GrassInstanceFormat.Compact16Bytes));
                    Assert.IsTrue(renderer.TryAllocateAndUploadChunk(CreateDummySamples(20), chunkBounds, Vector3.zero, 0.7f, false, out var h));

                    GrassCullingStats stats3D = default;
                    renderer.RenderVisibleChunks(cam, true, 95f, false, 0f, new Bounds(Vector3.zero, Vector3.one * 300f), ref stats3D, distanceMetric: GrassDistanceMetric.Distance3D);
                    Assert.AreEqual(0, renderer.LastVisibleChunkCount, "GrassIndirectRenderer em 3D deve descartar chunk a 148 m (> 95 m).");

                    GrassCullingStats statsXZ = default;
                    renderer.RenderVisibleChunks(cam, true, 95f, false, 0f, new Bounds(Vector3.zero, Vector3.one * 300f), ref statsXZ, distanceMetric: GrassDistanceMetric.HorizontalXZ);
                    Assert.AreEqual(1, renderer.LastVisibleChunkCount, "GrassIndirectRenderer em HorizontalXZ deve desenhar chunk diretamente abaixo.");

                    renderer.ReleaseChunk(ref h);
                }
                finally { renderer.Dispose(); }
            }
        }
        finally
        {
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(chunkGo);
        }
    }

    [Test]
    public void ContinuousStage6_TwoTerrains_MaintainIsolatedPalettesCoverageAndMaterialSettings()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(32f, 10f, 32f), out GameObject goA, out Terrain tA, out TerrainData tdA, out TerrainLayer lA0, out TerrainLayer lA1);
        CreateTestTerrain(new Vector3(100f, 0f, 0f), new Vector3(32f, 10f, 32f), out GameObject goB, out Terrain tB, out TerrainData tdB, out TerrainLayer lB0, out TerrainLayer lB1);
        Shader grassShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GrassShaderGraph.shadergraph");
        Material sharedMat = grassShader != null ? new Material(grassShader) : new Material(Shader.Find("Universal Render Pipeline/Lit"));

        try
        {
            GrassGenerationController ctrlA = goA.AddComponent<GrassGenerationController>();
            GrassGenerationController ctrlB = goB.AddComponent<GrassGenerationController>();

            ctrlA.BladeTypesList.Clear();
            ctrlA.BladeTypesList.Add(new BladeType("PradoVerde", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }, GrassAppearancePreset.GreenMeadow));
            ctrlB.BladeTypesList.Clear();
            ctrlB.BladeTypesList.Add(new BladeType("CampoSeco", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) }, GrassAppearancePreset.DryVegetation));

            UnityEditor.SerializedObject soA = new UnityEditor.SerializedObject(ctrlA);
            soA.FindProperty("_grassMaterial").objectReferenceValue = sharedMat;
            soA.FindProperty("_continuousFieldEnabled").boolValue = true;
            soA.FindProperty("_groundCoverageStrength").floatValue = 0.85f;
            soA.ApplyModifiedPropertiesWithoutUndo();

            UnityEditor.SerializedObject soB = new UnityEditor.SerializedObject(ctrlB);
            soB.FindProperty("_grassMaterial").objectReferenceValue = sharedMat;
            soB.FindProperty("_continuousFieldEnabled").boolValue = false;
            soB.FindProperty("_groundCoverageStrength").floatValue = 0.45f;
            soB.ApplyModifiedPropertiesWithoutUndo();

            ctrlA.EnableContinuousTerrainMaterial();
            ctrlB.EnableContinuousTerrainMaterial();

            // Sincroniza A e depois B — B NÃO pode contaminar o MaterialPropertyBlock nem o material de Terrain de A!
            ctrlA.SyncShaderProperties();
            ctrlB.SyncShaderProperties();

            Assert.IsNotNull(ctrlA.ActiveTerrainPropertyBlock);
            Assert.IsNotNull(ctrlB.ActiveTerrainPropertyBlock);
            Assert.AreNotSame(ctrlA.PaletteLutTexture, ctrlB.PaletteLutTexture);
            Assert.AreNotSame(ctrlA.ContinuousTerrainMaterial, ctrlB.ContinuousTerrainMaterial);

            Assert.AreEqual(1f, ctrlA.ActiveTerrainPropertyBlock.GetFloat("_ContinuousFieldEnabled"), 1e-4f);
            Assert.AreEqual(0f, ctrlB.ActiveTerrainPropertyBlock.GetFloat("_ContinuousFieldEnabled"), 1e-4f);
            Assert.AreEqual(0.85f, ctrlA.ActiveTerrainPropertyBlock.GetFloat("_GroundCoverageStrength"), 1e-4f);
            Assert.AreEqual(0.45f, ctrlB.ActiveTerrainPropertyBlock.GetFloat("_GroundCoverageStrength"), 1e-4f);

            Assert.AreEqual(0.85f, ctrlA.ContinuousTerrainMaterial.GetFloat("_GroundCoverageStrength"), 1e-4f);
            Assert.AreEqual(0.45f, ctrlB.ContinuousTerrainMaterial.GetFloat("_GroundCoverageStrength"), 1e-4f);
        }
        finally
        {
            if (sharedMat != null) Object.DestroyImmediate(sharedMat);
            CleanupTestTerrain(goA, tdA, lA0, lA1);
            CleanupTestTerrain(goB, tdB, lB0, lB1);
        }
    }

    [Test]
    public void ContinuousStage6_FieldAlbedoConvergence_GrassAndTerrainMatchAtHorizonAndRespectExclusionMask()
    {
        // Espelha exatamente EvaluateContinuousFieldReferenceAlbedo do GrassColorCommon.hlsl
        void EvalContinuous(
            Color origGround, Color meanVeg, float covR, float allowA,
            float covStr, float palInf, float nearGroundW,
            float dist, float startD, float endD,
            out Color field, out Color ground, out Color blade, Color nearBlade)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dist - startD) / Mathf.Max(0.001f, endD - startD)));
            float cov = Mathf.Clamp01(covR * allowA * Mathf.Clamp01(covStr));
            field = Color.Lerp(origGround, meanVeg, cov * Mathf.Clamp01(palInf));
            ground = Color.Lerp(origGround, field, Mathf.Lerp(Mathf.Clamp01(nearGroundW), 1f, t));
            blade = Color.Lerp(nearBlade, field, t);
        }

        Color origSoil = new Color(0.32f, 0.24f, 0.16f, 1f);
        Color meanGreen = new Color(0.20f, 0.48f, 0.14f, 1f);
        Color brightTip = new Color(0.46f, 0.68f, 0.24f, 1f);

        // 1. No horizonte (dist = 195 m == colorBlendEnd): folha e terreno convergem ao MESMO albedo exato
        EvalContinuous(origSoil, meanGreen, 0.85f, 1f, 0.85f, 0.85f, 0.35f, 195f, 25f, 195f,
            out Color fieldFar, out Color groundFar, out Color bladeFar, brightTip);
        Assert.AreEqual(fieldFar.r, groundFar.r, 1e-5f);
        Assert.AreEqual(fieldFar.g, groundFar.g, 1e-5f);
        Assert.AreEqual(fieldFar.b, groundFar.b, 1e-5f);
        Assert.AreEqual(groundFar.r, bladeFar.r, 1e-5f, "No horizonte, folha e terreno devem atingir exatamente o mesmo albedo linear.");
        Assert.AreEqual(groundFar.g, bladeFar.g, 1e-5f);
        Assert.AreEqual(groundFar.b, bladeFar.b, 1e-5f);

        // 2. Em estrada excluída (allowA == 0): terreno mantém 100% do albedo original em qualquer distância
        EvalContinuous(origSoil, meanGreen, 0.85f, 0f, 0.85f, 0.85f, 0.35f, 195f, 25f, 195f,
            out _, out Color roadGround, out _, brightTip);
        Assert.AreEqual(origSoil.r, roadGround.r, 1e-5f, "Estrada excluída não pode receber tingimento da vegetação.");
        Assert.AreEqual(origSoil.g, roadGround.g, 1e-5f);
        Assert.AreEqual(origSoil.b, roadGround.b, 1e-5f);
    }

    [Test]
    public void ContinuousStage6_MovingCameraLodTransitions_PreserveContinuityAcrossAll7Bands()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        List<BladeSegment> twoSegs = new List<BladeSegment>
        {
            new BladeSegment(0.04f, 0.35f),
            new BladeSegment(0.02f, 0.35f)
        };
        BladeType sp = new BladeType("MoveCamBlade", new Vector2(0.06f, 0.8f), 1f, twoSegs);
        sp.ClumpSettings.BladesPerClump = 5;
        sp.ClumpSettings.RootFill.Enabled = true;
        sp.ClumpSettings.RootFill.MaxFillBlades = 7;

        GrassLodSettings lod = new GrassLodSettings();
        lod.ApplyPreset(GrassLodPreset.ContinuousField7Bands, targetFadeEnd: 200f);

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GameObject camGo = new GameObject("MovingLodCam");

        try
        {
            Assert.IsTrue(renderer.Initialize(
                new[] { sp },
                null,
                maxPoolBudgetBytes: 16L * 1024L * 1024L,
                blockCapacityInstances: 4096,
                requestedFormat: GrassInstanceFormat.Compact16Bytes,
                distributionMode: GrassDistributionMode.Clumps,
                lodSettings: lod));

            List<GrassBladeSample> batch = CreateDummySamples(100);
            Bounds chunkBounds = new Bounds(Vector3.zero, new Vector3(4f, 2f, 4f));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(batch, chunkBounds, Vector3.zero, 0.7f, false, out var handle));

            Camera cam = camGo.AddComponent<Camera>();
            long prevTris = long.MaxValue;
            long nearTris = 0;
            long farTris = 0;

            // Câmera se afasta continuamente de 5 m até 195 m atravessando todas as 7 faixas sem buracos
            float[] distances = { 5f, 18f, 38f, 65f, 100f, 140f, 185f };
            for (int i = 0; i < distances.Length; i++)
            {
                cam.transform.position = new Vector3(0f, 1f, -distances[i]);
                GrassCullingStats stats = default;
                renderer.RenderVisibleChunks(cam, true, 205f, false, 0f, new Bounds(Vector3.zero, Vector3.one * 500f), ref stats, lod, useDynamicDensityPrefixLod: true);

                Assert.AreEqual(1, renderer.LastVisibleChunkCount, $"Chunk deve permanecer visível sem buracos a {distances[i]} m.");
                Assert.Greater(renderer.LastDrawnInstanceCount, 0);
                Assert.LessOrEqual(renderer.LastEstimatedDrawnTriangles, prevTris, $"Triângulos desenhados devem reduzir monotonicamente ao afastar ({distances[i]} m).");
                prevTris = renderer.LastEstimatedDrawnTriangles;
                if (i == 0) nearTris = prevTris;
                if (i == distances.Length - 1) farTris = prevTris;
            }

            Assert.Less(farTris, nearTris / 20, "A 185 m, triângulos desenhados devem cair > 95% em relação a 5 m.");

            // Retorno de 185 m -> 5 m deve recuperar integralmente a contagem original sem perda
            cam.transform.position = new Vector3(0f, 1f, -5f);
            GrassCullingStats returnStats = default;
            renderer.RenderVisibleChunks(cam, true, 205f, false, 0f, new Bounds(Vector3.zero, Vector3.one * 500f), ref returnStats, lod, useDynamicDensityPrefixLod: true);
            Assert.AreEqual(nearTris, renderer.LastEstimatedDrawnTriangles, "Ao retornar a 5 m, o chunk deve restaurar integralmente a geometria da faixa 0.");

            renderer.ReleaseChunk(ref handle);
        }
        finally
        {
            renderer.Dispose();
            Object.DestroyImmediate(camGo);
        }
    }

    [Test]
    public void LushStage1_ProgressiveSampling_NestedSubsetsAccurateDensityEarlyStopAndSpeciesWeights()
    {
        // Terreno homogêneo de 100×100 m totalmente apto (camada 0 = 100%)
        GameObject terrainGo = new GameObject("LushTestTerrain100");
        TerrainData td = new TerrainData
        {
            heightmapResolution = 129,
            alphamapResolution = 64,
            size = new Vector3(100f, 10f, 100f)
        };
        TerrainLayer grassLayer = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { grassLayer };
        float[,,] alphas = new float[64, 64, 1];
        for (int z = 0; z < 64; z++)
            for (int x = 0; x < 64; x++)
                alphas[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, alphas);
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f), new BladeSegment(0.01f, 0.3f) };
            BladeType spA = new BladeType("SpA", new Vector2(0.06f, 0.8f), 1f, segs, GrassAppearancePreset.GreenMeadow);
            spA.Appearance.SpeciesWeight = 3f;
            spA.ClumpSettings.BladesPerClump = 5;
            BladeType spB = new BladeType("SpB", new Vector2(0.06f, 0.9f), 1f, segs, GrassAppearancePreset.DryVegetation);
            spB.Appearance.SpeciesWeight = 1f;
            spB.ClumpSettings.BladesPerClump = 5;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 40f, // 40 / 5 = 8 tufos/m² -> 80.000 tufos a 100% em 100×100 m
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.8f,
                MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true,
                Seed = 2026
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(
                proc, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, new List<BladeType> { spA, spB }, settings);

            // 1. Subconjuntos aninhados em janela 20×20 m: 5% ⊆ 100% ⊆ 160% ⊆ 300%
            List<GrassBladeSample> s05 = new List<GrassBladeSample>();
            List<GrassBladeSample> s100 = new List<GrassBladeSample>();
            List<GrassBladeSample> s160 = new List<GrassBladeSample>();
            List<GrassBladeSample> s300 = new List<GrassBladeSample>();

            sampler.SampleCellRangeProgressive(10, 30, 10, 30, 0f, 0.05f, s05, out _, out long cand05);
            sampler.SampleCellRangeProgressive(10, 30, 10, 30, 0f, 1.00f, s100, out _, out long cand100);
            sampler.SampleCellRangeProgressive(10, 30, 10, 30, 0f, 1.60f, s160, out _, out long cand160);
            sampler.SampleCellRangeProgressive(10, 30, 10, 30, 0f, 3.00f, s300, out _, out long cand300);

            Assert.Greater(s05.Count, 0);
            Assert.Less(s05.Count, s100.Count);
            Assert.Less(s100.Count, s160.Count);
            Assert.Less(s160.Count, s300.Count);

            // Confirma parada antecipada: LOD distante (5%) avalia ~20× menos candidatos do que 100%
            Assert.Less(cand05, cand100 / 10L, "LOD distante a 5% não deve amostrar a população completa de 100%.");
            Assert.Greater(cand300, cand160);

            // Verifica aninhamento exato (posições, espécies, cores e escalas idênticas)
            HashSet<(int, int, int, float, float)> set100 = new HashSet<(int, int, int, float, float)>();
            for (int i = 0; i < s100.Count; i++)
                set100.Add((s100[i].SourceCellX, s100[i].SourceCellZ, s100[i].BladeTypeIndex, s100[i].RootWorldPosition.x, s100[i].Scale));
            for (int i = 0; i < s05.Count; i++)
                Assert.IsTrue(set100.Contains((s05[i].SourceCellX, s05[i].SourceCellZ, s05[i].BladeTypeIndex, s05[i].RootWorldPosition.x, s05[i].Scale)),
                    "Todos os candidatos de 5% devem existir exatamente iguais em 100%.");

            HashSet<(int, int, int, float, float)> set300 = new HashSet<(int, int, int, float, float)>();
            for (int i = 0; i < s300.Count; i++)
                set300.Add((s300[i].SourceCellX, s300[i].SourceCellZ, s300[i].BladeTypeIndex, s300[i].RootWorldPosition.x, s300[i].Scale));
            for (int i = 0; i < s160.Count; i++)
                Assert.IsTrue(set300.Contains((s160[i].SourceCellX, s160[i].SourceCellZ, s160[i].BladeTypeIndex, s160[i].RootWorldPosition.x, s160[i].Scale)),
                    "Todos os candidatos de 160% devem existir exatamente iguais em 300%.");

            // 2. Erro médio de contagem < 5% em área homogênea de 100×100 m + proporção de espécies (3:1 = 75% / 25%)
            List<GrassBladeSample> full100 = new List<GrassBladeSample>(85000);
            sampler.SampleCellRangeProgressive(0, 100, 0, 100, 0f, 1.00f, full100, out _, out _);
            float expected100 = 80000f;
            float relError100 = Mathf.Abs(full100.Count - expected100) / expected100;
            Assert.Less(relError100, 0.05f, $"Erro médio em 100×100 m deve ficar abaixo de 5% (obtido {relError100 * 100f:F2}%, count={full100.Count}).");

            int countSpA = 0, countSpB = 0;
            for (int i = 0; i < full100.Count; i++)
            {
                if (full100[i].BladeTypeIndex == 0) countSpA++;
                else if (full100[i].BladeTypeIndex == 1) countSpB++;
            }
            float ratioA = (float)countSpA / full100.Count;
            Assert.AreEqual(0.75f, ratioA, 0.02f, "Proporção da espécie A (peso 3:1) deve convergir para 75%.");
            Assert.AreEqual(full100.Count, countSpA + countSpB);

            // 3. Identidade das folhas principais desacoplada da contagem total do tufo (3 vs 5 vs 8)
            GrassClumpSettings cs3 = new GrassClumpSettings { BladesPerClump = 3 };
            GrassClumpSettings cs8 = new GrassClumpSettings { BladesPerClump = 8 };
            ClumpBladeLayout[] lay3 = GrassDistributionSampler.ComputeClumpBladeLayouts(cs3, variantSeed: 42);
            ClumpBladeLayout[] lay8 = GrassDistributionSampler.ComputeClumpBladeLayouts(cs8, variantSeed: 42);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(lay3[i].LocalRootOffset, lay8[i].LocalRootOffset, "Folha principal deve preservar posição independentemente do total de folhas do tufo.");
                Assert.AreEqual(lay3[i].LocalScale, lay8[i].LocalScale, 1e-5f);
            }
        }
        finally
        {
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(grassLayer);
        }
    }

    [Test]
    public void LushStage2_EmptyPreloadIsRetriedAtHigherDensity()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported()) Assert.Ignore("Indirect rendering unavailable");
        CreateTestTerrain(Vector3.zero, new Vector3(1, 10, 1), out var go, out var terrain,
            out var data, out var grass, out var road);
        var renderer = new GrassIndirectRenderer();
        var stream = new GrassStreamingManager();
        try
        {
            var processor = new TerrainDataProcessor();
            Assert.IsTrue(processor.TryInitialize(terrain));
            var species = new BladeType("Sparse", new Vector2(0.05f, 1), 1,
                new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            species.ClumpSettings.BladesPerClump = 5;
            var settings = new GrassDistributionSettings {
                ChunkSize = 32, TargetBladesPerSquareMeter = 5, GrassDensity = 1,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                MinTextureWeight = 0.5f, MinimumAcceptableNoise = 0, PerlinNoiseScale = 0.1f,
                ClumpingScale = 10, MinScaleMultiplier = 1, MaxScaleMultiplier = 1, HasTerrainColorMap = true
            };
            var batch = new List<GrassBladeSample>();
            GrassDistributionSampler sampler = null;
            for (int seed = 1; seed <= 32; seed++)
            {
                settings.Seed = seed;
                sampler = new GrassDistributionSampler(processor, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) },
                    new List<BladeType> { species }, settings);
                if (sampler.SampleChunkProgressive(0, 0, 32, 0, 0.05f, batch, out _, out _) == 0) break;
            }
            Assert.AreEqual(0, batch.Count);
            Assert.AreEqual(1, sampler.SampleChunkProgressive(0, 0, 32, 0, 1, batch, out _, out _));
            var lod = new GrassLodSettings();
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 200, 3);
            Assert.IsTrue(renderer.Initialize(new[] { species }, null, 16777216, 4096,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod));
            stream.Initialize(sampler, renderer, 32, 1, 0.5f);
            for (int i = 0; i < 4; i++)
                stream.UpdateStreaming(new Vector3(110,0,0), 100,120,140,16,65536,0.7f,false,lod);
            Assert.AreEqual(0, renderer.ResidentInstanceCount);
            for (int i = 0; i < 12; i++)
                stream.UpdateStreaming(Vector3.zero, 100,120,140,16,65536,0.7f,false,lod);
            Assert.AreEqual(3, renderer.ResidentInstanceCount);
        }
        finally
        {
            stream.Reset();
            renderer.Dispose();
            CleanupTestTerrain(go, data, grass, road);
        }
    }

    [Test]
    public void LushStage2_NearSubcells_NoDuplicatesNoGapsCornerOfFourChunksAndPoolStabilizes()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);
        // Pinta o terreno inteiro com camada 0 para testar esquina de 4 chunks (64, 0, 64)
        float[,,] allGrass = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++)
                allGrass[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, allGrass);

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            BladeType sp = new BladeType("LushSubcellSp", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.03f, 0.5f), new BladeSegment(0.01f, 0.3f) });
            sp.ClumpSettings.BladesPerClump = 5;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 20f, // 4 tufos/m² base -> 12 tufos/m² a 300%
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.9f,
                MaxScaleMultiplier = 1.1f,
                HasTerrainColorMap = true,
                Seed = 9001
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(
                proc, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, new List<BladeType> { sp }, settings);

            // 1. Prova matemática de 0 duplicação e 0 lacunas entre camadas [0, 1.0] ∪ (1.0, 1.6] ∪ (1.6, 3.0] == [0, 3.0]
            List<GrassBladeSample> lBase = new List<GrassBladeSample>();
            List<GrassBladeSample> l8m = new List<GrassBladeSample>();
            List<GrassBladeSample> l4m = new List<GrassBladeSample>();
            List<GrassBladeSample> lDirect300 = new List<GrassBladeSample>();

            sampler.SampleCellRangeProgressive(60, 68, 60, 68, 0f, 1.0f, lBase, out _, out _);
            sampler.SampleCellRangeProgressive(60, 68, 60, 68, 1.0f, 1.6f, l8m, out _, out _);
            sampler.SampleCellRangeProgressive(60, 68, 60, 68, 1.6f, 3.0f, l4m, out _, out _);
            sampler.SampleCellRangeProgressive(60, 68, 60, 68, 0f, 3.0f, lDirect300, out _, out _);

            Assert.AreEqual(lDirect300.Count, lBase.Count + l8m.Count + l4m.Count,
                "Soma das camadas disjuntas (base + 8m + 4m) deve igualar exatamente 300% direto sem lacunas nem duplicações.");

            HashSet<Vector3> unionRoots = new HashSet<Vector3>();
            foreach (var s in lBase) Assert.IsTrue(unionRoots.Add(s.RootWorldPosition), "Raiz duplicada na camada base.");
            foreach (var s in l8m) Assert.IsTrue(unionRoots.Add(s.RootWorldPosition), "Raiz duplicada entre base e 8m.");
            foreach (var s in l4m) Assert.IsTrue(unionRoots.Add(s.RootWorldPosition), "Raiz duplicada entre 8m e 4m.");
            Assert.AreEqual(lDirect300.Count, unionRoots.Count);

            // 2. Atravessar esquina de 4 chunks (64, 0, 64) NÃO infla os 4 chunks de 32×32 m para 300%
            GrassLodSettings lod9 = new GrassLodSettings();
            lod9.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 200f, nearMultiplier: 3.0f);

            Assert.IsTrue(renderer.Initialize(
                new[] { sp }, null, 64L * 1024L * 1024L, 16384,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod9));

            GrassStreamingManager streaming = new GrassStreamingManager();
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 0.5f);

            Vector3 cornerPos = new Vector3(64f, 0f, 64f);
            for (int step = 0; step < 30; step++)
            {
                streaming.UpdateStreaming(cornerPos, 100f, 120f, 140f, 16f, 8L * 1024L * 1024L, 0.7f, false, lod9,
                    GrassDistanceMetric.Distance3D, enableNearSubcells: true, nearSubcell4mRadius: 15f, nearSubcell8mRadius: 40f);
            }

            Assert.Greater(streaming.ActiveNearSubcell4mCount, 0, "Subcélulas esparsas de 4 m devem ativar na esquina próxima.");
            Assert.Greater(streaming.ActiveNearSubcell8mCount, 0, "Subcélulas esparsas de 8 m devem ativar na região intermediária.");

            // Todos os 16 chunks do terreno 128×128 a 100% somam ~65.536 tufos base.
            // Se os 4 chunks de 32×32 na esquina fossem inflados para 300% inteiros, acrescentariam +32.768 tufos (+200% em 4*1024 m² = ~98.304 total).
            // Com subcélulas esparsas (4 m / 8 m) e seleção conservadora de transição LOD, o acréscimo real fica restrito à área próxima (< 33% do custo de inflar os 4 chunks).
            int baseAll16ChunksApprox = 128 * 128 * 4; // 65.536
            int extraIf4ChunksInflated = 4 * 32 * 32 * 8; // +32.768
            int extraWithSparseSubcells = Mathf.Max(0, renderer.ResidentInstanceCount - baseAll16ChunksApprox);
            Assert.Less(extraWithSparseSubcells, extraIf4ChunksInflated / 3,
                $"Subcélulas esparsas na esquina devem acrescentar muito menos tufos que inflar os 4 chunks inteiros para 300% (extra={extraWithSparseSubcells:N0} vs inflado={extraIf4ChunksInflated:N0}).");

            // 3. Três voltas pelo mesmo percurso -> capacidade alocada do pool deve estabilizar
            Vector3[] lapWaypoints =
            {
                new Vector3(48f, 0f, 48f),
                new Vector3(80f, 0f, 48f),
                new Vector3(80f, 0f, 80f),
                new Vector3(48f, 0f, 80f)
            };

            long capAfterLap1 = 0L;
            long capAfterLap3 = 0L;
            for (int lap = 0; lap < 3; lap++)
            {
                for (int w = 0; w < lapWaypoints.Length; w++)
                {
                    for (int f = 0; f < 6; f++)
                    {
                        streaming.UpdateStreaming(lapWaypoints[w], 80f, 96f, 112f, 16f, 8L * 1024L * 1024L, 0.7f, false, lod9,
                            GrassDistanceMetric.Distance3D, enableNearSubcells: true, nearSubcell4mRadius: 12f, nearSubcell8mRadius: 28f);
                    }
                }
                if (lap == 0) capAfterLap1 = renderer.TotalAllocatedInstanceBufferBytes;
                if (lap == 2) capAfterLap3 = renderer.TotalAllocatedInstanceBufferBytes;
            }

            Assert.LessOrEqual(capAfterLap3, capAfterLap1 + 16384L * GrassCompactInstanceData.StrideBytes,
                $"Capacidade do pool deve estabilizar após 3 voltas (volta 1={capAfterLap1:N0} B, volta 3={capAfterLap3:N0} B).");
        }
        finally
        {
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void LushStage3_WidthCurveBezierAndNineBands_PreserveRootAndSimpleOneTriSilhouette()
    {
        GrassLodSettings lod9 = new GrassLodSettings();
        lod9.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 250f, nearMultiplier: 3.0f);
        Assert.AreEqual(9, lod9.ActiveBandCount);
        Assert.AreEqual(3.00f, lod9.GetBand(0).ResidentDensityMultiplier, 0.01f);
        Assert.AreEqual(0.05f, lod9.GetBand(8).ResidentDensityMultiplier, 0.01f);
        Assert.AreEqual(1.00f, lod9.GetBand(0).WidthMultiplier, 0.01f);
        Assert.AreEqual(2.50f, lod9.GetBand(8).WidthMultiplier, 0.01f);

        // Curva de largura interpola suavemente e respeita limite de 2,5x
        Assert.AreEqual(1.00f, lod9.EvaluateWidthMultiplier(0f, 2.5f), 0.01f);
        Assert.Greater(lod9.EvaluateWidthMultiplier(100f, 2.5f), 1.3f);
        Assert.LessOrEqual(lod9.EvaluateWidthMultiplier(300f, 2.5f), 2.50f);
        Assert.LessOrEqual(lod9.EvaluateWidthMultiplier(300f, 1.8f), 1.80f);

        List<BladeSegment> twoSegs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f), new BladeSegment(0.01f, 0.3f) };
        BladeType sp = new BladeType("CurveBlade", new Vector2(0.06f, 0.8f), 1f, twoSegs);
        sp.ClumpSettings.BladesPerClump = 5;
        sp.ClumpSettings.RootFill.Enabled = true;
        sp.ClumpSettings.RootFill.MaxFillBlades = 11;

        Mesh nearMesh = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: 0, clumpBladeCount: 5, fillBladeCount: 11);
        Mesh farMesh = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: 2, clumpBladeCount: 1, fillBladeCount: 0);

        try
        {
            // 5 principais × 5 tri + 11 curtas × 1 tri = 36 triângulos por tufo
            Assert.AreEqual(36, (int)(nearMesh.GetIndexCount(0) / 3), "Tufo 5+11 em Tier 0 deve ter 36 triângulos.");
            Assert.AreEqual(1, (int)(farMesh.GetIndexCount(0) / 3), "Tufo distante 1+0 em Tier 2 deve ter 1 triângulo.");

            List<Vector4> nearUv3 = new List<Vector4>();
            List<Vector4> nearUv4 = new List<Vector4>();
            List<Vector4> farUv3 = new List<Vector4>();
            nearMesh.GetUVs(3, nearUv3);
            nearMesh.GetUVs(4, nearUv4);
            farMesh.GetUVs(3, farUv3);

            Assert.AreEqual(nearMesh.vertexCount, nearUv3.Count);
            Assert.AreEqual(nearMesh.vertexCount, nearUv4.Count);

            // Folhas segmentadas principais têm UV3.w == 1; folhas de 1 triângulo (Tier 2) têm UV3.w == 0 (silhueta simples)
            Assert.AreEqual(1f, nearUv3[0].w, 1e-4f, "Folha principal segmentada deve habilitar curvatura quadrática.");
            for (int i = 0; i < farUv3.Count; i++)
                Assert.AreEqual(0f, farUv3[i].w, 1e-4f, "Folha de 1 triângulo deve manter silhueta simples sem Bézier.");

            // Confirma ponta afilada (lateralOffset == 0 no vértice da ponta)
            Vector3 tipLat = new Vector3(nearUv3[10].x, nearUv3[10].y, nearUv3[10].z);
            Assert.AreEqual(0f, tipLat.sqrMagnitude, 1e-6f, "Ponta da folha deve ter deslocamento lateral zero para preservar afilamento.");

            // Confirma Bézier quadrática: raiz fixa em t=0 e identidade em bend=0
            float EvalDeltaF(float b, float H, float t) => b * H * (0.70f * t + 0.30f * t * t);
            float EvalDeltaU(float b, float H, float t) => -0.22f * b * b * t * t * H;
            Assert.AreEqual(0f, EvalDeltaF(0.4f, 0.8f, 0f), 1e-6f);
            Assert.AreEqual(0f, EvalDeltaU(0.4f, 0.8f, 0f), 1e-6f);
            Assert.AreEqual(0f, EvalDeltaF(0f, 0.8f, 1f), 1e-6f);
            Assert.Greater(EvalDeltaF(0.3f, 0.8f, 1f), 0.2f);
        }
        finally
        {
            Object.DestroyImmediate(nearMesh);
            Object.DestroyImmediate(farMesh);
        }
    }

    [Test]
    public void LushStage4_IndirectDrawBoundsSafety_PartialCancelAndMiddleEmptyBlockReclaim()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        BladeType sp = new BladeType("SafetyBlade", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
        GrassLodSettings lod9 = new GrassLodSettings();
        lod9.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 250f, nearMultiplier: 3.0f);

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GameObject camGo = new GameObject("BoundsSafetyCam");
        try
        {
            // Bloco pequeno de 4096 instâncias para forçar múltiplos blocos e testar bloco vazio intermediário
            Assert.IsTrue(renderer.Initialize(
                new[] { sp }, null, 16L * 1024L * 1024L, blockCapacityInstances: 4096,
                requestedFormat: GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod9));

            // Aloca 3 blocos (3000 instâncias em cada -> 3 blocos separados)
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(CreateDummySamples(3000), new Bounds(Vector3.zero, Vector3.one * 4f), Vector3.zero, 0.7f, false, out var h0));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(CreateDummySamples(3000), new Bounds(new Vector3(10f, 0f, 0f), Vector3.one * 4f), Vector3.zero, 0.7f, false, out var h1));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(CreateDummySamples(3000), new Bounds(new Vector3(20f, 0f, 0f), Vector3.one * 4f), Vector3.zero, 0.7f, false, out var h2));
            Assert.AreEqual(3, renderer.BlockCount);

            // 1. Fração residente de 300% NUNCA pode gerar comando desenhando > ReservedCapacity
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = Vector3.zero;
            GrassCullingStats stats = default;
            renderer.RenderVisibleChunks(cam, false, 250f, false, 0f, new Bounds(Vector3.zero, Vector3.one * 500f), ref stats, lod9, useDynamicDensityPrefixLod: true);

            var cmds = new GraphicsBuffer.IndirectDrawIndexedArgs[8];
            int cmdCount = renderer.CopyLastBlockCommands(h0.BlockIndex, cmds);
            Assert.AreEqual(1, cmdCount);
            Assert.LessOrEqual((int)cmds[0].instanceCount, h0.ReservedCapacity, "Comando indireto nunca pode exceder a reserva do chunk mesmo em faixa de 300%.");
            Assert.LessOrEqual((int)(cmds[0].startInstance + cmds[0].instanceCount), 4096, "Leitura da GPU nunca pode ultrapassar a capacidade do bloco.");

            // 2. Libera bloco intermediário (h1) -> MiddleEmptyBlockCount == 1 -> reclamação libera VRAM preservando h0 e h2!
            renderer.ReleaseChunk(ref h1);
            Assert.AreEqual(1, renderer.MiddleEmptyBlockCount, "Bloco intermediário vazio deve ser detectado pela telemetria.");
            long allocBeforeReclaim = renderer.TotalAllocatedInstanceBufferBytes;
            int reclaimed = renderer.TryReclaimEmptyBlocksUnderPressure();
            Assert.AreEqual(1, reclaimed);
            Assert.AreEqual(0, renderer.MiddleEmptyBlockCount, "Compactação sob pressão deve liberar bloco vazio intermediário.");
            Assert.Less(renderer.TotalAllocatedInstanceBufferBytes, allocBeforeReclaim);
            Assert.AreEqual(2, renderer.BlockCount);

            // Confirma que h0 e h2 continuam 100% válidos e desenháveis após liberação do bloco intermediário
            renderer.RenderVisibleChunks(cam, false, 250f, false, 0f, new Bounds(Vector3.zero, Vector3.one * 500f), ref stats, lod9, useDynamicDensityPrefixLod: false);
            Assert.AreEqual(6000, renderer.LastDrawnInstanceCount);

            // 3. Cancelamento parcial devolve integralmente a reserva sem vazar instâncias
            Assert.IsTrue(renderer.TryReserveChunkSlot(500, new Bounds(Vector3.zero, Vector3.one * 4f), Vector3.zero, out var partialHandle));
            renderer.UploadChunkSlice(in partialHandle, CreateDummySamples(500), 0, 200, Vector3.zero, 0.7f, false);
            renderer.CancelReservedChunk(ref partialHandle);
            Assert.IsFalse(partialHandle.IsValid);
            Assert.AreEqual(6000, renderer.ResidentInstanceCount);

            renderer.ReleaseChunk(ref h0);
            renderer.ReleaseChunk(ref h2);
        }
        finally
        {
            renderer.Dispose();
            Object.DestroyImmediate(camGo);
        }
    }

    [Test]
    public void LushStage5_LushPresetReversible_LiveParamsDoNotResampleAndZeroSteadyStateAllocs()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);

        try
        {
            GrassGenerationController ctrl = AddLegacyController(terrainGo);
            ctrl.BladeTypesList.Clear();
            BladeType bt = new BladeType("LushCtrlSp", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.03f, 0.5f), new BladeSegment(0.01f, 0.3f) });
            bt.ClumpSettings.RootFill.MaxFillBlades = 7;
            ctrl.BladeTypesList.Add(bt);

            // Cena antiga / recém-aberta mantém padrão legado sem disparar geração automática
            Assert.AreEqual(GrassRenderingMode.ChunkMeshes, ctrl.RenderingMode);
            Assert.AreEqual(GrassDistributionVersion.LegacyV1, ctrl.DistributionVersion);
            Assert.IsFalse(ctrl.HasGeneratedField);

            float origBudget = ctrl.MemoryBudgetMiB;
            bool origWidth = ctrl.WidthCompensationEnabled;
            float origCurve = ctrl.BladeCurvatureStrength;
            int origFill = ctrl.BladeTypesList[0].ClumpSettings.RootFill.MaxFillBlades;

            // Aplica preset Campo exuberante a 205 m (mantendo 7 folhas curtas iniciais)
            ctrl.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 3.0f, budgetMiB: 256f);
            Assert.AreEqual(GrassDistributionVersion.ProgressiveV2, ctrl.DistributionVersion);
            Assert.AreEqual(9, ctrl.LodSettings.ActiveBandCount);
            Assert.AreEqual(256f, ctrl.MemoryBudgetMiB, 0.01f);
            Assert.IsTrue(ctrl.WidthCompensationEnabled);
            Assert.Greater(ctrl.BladeCurvatureStrength, 0f);
            Assert.AreEqual(7, ctrl.BladeTypesList[0].ClumpSettings.RootFill.MaxFillBlades, "Preset inicial deve manter as 7 folhas curtas anteriores.");

            // Alterações ao vivo (curvatura e largura) NÃO alteram hash de reamostragem
            int hashBeforeLive = ctrl.ComputeGenerationConfigHash();
            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(ctrl);
            so.FindProperty("_bladeCurvatureStrength").floatValue = 0.5f;
            so.FindProperty("_maxWidthMultiplier").floatValue = 2.0f;
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.AreEqual(hashBeforeLive, ctrl.ComputeGenerationConfigHash(), "Alterações ao vivo de largura e curvatura não devem exigir reamostragem.");

            // Escala para 255 m (alcance experimental de 250 m + 5 m de culling)
            ctrl.ScaleRangeToStep(255f);
            Assert.AreEqual(255f, ctrl.MaxRenderDistance, 0.01f);
            Assert.AreEqual(250f, ctrl.DistanceFadeEnd, 0.01f);
            Assert.LessOrEqual(ctrl.ColorBlendEnd, ctrl.DistanceFadeEnd);
            Assert.Less(ctrl.StreamingPreloadRadius, ctrl.StreamingUnloadRadius);

            // Reverte integralmente todos os campos ao estado anterior
            Assert.IsTrue(ctrl.RestorePreviousPreset());
            Assert.AreEqual(GrassRenderingMode.ChunkMeshes, ctrl.RenderingMode);
            Assert.AreEqual(GrassDistributionVersion.LegacyV1, ctrl.DistributionVersion);
            Assert.AreEqual(origBudget, ctrl.MemoryBudgetMiB, 0.01f);
            Assert.AreEqual(origWidth, ctrl.WidthCompensationEnabled);
            Assert.AreEqual(origCurve, ctrl.BladeCurvatureStrength, 1e-4f);
            Assert.AreEqual(origFill, ctrl.BladeTypesList[0].ClumpSettings.RootFill.MaxFillBlades);
            Assert.AreEqual(5, ctrl.LodSettings.ActiveBandCount);

            // Zero alocações recorrentes no RenderVisibleChunks com 9 faixas + camada base + enriquecimento
            if (GrassIndirectRenderer.IsPlatformSupported())
            {
                GrassLodSettings lod9 = new GrassLodSettings();
                lod9.ApplyPreset(GrassLodPreset.LushField9Bands, 250f, 3.0f);
                GrassIndirectRenderer ind = new GrassIndirectRenderer();
                GameObject camGo = new GameObject("ZeroAllocLushCam");
                try
                {
                    Assert.IsTrue(ind.Initialize(new[] { bt }, null, 16L * 1024L * 1024L, 4096, GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod9));
                    Assert.IsTrue(ind.TryReserveChunkSlot(100, new Bounds(Vector3.zero, Vector3.one * 8f), Vector3.zero, out var baseH, 0, isEnrichmentLayer: false));
                    ind.UploadChunkSlice(in baseH, CreateDummySamples(100), 0, 100, Vector3.zero, 0.7f, false);
                    ind.CommitReservedChunk(in baseH);

                    Assert.IsTrue(ind.TryReserveChunkSlot(50, new Bounds(Vector3.zero, Vector3.one * 4f), Vector3.zero, out var enH, 0, isEnrichmentLayer: true));
                    ind.UploadChunkSlice(in enH, CreateDummySamples(50), 0, 50, Vector3.zero, 0.7f, false);
                    ind.CommitReservedChunk(in enH);

                    Camera cam = camGo.AddComponent<Camera>();
                    cam.transform.position = new Vector3(0f, 1f, -3f);
                    GrassCullingStats st = default;
                    // Warm-up
                    ind.RenderVisibleChunks(cam, true, 255f, true, 2f, new Bounds(Vector3.zero, Vector3.one * 500f), ref st, lod9);

                    long beforeAlloc = System.GC.GetAllocatedBytesForCurrentThread();
                    for (int f = 0; f < 10; f++)
                    {
                        ind.RenderVisibleChunks(cam, true, 255f, true, 2f, new Bounds(Vector3.zero, Vector3.one * 500f), ref st, lod9);
                    }
                    long allocBytes = System.GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;
                    Assert.AreEqual(0L, allocBytes, $"RenderVisibleChunks com 9 faixas e camadas de enriquecimento não deve alocar no GC (alocou {allocBytes} B).");

                    ind.ReleaseChunk(ref baseH);
                    ind.ReleaseChunk(ref enH);
                }
                finally
                {
                    ind.Dispose();
                    Object.DestroyImmediate(camGo);
                }
            }
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint01_RecoverDisabledChunkRenderer_PreservesExactMeshWorldBoundsAndCornerVisibility()
    {
        GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
        GameObject chunkGo = new GameObject("GrassChunk_Disabled_64");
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
            new Vector4(-32f, 0f, -32f, 0.25f),
            new Vector4(32f, 0f, -32f, 0.50f),
            new Vector4(32f, 0f, 32f, 0.75f),
            new Vector4(-32f, 0f, 32f, 0.90f)
        });
        m.RecalculateBounds();

        MeshFilter mf = chunkGo.AddComponent<MeshFilter>();
        mf.sharedMesh = m;
        MeshRenderer mr = chunkGo.AddComponent<MeshRenderer>();
        mr.enabled = false; // Unity retorna renderer.bounds com size=(0,0,0) quando enabled==false!

        GameObject camGo = new GameObject("DisabledRecoverCam");
        Camera cam = camGo.AddComponent<Camera>();
        // Quina em (68, 0, 68) fica a 88 m (<= 95 m), enquanto o centro (100, 0, 100) está a ~124 m (> 95 m)
        camGo.transform.position = new Vector3(68f, 0f, -20f);
        camGo.transform.LookAt(new Vector3(100f, 0f, 100f));

        try
        {
            GrassCullingSystem culling = new GrassCullingSystem();
            List<GrassChunk> recovered = new List<GrassChunk>();
            int count = culling.RecoverChunksFromContainer(container.transform, recovered, out bool hasLegacy);

            Assert.AreEqual(1, count);
            Assert.IsFalse(hasLegacy);
            Assert.AreEqual(64f, recovered[0].ChunkBounds.size.x, 0.01f, "Bounds recuperados devem vir da mesh mesmo com MeshRenderer desabilitado.");
            Assert.AreEqual(64f, recovered[0].ChunkBounds.size.z, 0.01f);

            culling.UpdateCulling(recovered, cam, useDistanceCulling: true, maxRenderDistance: 95f, useFrustumCulling: false, frustumPadding: 2f);
            Assert.IsTrue(mr.enabled, "Chunk recuperado com renderer desabilitado não pode desaparecer prematuramente na quina.");
        }
        finally
        {
            Object.DestroyImmediate(m);
            Object.DestroyImmediate(container);
            Object.DestroyImmediate(camGo);
        }
    }

    [Test]
    public void Sprint01_GpuColorMapBake_MatchesCpuSamplerAcrossQuadrantsTileSizeOffsetAndMixedWeights()
    {
        TerrainData td = new TerrainData
        {
            heightmapResolution = 33,
            alphamapResolution = 32,
            size = new Vector3(64f, 10f, 64f)
        };

        Texture2D MakeTex(Color c)
        {
            Texture2D t = new Texture2D(4, 4, TextureFormat.RGBA32, false, false);
            Color[] px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
            t.Apply(false, false);
            return t;
        }

        Texture2D t0 = MakeTex(new Color(0.85f, 0.15f, 0.15f, 1f)); // Vermelho
        Texture2D t1 = MakeTex(new Color(0.15f, 0.80f, 0.20f, 1f)); // Verde
        Texture2D t2 = MakeTex(new Color(0.15f, 0.25f, 0.85f, 1f)); // Azul
        Texture2D t3 = MakeTex(new Color(0.90f, 0.82f, 0.15f, 1f)); // Amarelo

        TerrainLayer l0 = new TerrainLayer { diffuseTexture = t0, tileSize = new Vector2(4f, 6f), tileOffset = new Vector2(1f, 2f), diffuseRemapMin = Vector4.zero, diffuseRemapMax = Vector4.one };
        TerrainLayer l1 = new TerrainLayer { diffuseTexture = t1, tileSize = new Vector2(8f, 3f), tileOffset = new Vector2(2f, 0.5f), diffuseRemapMin = Vector4.zero, diffuseRemapMax = Vector4.one };
        TerrainLayer l2 = new TerrainLayer { diffuseTexture = t2, tileSize = new Vector2(5f, 5f), tileOffset = new Vector2(0.5f, 1.5f), diffuseRemapMin = Vector4.zero, diffuseRemapMax = Vector4.one };
        TerrainLayer l3 = new TerrainLayer { diffuseTexture = t3, tileSize = new Vector2(12f, 7f), tileOffset = new Vector2(3f, 2.5f), diffuseRemapMin = Vector4.zero, diffuseRemapMax = Vector4.one };
        td.terrainLayers = new[] { l0, l1, l2, l3 };

        float[,,] alphas = new float[32, 32, 4];
        for (int z = 0; z < 32; z++)
        {
            for (int x = 0; x < 32; x++)
            {
                if (x >= 14 && x <= 17 && z >= 14 && z <= 17)
                {
                    // Zona central com pesos mistos (25% cada camada)
                    alphas[z, x, 0] = 0.25f;
                    alphas[z, x, 1] = 0.25f;
                    alphas[z, x, 2] = 0.25f;
                    alphas[z, x, 3] = 0.25f;
                }
                else if (x < 16 && z < 16) alphas[z, x, 0] = 1f;
                else if (x >= 16 && z < 16) alphas[z, x, 1] = 1f;
                else if (x < 16 && z >= 16) alphas[z, x, 2] = 1f;
                else alphas[z, x, 3] = 1f;
            }
        }
        td.SetAlphamaps(0, 0, alphas);

        Vector3 displacedOrigin = new Vector3(-200f, 45f, 180f);
        GameObject terrainGo = new GameObject("Sprint01ColorBakeTerrain");
        terrainGo.transform.position = displacedOrigin;
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;
        Texture2D baked = null;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            baked = TerrainColorMapGenerator.BakeColorMap(terrain, 128, generateMipmaps: false);
            Assert.IsNotNull(baked);

            Vector2[] probeUVs =
            {
                new Vector2(0.2f, 0.2f), // Quadrante 0 (vermelho)
                new Vector2(0.8f, 0.2f), // Quadrante 1 (verde)
                new Vector2(0.2f, 0.8f), // Quadrante 2 (azul)
                new Vector2(0.8f, 0.8f), // Quadrante 3 (amarelo)
                new Vector2(0.5f, 0.5f)  // Centro com pesos mistos 25% cada
            };

            foreach (Vector2 uv in probeUVs)
            {
                Vector3 worldPos = displacedOrigin + new Vector3(uv.x * 64f, 0f, uv.y * 64f);
                Color cpu = proc.SampleTerrainColor(worldPos);
                Color gpu = baked.GetPixelBilinear(uv.x, uv.y);

                Assert.AreEqual(cpu.r, gpu.r, 0.07f, $"Divergência R em UV={uv}: CPU={cpu} vs GPU={gpu}.");
                Assert.AreEqual(cpu.g, gpu.g, 0.07f, $"Divergência G em UV={uv}: CPU={cpu} vs GPU={gpu}.");
                Assert.AreEqual(cpu.b, gpu.b, 0.07f, $"Divergência B em UV={uv}: CPU={cpu} vs GPU={gpu}.");
            }
        }
        finally
        {
            if (baked != null) Object.DestroyImmediate(baked);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(l0);
            Object.DestroyImmediate(l1);
            Object.DestroyImmediate(l2);
            Object.DestroyImmediate(l3);
            Object.DestroyImmediate(t0);
            Object.DestroyImmediate(t1);
            Object.DestroyImmediate(t2);
            Object.DestroyImmediate(t3);
        }
    }

    [Test]
    public void Sprint01_DisplacedSlopedTerrain_UV1RootsTransformToExactSurfaceHeight()
    {
        Vector3 origin = new Vector3(-150f, 42.5f, 310f);
        CreateTestTerrain(origin, new Vector3(64f, 15f, 64f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);

        // Aplica rampa + ondulação para garantir alturas variáveis em Y
        float[,] heights = new float[33, 33];
        for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++)
                heights[z, x] = Mathf.Clamp01(0.15f + 0.35f * (x / 32f) + 0.15f * Mathf.Sin((z / 32f) * Mathf.PI));
        td.SetHeights(0, 0, heights);

        GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
        container.transform.SetParent(terrainGo.transform, false);
        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            BladeType bt = new BladeType("SlopedRootBlade", new Vector2(0.06f, 0.8f), 5f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, mat);
            List<GrassChunk> chunks = builder.BuildGrassChunksList(
                chunkSize: 32,
                grassDensity: 1,
                leafDispersion: 0.3f,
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
                randomSeed: 4040
            );

            Assert.Greater(chunks.Count, 0);

            List<Vector4> uv1 = new List<Vector4>();
            float maxYError = 0f;
            int totalVerified = 0;

            for (int c = 0; c < chunks.Count; c++)
            {
                Mesh mesh = chunks[c].ChunkMeshFilter.sharedMesh;
                Transform tr = chunks[c].ChunkGameObject.transform;
                mesh.GetUVs(1, uv1);

                for (int i = 0; i < uv1.Count; i += 7)
                {
                    Vector3 worldRoot = tr.TransformPoint(new Vector3(uv1[i].x, uv1[i].y, uv1[i].z));
                    float surfaceY = terrain.SampleHeight(worldRoot) + origin.y;
                    float err = Mathf.Abs(worldRoot.y - surfaceY);
                    if (err > maxYError) maxYError = err;
                    totalVerified++;
                }
            }

            Assert.Greater(totalVerified, 100);
            Assert.Less(maxYError, 0.01f, $"Erro máximo vertical das raízes UV1 no terreno deslocado com relevo deve ser < 1 cm (obtido {maxYError:F4} m).");
        }
        finally
        {
            Object.DestroyImmediate(mat);
            Object.DestroyImmediate(container);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint01_StreamingQueueDrain_CachedHeightmapParityAndZeroGapTeleport()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        Vector3 origin = new Vector3(-40f, 12f, 20f);
        CreateTestTerrain(origin, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);

        // Terreno totalmente apto + relevo ondulado para testar paridade do heightmap em cache
        float[,] heights = new float[33, 33];
        for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++)
                heights[z, x] = Mathf.Clamp01(0.2f + 0.25f * (x / 32f) + 0.15f * Mathf.Sin((z / 32f) * Mathf.PI));
        td.SetHeights(0, 0, heights);

        float[,,] alphas = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++)
                alphas[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, alphas);

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            // 1. Paridade entre cache de heightmap e Terrain.SampleHeight (< 1 mm)
            for (int i = 0; i < 20; i++)
            {
                Vector3 wp = origin + new Vector3(i * 6.2f + 0.37f, 0f, (i * 11.3f) % 125f + 0.41f);
                float cachedY = proc.GetSampledHeight(wp);
                float nativeY = terrain.SampleHeight(wp) + origin.y;
                Assert.AreEqual(nativeY, cachedY, 0.002f, $"Cache de heightmap divergiu de SampleHeight em {wp}.");
            }

            BladeType sp = new BladeType("DrainSp", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.02f, 0.5f) });
            sp.ClumpSettings.BladesPerClump = 5;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 20f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.9f,
                MaxScaleMultiplier = 1.1f,
                HasTerrainColorMap = true,
                Seed = 1337
            };

            GrassLodSettings lod9 = new GrassLodSettings();
            lod9.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 120f, nearMultiplier: 2.0f);

            Assert.IsTrue(renderer.Initialize(
                new[] { sp }, null, 64L * 1024L * 1024L, 16384,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod9));

            GrassDistributionSampler sampler = new GrassDistributionSampler(
                proc, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, new List<BladeType> { sp }, settings);
            GrassStreamingManager streaming = new GrassStreamingManager();
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 0.5f);

            // 2. Fila deve esvaziar completamente até 0
            Vector3 startPos = origin + new Vector3(16f, 1.6f, 16f);
            for (int f = 0; f < 120 && (f == 0 || streaming.PendingRequestCount > 0); f++)
            {
                streaming.UpdateStreaming(startPos, 64f, 80f, 96f, 4f, 4L * 1024L * 1024L, 0.7f, false, lod9,
                    GrassDistanceMetric.Distance3D, enableNearSubcells: true, nearSubcell4mRadius: 12f, nearSubcell8mRadius: 28f);
            }
            Assert.AreEqual(0, streaming.PendingRequestCount, "Fila de streaming deve estabilizar e zerar completamente.");

            // 3. Movimento curto dentro da faixa de 100% base NÃO deve reamostrar chunks base cujo multiplicador não mudou
            streaming.UpdateStreaming(startPos + new Vector3(1f, 0f, 1f), 64f, 80f, 96f, 2f, 4L * 1024L * 1024L, 0.7f, false, lod9,
                GrassDistanceMetric.Distance3D, enableNearSubcells: false);
            Assert.AreEqual(0, streaming.LastFrameLoadedChunks, "Chunks base residentes em 100% não devem ser reconstruídos ao apenas trocar faixa geométrica.");

            // 4. Teleporte (> 75% de drawDistance) deve entregar cobertura leve já no 1º frame (sem lacuna de 0 folhas)
            Vector3 teleportPos = origin + new Vector3(110f, 1.6f, 110f);
            streaming.UpdateStreaming(teleportPos, 64f, 80f, 96f, 2f, 4L * 1024L * 1024L, 0.7f, false, lod9,
                GrassDistanceMetric.Distance3D, enableNearSubcells: true, nearSubcell4mRadius: 12f, nearSubcell8mRadius: 28f);
            Assert.Greater(streaming.LastFrameLoadedChunks, 0, "Teleporte deve carregar imediatamente ao menos 1 chunk base leve no próprio frame.");
            Assert.Greater(renderer.ResidentInstanceCount, 0);
        }
        finally
        {
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint02_LegacyMeshesWithoutUV1_DisablesFadeInPropertyBlockAndMaterial()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out var terrainGo, out _, out var td, out var l0, out var l1);
        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        Mesh legacyMesh = new Mesh();

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();

            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var matField = typeof(GrassGenerationController).GetField("_grassMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fadeField = typeof(GrassGenerationController).GetField("_isDistanceFadeEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            modeField.SetValue(ctrl, GrassRenderingMode.ChunkMeshes);
            matField.SetValue(ctrl, mat);
            fadeField.SetValue(ctrl, true);

            // Monta chunk legado SEM UV1 em GrassContainer
            GameObject container = new GameObject(GrassGenerationController.GrassContainerName);
            container.transform.SetParent(terrainGo.transform, false);
            GameObject chunkGo = new GameObject("GrassChunk_0_0");
            chunkGo.transform.SetParent(container.transform, false);

            legacyMesh.SetVertices(new[] { Vector3.zero, Vector3.right, Vector3.up });
            legacyMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            legacyMesh.RecalculateBounds();
            chunkGo.AddComponent<MeshFilter>().sharedMesh = legacyMesh;
            chunkGo.AddComponent<MeshRenderer>().sharedMaterial = mat;

            int recovered = ctrl.RecoverExistingChunksIfNeeded();
            Assert.AreEqual(1, recovered);
            Assert.IsTrue(ctrl.HasLegacyMeshesWithoutUV1, "Mesh sem UV1 deve ativar diagnóstico HasLegacyMeshesWithoutUV1.");

            ctrl.SyncShaderProperties();

            int fadeId = Shader.PropertyToID("_DistanceFadeEnabled");
            Assert.AreEqual(0f, ctrl.ActiveTerrainPropertyBlock.GetFloat(fadeId), 1e-4f,
                "Quando há meshes legadas sem UV1, o MaterialPropertyBlock deve forçar _DistanceFadeEnabled=0 para evitar colapso para a origem.");

            // Após regenerar com UV1 válida, diagnóstico limpa e fade volta a 1
            ctrl.GenerateGrass();
            Assert.IsFalse(ctrl.HasLegacyMeshesWithoutUV1, "Após regeneração com UV1, alerta de malha legada deve limpar.");
            Assert.AreEqual(1f, ctrl.ActiveTerrainPropertyBlock.GetFloat(fadeId), 1e-4f,
                "Após regeneração válida, _DistanceFadeEnabled deve voltar a 1.");
        }
        finally
        {
            Object.DestroyImmediate(legacyMesh);
            Object.DestroyImmediate(mat);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint02_ColorMapMismatch_DetectsSwitchAndPreventsDoubleDarkening()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out var terrainGo, out _, out var td, out var l0, out var l1);
        Texture2D colorMap = new Texture2D(4, 4, TextureFormat.RGBA32, false, false);
        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();

            var modeField = typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var matField = typeof(GrassGenerationController).GetField("_grassMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var cmField = typeof(GrassGenerationController).GetField("_terrainColorMap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            modeField.SetValue(ctrl, GrassRenderingMode.ChunkMeshes);
            matField.SetValue(ctrl, mat);
            cmField.SetValue(ctrl, null);

            // 1. Gera SEM TerrainColorMap -> vértices recebem cor gravada (baked)
            ctrl.GenerateGrass();
            Assert.IsFalse(ctrl.HasColorMapMismatch);
            Assert.IsTrue(ctrl.MeshHasBakedTerrainColor);

            // 2. Atribui TerrainColorMap depois da geração -> detecta mismatch e mantém _MeshHasBakedTerrainColor=1 para evitar escurecimento duplicado
            cmField.SetValue(ctrl, colorMap);
            ctrl.SyncShaderProperties();

            Assert.IsTrue(ctrl.HasColorMapMismatch, "Troca de TerrainColorMap após geração deve sinalizar HasColorMapMismatch.");
            Assert.AreEqual(1f, ctrl.ActiveTerrainPropertyBlock.GetFloat(Shader.PropertyToID("_MeshHasBakedTerrainColor")), 1e-4f,
                "Shader deve receber _MeshHasBakedTerrainColor=1 para não multiplicar cor do solo duas vezes.");

            // 3. Regenera COM TerrainColorMap -> limpa mismatch e marca vértices neutros (_MeshHasBakedTerrainColor=0)
            ctrl.GenerateGrass();
            Assert.IsFalse(ctrl.HasColorMapMismatch);
            Assert.IsFalse(ctrl.MeshHasBakedTerrainColor);
            Assert.AreEqual(0f, ctrl.ActiveTerrainPropertyBlock.GetFloat(Shader.PropertyToID("_MeshHasBakedTerrainColor")), 1e-4f);
        }
        finally
        {
            Object.DestroyImmediate(colorMap);
            Object.DestroyImmediate(mat);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint02_ShaderGraphGpu_FadeRootAnchor_ElevatedCamera3DvsXZ_AndNoDoubleDarkening()
    {
        Material baseMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/M_Grass.mat");
        Assert.IsNotNull(baseMat, "Assets/Shaders/M_Grass.mat deve existir.");

        Material mat = new Material(baseMat);
        Texture2D solidGreenMap = new Texture2D(4, 4, TextureFormat.RGBA32, false, false);
        Texture2D solidSlopedNormal = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
        Color mapColor = new Color(0.25f, 0.72f, 0.20f, 1f);
        Vector3 slopedN = new Vector3(0.5f, 0.8660254f, 0f).normalized;
        Color encodedN = new Color(slopedN.x * 0.5f + 0.5f, slopedN.y * 0.5f + 0.5f, slopedN.z * 0.5f + 0.5f, 1f);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
            {
                solidGreenMap.SetPixel(x, y, mapColor);
                solidSlopedNormal.SetPixel(x, y, encodedN);
            }
        solidGreenMap.Apply(false, false);
        solidSlopedNormal.Apply(false, false);

        GameObject go = new GameObject("Sprint02_GpuQuad");
        GameObject camGo = new GameObject("Sprint02_GpuCam");
        Mesh quadMesh = new Mesh();
        RenderTexture rt = null;
        Texture2D readback = null;

        try
        {
            // Constrói 1 "folha" larga (4×4 m) centrada na origem com raiz UV1 = (0, 0, 0, 0.5) e height01 em VertexColor.a
            quadMesh.SetVertices(new[]
            {
                new Vector3(-2f, 0f, 0f),
                new Vector3( 2f, 0f, 0f),
                new Vector3( 2f, 4f, 0f),
                new Vector3(-2f, 4f, 0f)
            });
            quadMesh.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            quadMesh.SetColors(new[]
            {
                new Color(1f, 1f, 1f, 0f),
                new Color(1f, 1f, 1f, 0f),
                new Color(1f, 1f, 1f, 1f),
                new Color(1f, 1f, 1f, 1f)
            });
            quadMesh.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            quadMesh.SetUVs(1, new[]
            {
                new Vector4(0f, 0f, 0f, 0.5f),
                new Vector4(0f, 0f, 0f, 0.5f),
                new Vector4(0f, 0f, 0f, 0.5f),
                new Vector4(0f, 0f, 0f, 0.5f)
            });
            quadMesh.SetUVs(2, new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero });
            quadMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            quadMesh.RecalculateBounds();

            go.transform.position = Vector3.zero;
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;

            // Configura M_Grass em modo unlit debug (DebugMode=8 -> cor final exata sem dependência de luz) e sem vento/interação
            mat.SetFloat("_WindStrength", 0f);
            mat.SetVector("_WindParams", Vector4.zero);
            mat.SetVector("_InteractionPos", new Vector4(0f, -1e6f, 0f, 0f));
            mat.SetFloat("_InteractionRadius", 3f);
            mat.SetTexture("_TerrainColorMap", solidGreenMap);
            mat.SetFloat("_HasTerrainColorMap", 1f);
            mat.SetTexture("_TerrainNormalMap", solidSlopedNormal);
            mat.SetFloat("_HasTerrainNormalMap", 1f);
            mat.SetVector("_TerrainWorldPosition", new Vector4(-50f, 0f, -50f, 0f));
            mat.SetVector("_TerrainWorldSize", new Vector4(100f, 50f, 100f, 0f));
            mat.SetFloat("_ColorSourceMode", 0f); // Legado para testar anti-escurecimento duplicado
            mat.SetFloat("_MeshHasBakedTerrainColor", 0f);
            mat.SetFloat("_RootBlendStrength", 0f);
            mat.SetFloat("_ColorBlendStart", 30f);
            mat.SetFloat("_ColorBlendEnd", 90f);
            mat.SetFloat("_DistanceColorBlendStrength", 1f);
            mat.SetFloat("_RootNormalBlendStrength", 0.6f);
            mat.SetFloat("_DistanceNormalBlendStrength", 1f);
            mat.SetFloat("_DistanceFadeStart", 50f);
            mat.SetFloat("_DistanceFadeEnd", 70f);
            mat.SetFloat("_DistanceFadeVariation", 0f);
            mat.SetFloat("_UseHorizontalDistanceMetric", 0f);
            mat.SetFloat("_DebugVisualizationMode", 8f);

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.fieldOfView = 40f;
            cam.farClipPlane = 300f;
            rt = new RenderTexture(128, 128, 16, RenderTextureFormat.ARGB32);
            readback = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            cam.targetTexture = rt;

            int RenderAndCountLit(out Color avgColor)
            {
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                readback.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
                readback.Apply(false, false);
                RenderTexture.active = prev;

                int lit = 0;
                Vector3 sum = Vector3.zero;
                for (int y = 0; y < 128; y++)
                {
                    for (int x = 0; x < 128; x++)
                    {
                        Color c = readback.GetPixel(x, y);
                        if (c.r > 0.04f || c.g > 0.04f || c.b > 0.04f)
                        {
                            lit++;
                            sum += new Vector3(c.r, c.g, c.b);
                        }
                    }
                }
                avgColor = lit > 0 ? new Color(sum.x / lit, sum.y / lit, sum.z / lit, 1f) : Color.black;
                return lit;
            }

            // 1. Fase 5: A 75 m (> FadeEnd=70 m), Fade OFF desenha a folha; Fade ON colapsa totalmente na raiz
            camGo.transform.position = new Vector3(0f, 2f, -75f);
            camGo.transform.LookAt(new Vector3(0f, 2f, 0f));

            mat.SetFloat("_DistanceFadeEnabled", 0f);
            int litFadeOff = RenderAndCountLit(out _);
            mat.SetFloat("_DistanceFadeEnabled", 1f);
            int litFadeOn = RenderAndCountLit(out _);

            Assert.Greater(litFadeOff, 12, "Com fade desligado a 75 m, o Shader Graph deve renderizar a folha.");
            Assert.AreEqual(0, litFadeOn, "Com fade ligado além de DistanceFadeEnd (75 m > 70 m), a folha deve colapsar completamente na raiz.");

            // 2. Fase 5 (câmera elevada): Y=+80 m, Z=-10 m (dist3D=80,6 m > 70 m; distXZ=10 m < 50 m)
            camGo.transform.position = new Vector3(0f, 80f, -10f);
            camGo.transform.LookAt(new Vector3(0f, 1f, 0f));

            mat.SetFloat("_DistanceFadeEnabled", 1f);
            mat.SetFloat("_UseHorizontalDistanceMetric", 0f);
            int litElevated3D = RenderAndCountLit(out _);

            mat.SetFloat("_UseHorizontalDistanceMetric", 1f);
            int litElevatedXZ = RenderAndCountLit(out _);

            Assert.AreEqual(0, litElevated3D, "Com câmera elevada a 80 m em métrica 3D, a folha além de FadeEnd deve colapsar.");
            Assert.Greater(litElevatedXZ, 8, "Com câmera elevada em métrica HorizontalXZ (distXZ=10 m), a folha deve permanecer visível.");

            // 3. Fase 6 (sem escurecimento duplicado na GPU): malha neutra vs malha com cor gravada + TerrainColorMap
            camGo.transform.position = new Vector3(0f, 2f, -12f);
            camGo.transform.LookAt(new Vector3(0f, 2f, 0f));
            mat.SetFloat("_UseHorizontalDistanceMetric", 0f);
            mat.SetFloat("_DistanceFadeEnabled", 0f);

            mat.SetFloat("_MeshHasBakedTerrainColor", 0f);
            int litNeutral = RenderAndCountLit(out Color avgNeutral);
            Assert.Greater(litNeutral, 100);

            // Grava mapColor nos vértices da malha (em espaço Linear compatível com Color32 sRGB -> GPU em projetos Linear) e ativa _MeshHasBakedTerrainColor=1
            Color bakedVertColor = QualitySettings.activeColorSpace == ColorSpace.Linear ? mapColor.linear : mapColor;
            quadMesh.SetColors(new[]
            {
                new Color(bakedVertColor.r, bakedVertColor.g, bakedVertColor.b, 0f),
                new Color(bakedVertColor.r, bakedVertColor.g, bakedVertColor.b, 0f),
                new Color(bakedVertColor.r, bakedVertColor.g, bakedVertColor.b, 1f),
                new Color(bakedVertColor.r, bakedVertColor.g, bakedVertColor.b, 1f)
            });
            mat.SetFloat("_MeshHasBakedTerrainColor", 1f);
            int litBakedSafe = RenderAndCountLit(out Color avgBakedSafe);
            Assert.Greater(litBakedSafe, 100);
            Assert.AreEqual(avgNeutral.g, avgBakedSafe.g, 0.08f,
                $"Não pode haver escurecimento duplicado na GPU (neutro.g={avgNeutral.g:F3} vs bakedSafe.g={avgBakedSafe.g:F3}).");

            // 4. Fase 6 (Normal Blending distante na GPU via DebugMode=3): a 95 m com DistanceNormalBlendStrength=1, normal converge para slopedN
            camGo.transform.position = new Vector3(0f, 2f, -95f);
            camGo.transform.LookAt(new Vector3(0f, 2f, 0f));
            mat.SetFloat("_DebugVisualizationMode", 3f);
            int litFarNormal = RenderAndCountLit(out Color avgFarNormal);
            Assert.Greater(litFarNormal, 4, "A 95 m com fade desligado, normal em DebugMode=3 deve ser renderizada.");
            Color expectedSrgb = QualitySettings.activeColorSpace == ColorSpace.Linear ? encodedN.gamma : encodedN;
            Assert.AreEqual(expectedSrgb.r, avgFarNormal.r, 0.08f, $"Normal distante na GPU deve convergir para normal do terreno (esperado sRGB R={expectedSrgb.r:F2}, obtido {avgFarNormal.r:F2}).");
            Assert.AreEqual(expectedSrgb.g, avgFarNormal.g, 0.08f, $"Normal distante na GPU deve convergir para normal do terreno (esperado sRGB G={expectedSrgb.g:F2}, obtido {avgFarNormal.g:F2}).");
        }
        finally
        {
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(quadMesh);
            if (rt != null) Object.DestroyImmediate(rt);
            if (readback != null) Object.DestroyImmediate(readback);
            Object.DestroyImmediate(solidGreenMap);
            Object.DestroyImmediate(solidSlopedNormal);
            Object.DestroyImmediate(mat);
        }
    }

    [Test]
    public void Sprint03_WorldScaleNoise_IndependentOfTerrainSizeAndContinuousAcrossAdjacentTerrains()
    {
        GrassDistributionSettings worldSettings = new GrassDistributionSettings
        {
            NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
            PerlinWorldScaleMeters = 20f,
            ClumpingWorldScaleMeters = 10f,
            PerlinNoiseScale = 0.1f,
            ClumpingScale = 10f,
            MinimumAcceptableNoise = 0.25f
        };

        // 1. Mesmo ponto mundial (37.5, 42.25) em terreno de 64 m vs terreno de 512 m deve produzir score bit-a-bit idêntico
        float scoreOn64m = GrassDistributionSampler.EvaluateNoiseScore(37.5f / 64f, 42.25f / 64f, 37.5f, 42.25f, worldSettings);
        float scoreOn512m = GrassDistributionSampler.EvaluateNoiseScore(37.5f / 512f, 42.25f / 512f, 37.5f, 42.25f, worldSettings);
        Assert.AreEqual(scoreOn64m, scoreOn512m, 0f, "Em WorldMeters, o ruído Perlin+Voronoi não pode depender do tamanho do terreno.");

        // 2. Continuidade exata na costura X=128 m entre Terreno A [0..128] e Terreno B [128..256]
        float seamA = GrassDistributionSampler.EvaluateNoiseScore(1.0f, 0.5f, 128.0f, 64.0f, worldSettings);
        float seamB = GrassDistributionSampler.EvaluateNoiseScore(0.0f, 0.5f, 128.0f, 64.0f, worldSettings);
        Assert.AreEqual(seamA, seamB, 0f, "Na costura entre terrenos adjacentes, WorldMeters deve retornar valor idêntico.");

        float leftOfSeam = GrassDistributionSampler.EvaluateNoiseScore(127.95f / 128f, 0.5f, 127.95f, 64.0f, worldSettings);
        float rightOfSeam = GrassDistributionSampler.EvaluateNoiseScore(0.05f / 128f, 0.5f, 128.05f, 64.0f, worldSettings);
        Assert.Less(Mathf.Abs(leftOfSeam - rightOfSeam), 0.03f, "A transição através da fronteira entre terrenos adjacentes deve ser contínua.");

        // 3. Modo NormalizedLegacy preserva exatamente a fórmula legada (depende de u,v normalizados)
        GrassDistributionSettings legacySettings = worldSettings;
        legacySettings.NoiseSpaceMode = GrassNoiseSpaceMode.NormalizedLegacy;
        float leg64 = GrassDistributionSampler.EvaluateNoiseScore(37.5f / 64f, 42.25f / 64f, 37.5f, 42.25f, legacySettings);
        float leg512 = GrassDistributionSampler.EvaluateNoiseScore(37.5f / 512f, 42.25f / 512f, 37.5f, 42.25f, legacySettings);
        Assert.AreNotEqual(leg64, leg512, "NormalizedLegacy deve preservar o comportamento existente baseado em UV normalizado.");
    }

    [Test]
    public void Sprint03_DeterministicOrderInvariance_NormalReverseChunkSizeAndPartialInvalidation()
    {
        CreateTestTerrain(new Vector3(10f, 0f, -20f), new Vector3(64f, 8f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        Texture2D maskTex = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
                maskTex.SetPixel(x, y, Color.white);
        maskTex.Apply(false, false);

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };
            List<BladeType> species = new List<BladeType>
            {
                new BladeType("SpA", new Vector2(0.06f, 0.6f), 1f, segs),
                new BladeType("SpB", new Vector2(0.05f, 0.9f), 1f, segs)
            };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 16,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 6f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.4f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 18f,
                ClumpingWorldScaleMeters = 9f,
                DensityMap = maskTex,
                MinimumAcceptableNoise = 0.15f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.8f,
                MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, species, settings);

            List<GrassBladeSample> CollectChunks(int chunkSz, bool reverseOrder)
            {
                sampler.GetChunkGridDimensions(chunkSz, out int cxCount, out int czCount);
                List<GrassBladeSample> all = new List<GrassBladeSample>();
                List<GrassBladeSample> scratch = new List<GrassBladeSample>();
                if (!reverseOrder)
                {
                    for (int cx = 0; cx < cxCount; cx++)
                        for (int cz = 0; cz < czCount; cz++)
                        {
                            sampler.SampleChunkProgressive(cx, cz, chunkSz, 0f, 1f, scratch, out _, out _);
                            all.AddRange(scratch);
                        }
                }
                else
                {
                    for (int cx = cxCount - 1; cx >= 0; cx--)
                        for (int cz = czCount - 1; cz >= 0; cz--)
                        {
                            sampler.SampleChunkProgressive(cx, cz, chunkSz, 0f, 1f, scratch, out _, out _);
                            all.AddRange(scratch);
                        }
                }
                GrassDistributionSampler.SortSamplesByCellAndAttempt(all);
                return all;
            }

            List<GrassBladeSample> normal16 = CollectChunks(16, reverseOrder: false);
            List<GrassBladeSample> reverse16 = CollectChunks(16, reverseOrder: true);
            List<GrassBladeSample> normal32 = CollectChunks(32, reverseOrder: false);
            List<GrassBladeSample> normal8 = CollectChunks(8, reverseOrder: false);

            Assert.Greater(normal16.Count, 100, "Deve gerar amostra representativa para comparação determinística.");

            void AssertExactMatch(List<GrassBladeSample> a, List<GrassBladeSample> b, string label)
            {
                Assert.AreEqual(a.Count, b.Count, $"{label}: contagem total deve ser idêntica.");
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.AreEqual(a[i].SourceCellX, b[i].SourceCellX, $"{label}[{i}].SourceCellX");
                    Assert.AreEqual(a[i].SourceCellZ, b[i].SourceCellZ, $"{label}[{i}].SourceCellZ");
                    Assert.AreEqual(a[i].SourceAttemptIndex, b[i].SourceAttemptIndex, $"{label}[{i}].SourceAttemptIndex");
                    Assert.AreEqual(a[i].BladeTypeIndex, b[i].BladeTypeIndex, $"{label}[{i}].BladeTypeIndex");
                    Assert.AreEqual(a[i].RootWorldPosition, b[i].RootWorldPosition, $"{label}[{i}].RootWorldPosition");
                    Assert.AreEqual(a[i].YawRadians, b[i].YawRadians, 0f, $"{label}[{i}].YawRadians");
                    Assert.AreEqual(a[i].Scale, b[i].Scale, 0f, $"{label}[{i}].Scale");
                }
            }

            AssertExactMatch(normal16, reverse16, "Ordem inversa (16m)");
            AssertExactMatch(normal16, normal32, "Mudança de chunkSize (16m -> 32m)");
            AssertExactMatch(normal16, normal8, "Mudança de chunkSize (16m -> 8m)");

            // Invalidação parcial: zera apenas o quadrante superior direito da máscara [16..32)×[16..32)
            for (int y = 16; y < 32; y++)
                for (int x = 16; x < 32; x++)
                    maskTex.SetPixel(x, y, Color.black);
            maskTex.Apply(false, false);
            sampler.RefreshDensityMapCache();

            List<GrassBladeSample> afterPartialEdit = CollectChunks(16, reverseOrder: false);

            // Nenhuma planta no interior estrito da região zerada (células >= 36 em terreno 64×64)
            int insideZeroed = 0;
            for (int i = 0; i < afterPartialEdit.Count; i++)
                if (afterPartialEdit[i].SourceCellX >= 36 && afterPartialEdit[i].SourceCellZ >= 36)
                    insideZeroed++;
            Assert.AreEqual(0, insideZeroed, "Região zerada na máscara não deve conter nenhuma vegetação.");

            // Nenhuma mudança fora da região editada (quadrante inferior esquerdo [0..28)×[0..28))
            List<GrassBladeSample> beforeOutside = normal16.FindAll(s => s.SourceCellX < 28 && s.SourceCellZ < 28);
            List<GrassBladeSample> afterOutside = afterPartialEdit.FindAll(s => s.SourceCellX < 28 && s.SourceCellZ < 28);
            Assert.Greater(beforeOutside.Count, 20);
            AssertExactMatch(beforeOutside, afterOutside, "Fora da região editada");
        }
        finally
        {
            Object.DestroyImmediate(maskTex);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint03_DensityMask_ZeroFullGradientAndCoverageMapParity()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        Texture2D zeroMask = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
        Texture2D fullMask = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
        Texture2D gradMask = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float g = x / 31f;
                zeroMask.SetPixel(x, y, Color.black);
                fullMask.SetPixel(x, y, Color.white);
                gradMask.SetPixel(x, y, new Color(g, g, g, 1f));
            }
        }
        zeroMask.Apply(false, false);
        fullMask.Apply(false, false);
        gradMask.Apply(false, false);

        GrassCoverageMapGenerator.CoverageGenerationResult zeroCov = default;
        GrassCoverageMapGenerator.CoverageGenerationResult gradCov = default;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };
            List<BladeType> species = new List<BladeType> { new BladeType("MaskSp", new Vector2(0.06f, 0.7f), 5f, segs) };

            GrassDistributionSettings BuildSettings(Texture2D mask) => new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 10f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f,
                ClumpingWorldScaleMeters = 12f,
                DensityMap = mask,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 1337
            };

            List<GrassBladeSample> batchNull = new List<GrassBladeSample>();
            List<GrassBladeSample> batchFull = new List<GrassBladeSample>();
            List<GrassBladeSample> batchZero = new List<GrassBladeSample>();
            List<GrassBladeSample> batchGrad = new List<GrassBladeSample>();

            new GrassDistributionSampler(proc, layers, species, BuildSettings(null)).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchNull, out _, out _);
            new GrassDistributionSampler(proc, layers, species, BuildSettings(fullMask)).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchFull, out _, out _);
            new GrassDistributionSampler(proc, layers, species, BuildSettings(zeroMask)).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchZero, out _, out _);
            new GrassDistributionSampler(proc, layers, species, BuildSettings(gradMask)).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchGrad, out _, out _);

            // 1. Máscara nula (neutro=1) == Máscara cheia (1.0)
            Assert.Greater(batchNull.Count, 500);
            Assert.AreEqual(batchNull.Count, batchFull.Count, "Máscara cheia (1,0) deve ser idêntica ao neutro (null).");
            for (int i = 0; i < batchNull.Count; i++)
                Assert.AreEqual(batchNull[i].RootWorldPosition, batchFull[i].RootWorldPosition);

            // 2. Máscara zero == 0 plantas + Coverage Map zerado
            Assert.AreEqual(0, batchZero.Count, "Máscara zero deve gerar exatamente 0 plantas.");
            zeroCov = GrassCoverageMapGenerator.GenerateFullMaps(proc, layers, species, BuildSettings(zeroMask), resolution: 64, generateMeanColorMap: false);
            Assert.AreEqual(0f, zeroCov.AverageCoveredFraction, 1e-5f, "Mapa de cobertura com máscara zero deve ter 0% de cobertura.");

            // 3. Máscara em gradiente (0 -> 1 ao longo de X): crescimento estritamente monotônico por quartil
            int[] quartiles = new int[4];
            for (int i = 0; i < batchGrad.Count; i++)
            {
                int q = Mathf.Clamp(batchGrad[i].SourceCellX / 16, 0, 3);
                quartiles[q]++;
            }
            Assert.Less(quartiles[0], quartiles[1], $"Gradiente deve crescer do Q0 ({quartiles[0]}) para Q1 ({quartiles[1]}).");
            Assert.Less(quartiles[1], quartiles[2], $"Gradiente deve crescer do Q1 ({quartiles[1]}) para Q2 ({quartiles[2]}).");
            Assert.Less(quartiles[2], quartiles[3], $"Gradiente deve crescer do Q2 ({quartiles[2]}) para Q3 ({quartiles[3]}).");

            gradCov = GrassCoverageMapGenerator.GenerateFullMaps(proc, layers, species, BuildSettings(gradMask), resolution: 64, generateMeanColorMap: false);
            float covLeft = gradCov.CoverageMap.GetPixel(4, 32).r;
            float covMid = gradCov.CoverageMap.GetPixel(32, 32).r;
            float covRight = gradCov.CoverageMap.GetPixel(60, 32).r;
            Assert.Less(covLeft, covMid, "Coverage Map deve acompanhar o gradiente da máscara (esq < centro).");
            Assert.Less(covMid, covRight, "Coverage Map deve acompanhar o gradiente da máscara (centro < dir).");
        }
        finally
        {
            if (zeroCov.CoverageMap != null) Object.DestroyImmediate(zeroCov.CoverageMap);
            if (gradCov.CoverageMap != null) Object.DestroyImmediate(gradCov.CoverageMap);
            Object.DestroyImmediate(zeroMask);
            Object.DestroyImmediate(fullMask);
            Object.DestroyImmediate(gradMask);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint03_SharedPersistentMaterial_NotMutatedBySyncShaderProperties()
    {
        Material sharedAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/M_Grass.mat");
        Assert.IsNotNull(sharedAsset);
        float originalFadeStart = sharedAsset.GetFloat("_DistanceFadeStart");

        CreateTestTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out _, out var td, out var l0, out var l1);
        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();

            var matField = typeof(GrassGenerationController).GetField("_grassMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fadeStartField = typeof(GrassGenerationController).GetField("_distanceFadeStart", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var fadeEndField = typeof(GrassGenerationController).GetField("_distanceFadeEnd", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var maxDistField = typeof(GrassGenerationController).GetField("_maxRenderDistance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            matField.SetValue(ctrl, sharedAsset);
            maxDistField.SetValue(ctrl, 250f);
            fadeEndField.SetValue(ctrl, 220f);
            fadeStartField.SetValue(ctrl, 123.5f);

            ctrl.SyncShaderProperties();

            Assert.AreEqual(originalFadeStart, sharedAsset.GetFloat("_DistanceFadeStart"), 1e-4f,
                "SyncShaderProperties não pode mutar o asset compartilhado M_Grass.mat em disco.");
            Assert.AreEqual(123.5f, ctrl.ActiveTerrainPropertyBlock.GetFloat("_DistanceFadeStart"), 1e-4f,
                "O valor específico do terreno deve ser aplicado isoladamente no MaterialPropertyBlock.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint04_SpeciesHabitat_LayerAltitudeSlopeWeights_EmptyForbiddenZonesAndProportionalBlend()
    {
        // Terreno 64×64 m com encosta suave (Y: 0 -> 18 m em X=[0..52]) + paredão íngreme (> 50° em X=[56..64])
        TerrainData td = new TerrainData
        {
            heightmapResolution = 65,
            alphamapResolution = 64,
            size = new Vector3(64f, 40f, 64f)
        };
        float[,] heights = new float[65, 65];
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                float worldX = x; // 1 m/amostra
                float yMeters = worldX <= 52f
                    ? (worldX / 52f) * 18f
                    : 18f + (worldX - 52f) * 1.8f; // ~61° de inclinação no paredão final
                heights[z, x] = Mathf.Clamp01(yMeters / 40f);
            }
        }
        td.SetHeights(0, 0, heights);

        TerrainLayer l0 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        TerrainLayer l1 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { l0, l1 };

        // Transição gradual entre camada 0 (X <= 20) e camada 1 (X >= 44), com 50/50 em X = 32
        float[,,] alphas = new float[64, 64, 2];
        for (int z = 0; z < 64; z++)
        {
            for (int x = 0; x < 64; x++)
            {
                float blend = Mathf.Clamp01((x - 20f) / 24f);
                alphas[z, x, 0] = 1f - blend;
                alphas[z, x, 1] = blend;
            }
        }
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("Sprint04_HabitatTerrain");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        GrassCoverageMapGenerator.CoverageGenerationResult covRes = default;

        try
        {
            // Verifica que habitat padrão é neutro (= 1.0)
            GrassSpeciesHabitatSettings neutral = new GrassSpeciesHabitatSettings();
            Assert.IsFalse(neutral.HasActiveRules);
            Assert.AreEqual(1f, neutral.EvaluateHabitatMultiplier(new[] { 0.3f, 0.7f }, 2, 500f, 75f), 1e-5f);

            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            // Espécie 0 (Baixada): camada 0, altitude 0..14 m, inclinação <= 35°, peso 2.0
            BladeType lowSp = new BladeType("Baixada", new Vector2(0.06f, 0.6f), 5f, segs, GrassAppearancePreset.GreenMeadow);
            lowSp.Appearance.SpeciesWeight = 2f;
            lowSp.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
            lowSp.HabitatSettings.UseAltitudeFilter = true;
            lowSp.HabitatSettings.MinAltitudeMeters = 0f;
            lowSp.HabitatSettings.MaxAltitudeMeters = 14f;
            lowSp.HabitatSettings.UseSlopeFilter = true;
            lowSp.HabitatSettings.MinSlopeDegrees = 0f;
            lowSp.HabitatSettings.MaxSlopeDegrees = 35f;

            // Espécie 1 (Encosta Alta): camada 1, altitude 6..25 m, inclinação <= 40°, peso 1.0
            BladeType highSp = new BladeType("EncostaAlta", new Vector2(0.05f, 0.9f), 5f, segs, GrassAppearancePreset.DryVegetation);
            highSp.Appearance.SpeciesWeight = 1f;
            highSp.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(1, 1f) };
            highSp.HabitatSettings.UseAltitudeFilter = true;
            highSp.HabitatSettings.MinAltitudeMeters = 6f;
            highSp.HabitatSettings.MaxAltitudeMeters = 25f;
            highSp.HabitatSettings.UseSlopeFilter = true;
            highSp.HabitatSettings.MinSlopeDegrees = 0f;
            highSp.HabitatSettings.MaxSlopeDegrees = 40f;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f,
                ClumpingWorldScaleMeters = 12f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 4040
            };

            List<BladeType> species = new List<BladeType> { lowSp, highSp };
            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(sampler.HasAnyHabitatRules);

            List<GrassBladeSample> samples = new List<GrassBladeSample>();
            sampler.SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, samples, out _, out _);

            int lowZoneSp0 = 0, lowZoneSp1 = 0;
            int transZoneSp0 = 0, transZoneSp1 = 0;
            int highZoneSp0 = 0, highZoneSp1 = 0;
            int cliffAny = 0;

            for (int i = 0; i < samples.Count; i++)
            {
                float x = samples[i].RootWorldPosition.x;
                int sp = samples[i].BladeTypeIndex;
                if (x < 16f)
                {
                    if (sp == 0) lowZoneSp0++; else lowZoneSp1++;
                }
                else if (x >= 28f && x <= 36f)
                {
                    if (sp == 0) transZoneSp0++; else transZoneSp1++;
                }
                else if (x >= 45f && x <= 51f)
                {
                    if (sp == 0) highZoneSp0++; else highZoneSp1++;
                }
                else if (x >= 56f)
                {
                    cliffAny++;
                }
            }

            Assert.Greater(lowZoneSp0, 100, "Zona baixa deve ser povoada pela espécie de baixada.");
            Assert.AreEqual(0, lowZoneSp1, "Espécie de encosta alta deve estar ausente na zona baixa proibida.");

            Assert.Greater(highZoneSp1, 50, "Zona alta deve ser povoada pela espécie de encosta alta.");
            Assert.AreEqual(0, highZoneSp0, "Espécie de baixada deve estar ausente na zona alta proibida.");

            Assert.AreEqual(0, cliffAny, "Paredão íngreme (> 50°) fora do limite de todas as espécies deve ficar vazio (0 plantas).");

            // Na faixa central (50/50 entre camadas e dentro de ambas as altitudes), pesos 2:1 => ~66,7% espécie 0
            int transTotal = transZoneSp0 + transZoneSp1;
            Assert.Greater(transTotal, 100);
            float sp0Ratio = transZoneSp0 / (float)transTotal;
            Assert.That(sp0Ratio, Is.InRange(0.54f, 0.78f), $"Proporção na transição gradual deve refletir pesos 2:1 (obtido {sp0Ratio:P1}).");

            // Coverage Map também deve zerar no paredão proibido (x=60 em resolução 64)
            covRes = GrassCoverageMapGenerator.GenerateFullMaps(proc, layers, species, settings, resolution: 64, generateMeanColorMap: false);
            Assert.AreEqual(0f, covRes.CoverageMap.GetPixel(60, 32).a, 1e-4f, "Coverage Map deve marcar A=0 no paredão sem espécies elegíveis.");
            Assert.AreEqual(1f, covRes.CoverageMap.GetPixel(10, 32).a, 1e-4f, "Coverage Map deve marcar A=1 na zona baixa elegível.");
            Assert.Greater(covRes.CoverageMap.GetPixel(10, 32).r, 0.01f, "Coverage Map deve ter cobertura positiva na zona baixa.");
        }
        finally
        {
            if (covRes.CoverageMap != null) Object.DestroyImmediate(covRes.CoverageMap);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint04_ClumpCommonOrientation_AlignsWithDominantDirectionAndDeterministicIndividualVariation()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(32f, 4f, 32f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            BladeType alignedSp = new BladeType("Orientada", new Vector2(0.06f, 0.7f), 5f, segs);
            alignedSp.ClumpSettings.DominantDirectionDegrees = 60f;
            alignedSp.ClumpSettings.AngularDispersion = 0f;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 16,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 10f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f,
                MinTextureWeight = 0.1f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 777
            };

            // 1. Dispersão 0 -> todos os tufos alinham exatamente na direção dominante (60°), enquanto folhas internas mantêm variação determinística
            List<GrassBladeSample> strictBatch = new List<GrassBladeSample>();
            new GrassDistributionSampler(proc, layers, new List<BladeType> { alignedSp }, settings)
                .SampleCellRangeProgressive(0, 32, 0, 32, 0f, 1f, strictBatch, out _, out _);
            Assert.Greater(strictBatch.Count, 100);
            float expectedRad = 60f * Mathf.Deg2Rad;
            for (int i = 0; i < strictBatch.Count; i++)
            {
                float deltaDeg = Mathf.Abs(Mathf.DeltaAngle(strictBatch[i].YawRadians * Mathf.Rad2Deg, expectedRad * Mathf.Rad2Deg));
                Assert.Less(deltaDeg, 0.01f, "Com AngularDispersion=0, todos os tufos devem compartilhar exatamente DominantDirectionDegrees.");
            }

            // 2. Dispersão 0.25 (±45°): todos ficam dentro de 60° ± 45° com variação individual determinística não-nula
            alignedSp.ClumpSettings.AngularDispersion = 0.25f;
            List<GrassBladeSample> spreadA = new List<GrassBladeSample>();
            List<GrassBladeSample> spreadB = new List<GrassBladeSample>();
            new GrassDistributionSampler(proc, layers, new List<BladeType> { alignedSp }, settings)
                .SampleCellRangeProgressive(0, 32, 0, 32, 0f, 1f, spreadA, out _, out _);
            new GrassDistributionSampler(proc, layers, new List<BladeType> { alignedSp }, settings)
                .SampleCellRangeProgressive(0, 32, 0, 32, 0f, 1f, spreadB, out _, out _);

            Assert.AreEqual(spreadA.Count, spreadB.Count);
            float maxDeltaDeg = 0f;
            for (int i = 0; i < spreadA.Count; i++)
            {
                Assert.AreEqual(spreadA[i].YawRadians, spreadB[i].YawRadians, 0f, "Variação individual de orientação deve ser determinística.");
                float deltaDeg = Mathf.Abs(Mathf.DeltaAngle(spreadA[i].YawRadians * Mathf.Rad2Deg, 60f));
                Assert.LessOrEqual(deltaDeg, 45.01f, "Dispersão 0.25 deve limitar o desvio a ±45° em torno da direção comum.");
                if (deltaDeg > maxDeltaDeg) maxDeltaDeg = deltaDeg;
            }
            Assert.Greater(maxDeltaDeg, 10f, "Deve haver variação individual real entre tufos.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint04_SlopedTwoLayerFourChunkJunction_ZeroSeamsAcrossBorders()
    {
        // Encosta 64×64 m com 2 camadas em transição gradual cruzando exatamente o encontro de 4 chunks de 32 m em (32, 32)
        TerrainData td = new TerrainData
        {
            heightmapResolution = 65,
            alphamapResolution = 64,
            size = new Vector3(64f, 16f, 64f)
        };
        float[,] heights = new float[65, 65];
        for (int z = 0; z < 65; z++)
            for (int x = 0; x < 65; x++)
                heights[z, x] = Mathf.Clamp01((x + z) / 128f);
        td.SetHeights(0, 0, heights);

        TerrainLayer l0 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        TerrainLayer l1 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { l0, l1 };

        float[,,] alphas = new float[64, 64, 2];
        for (int z = 0; z < 64; z++)
            for (int x = 0; x < 64; x++)
            {
                float t = Mathf.Clamp01(((x + z) * 0.5f - 16f) / 32f); // 0.5 exatamente na esquina (32, 32)
                alphas[z, x, 0] = 1f - t;
                alphas[z, x, 1] = t;
            }
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("Sprint04_FourChunkJunction");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            BladeType sp0 = new BladeType("EncostaA", new Vector2(0.06f, 0.6f), 5f, segs);
            sp0.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
            sp0.ClumpSettings.DominantDirectionDegrees = 45f;
            sp0.ClumpSettings.AngularDispersion = 0.25f;

            BladeType sp1 = new BladeType("EncostaB", new Vector2(0.05f, 0.85f), 5f, segs);
            sp1.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(1, 1f) };
            sp1.ClumpSettings.DominantDirectionDegrees = 135f;
            sp1.ClumpSettings.AngularDispersion = 0.25f;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 10f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.35f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 18f,
                ClumpingWorldScaleMeters = 10f,
                MinimumAcceptableNoise = 0.1f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.85f,
                MaxScaleMultiplier = 1.15f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, new List<BladeType> { sp0, sp1 }, settings);

            // Amostra 4 chunks de 32 m encontrando-se em (32, 32) vs 1 chunk único de 64 m
            List<GrassBladeSample> fourChunks = new List<GrassBladeSample>();
            List<GrassBladeSample> scratch = new List<GrassBladeSample>();
            for (int cx = 0; cx < 2; cx++)
                for (int cz = 0; cz < 2; cz++)
                {
                    sampler.SampleChunkProgressive(cx, cz, 32, 0f, 1f, scratch, out _, out _);
                    fourChunks.AddRange(scratch);
                }

            List<GrassBladeSample> singleChunk = new List<GrassBladeSample>();
            sampler.SampleChunkProgressive(0, 0, 64, 0f, 1f, singleChunk, out _, out _);

            GrassDistributionSampler.SortSamplesByCellAndAttempt(fourChunks);
            GrassDistributionSampler.SortSamplesByCellAndAttempt(singleChunk);

            Assert.Greater(fourChunks.Count, 400);
            Assert.AreEqual(singleChunk.Count, fourChunks.Count, "Encontro de 4 chunks não pode adicionar nem perder plantas nas bordas.");
            for (int i = 0; i < fourChunks.Count; i++)
            {
                Assert.AreEqual(singleChunk[i].SourceCellX, fourChunks[i].SourceCellX);
                Assert.AreEqual(singleChunk[i].SourceCellZ, fourChunks[i].SourceCellZ);
                Assert.AreEqual(singleChunk[i].BladeTypeIndex, fourChunks[i].BladeTypeIndex, "Espécie deve ser idêntica nas bordas dos 4 chunks.");
                Assert.AreEqual(singleChunk[i].RootWorldPosition, fourChunks[i].RootWorldPosition, "Posição deve ser idêntica nas bordas dos 4 chunks.");
                Assert.AreEqual(singleChunk[i].YawRadians, fourChunks[i].YawRadians, 0f, "Orientação do tufo deve ser idêntica nas bordas dos 4 chunks.");
            }
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint04_DensityMapRegionalRefresh_SingleChannelReusedBufferZeroAlloc()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        const int res = 512;
        Texture2D maskTex = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
        Color32[] initPx = new Color32[res * res];
        for (int i = 0; i < initPx.Length; i++) initPx[i] = new Color32(255, 255, 255, 255);
        maskTex.SetPixels32(initPx);
        maskTex.Apply(false, false);

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };
            List<BladeType> species = new List<BladeType> { new BladeType("SingleCh", new Vector2(0.06f, 0.7f), 5f, segs) };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 6f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                DensityMap = maskTex,
                MinTextureWeight = 0.1f,
                MinimumAcceptableNoise = 0f,
                Seed = 1337
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, species, settings);

            // Cache deve usar canal único (1 byte/texel = 4x menor que RGBA32)
            Assert.AreEqual(res * res, sampler.DensityMapCacheBytes, "Cache de densidade deve armazenar 1 byte por texel (canal único R).");

            // Edita um patch localizado [128..160) × [128..160) para 0 (equivalente a ~16..20 m em terreno 64 m)
            for (int y = 128; y < 160; y++)
                for (int x = 128; x < 160; x++)
                    maskTex.SetPixel(x, y, Color.black);
            maskTex.Apply(false, false);

            Bounds smallRegion = new Bounds(new Vector3(18f, 0f, 18f), new Vector3(4.5f, 4f, 4.5f));

            // Aquecimento + medição de alocação em 20 atualizações regionais consecutivas
            int updatedTexels = sampler.RefreshDensityMapRegion(smallRegion);
            Assert.Greater(updatedTexels, 0);
            Assert.Less(updatedTexels, (res * res) / 16, "Atualização regional deve tocar apenas a sub-região alterada, não a textura inteira.");

            long memBefore = System.GC.GetTotalMemory(false);
            for (int iter = 0; iter < 20; iter++)
            {
                sampler.RefreshDensityMapRegion(smallRegion);
            }
            long memAfter = System.GC.GetTotalMemory(false);
            long allocDelta = memAfter - memBefore;

            Assert.Less(allocDelta, 8192L, $"20 atualizações regionais em 512×512 devem reutilizar buffer sem alocar cópias da textura (delta={allocDelta} B).");
            Assert.AreEqual(0f, sampler.SampleDensityMaskNormalized(18f / 64f, 18f / 64f), 1e-4f, "Centro do patch zerado deve ler 0,0.");
            Assert.AreEqual(1f, sampler.SampleDensityMaskNormalized(48f / 64f, 48f / 64f), 1e-4f, "Fora do patch editado deve permanecer 1,0.");
        }
        finally
        {
            Object.DestroyImmediate(maskTex);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint04_AdjacentIndependentTerrainsAndNegativeCoords_NoPatternRepetitionAndExactContinuity()
    {
        // Cria 3 terrenos independentes (Negativo [-64..0], A [0..64], B [64..128]) + 1 terreno unificado [0..128]
        CreateTestTerrain(new Vector3(-64f, 0f, -64f), new Vector3(64f, 8f, 64f), out var goNeg, out var tNeg, out var tdNeg, out var l0Neg, out var l1Neg);
        CreateTestTerrain(new Vector3(0f, 0f, 0f), new Vector3(64f, 8f, 64f), out var goA, out var tA, out var tdA, out var l0A, out var l1A);
        CreateTestTerrain(new Vector3(64f, 0f, 0f), new Vector3(64f, 8f, 64f), out var goB, out var tB, out var tdB, out var l0B, out var l1B);
        CreateTestTerrain(new Vector3(0f, 0f, 0f), new Vector3(128f, 8f, 64f), out var goUni, out var tUni, out var tdUni, out var l0Uni, out var l1Uni);

        // Permite ambas as camadas em todos os terrenos para isolar continuidade pura de distribuição/espécies/orientação
        try
        {
            TerrainDataProcessor pNeg = new TerrainDataProcessor();
            TerrainDataProcessor pA = new TerrainDataProcessor();
            TerrainDataProcessor pB = new TerrainDataProcessor();
            TerrainDataProcessor pUni = new TerrainDataProcessor();
            Assert.IsTrue(pNeg.TryInitialize(tNeg));
            Assert.IsTrue(pA.TryInitialize(tA));
            Assert.IsTrue(pB.TryInitialize(tB));
            Assert.IsTrue(pUni.TryInitialize(tUni));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            BladeType sp0 = new BladeType("SpAdj0", new Vector2(0.06f, 0.6f), 5f, segs);
            sp0.ClumpSettings.DominantDirectionDegrees = 45f;
            sp0.ClumpSettings.AngularDispersion = 0.30f;

            BladeType sp1 = new BladeType("SpAdj1", new Vector2(0.05f, 0.85f), 5f, segs);
            sp1.ClumpSettings.DominantDirectionDegrees = 135f;
            sp1.ClumpSettings.AngularDispersion = 0.30f;
            List<BladeType> species = new List<BladeType> { sp0, sp1 };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 8f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 20f,
                ClumpingWorldScaleMeters = 10f,
                MinimumAcceptableNoise = 0.15f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.85f,
                MaxScaleMultiplier = 1.15f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            List<GrassBladeSample> batchNeg = new List<GrassBladeSample>();
            List<GrassBladeSample> batchA = new List<GrassBladeSample>();
            List<GrassBladeSample> batchB = new List<GrassBladeSample>();
            List<GrassBladeSample> batchUni = new List<GrassBladeSample>();

            new GrassDistributionSampler(pNeg, layers, species, settings).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchNeg, out _, out _);
            new GrassDistributionSampler(pA, layers, species, settings).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchA, out _, out _);
            new GrassDistributionSampler(pB, layers, species, settings).SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batchB, out _, out _);
            new GrassDistributionSampler(pUni, layers, species, settings).SampleCellRangeProgressive(0, 128, 0, 64, 0f, 1f, batchUni, out _, out _);

            Assert.Greater(batchNeg.Count, 200, "Terreno em coordenadas negativas [-64..0] deve gerar vegetação normalmente.");
            Assert.Greater(batchA.Count, 200);
            Assert.Greater(batchB.Count, 200);

            // 1. Sem repetição de padrões aleatórios entre Terrain A [0..64] e Terrain B [64..128]
            int identicalRelative = 0;
            int compareLen = Mathf.Min(batchA.Count, batchB.Count);
            for (int i = 0; i < compareLen; i++)
            {
                Vector3 relA = batchA[i].RootWorldPosition;
                Vector3 relB = batchB[i].RootWorldPosition - new Vector3(64f, 0f, 0f);
                if (Vector3.SqrMagnitude(relA - relB) < 1e-4f && Mathf.Abs(batchA[i].YawRadians - batchB[i].YawRadians) < 1e-3f)
                    identicalRelative++;
            }
            Assert.AreEqual(0, identicalRelative, "Terrenos adjacentes com a mesma seed em WorldMeters não podem repetir o padrão aleatório.");

            // 2. Continuidade exata através da fronteira X=64 m: (Terrain A ∪ Terrain B) == Terreno Unificado [0..128]
            List<GrassBladeSample> mergedAB = new List<GrassBladeSample>(batchA.Count + batchB.Count);
            mergedAB.AddRange(batchA);
            mergedAB.AddRange(batchB);

            // Ordena por posição mundial + tentativa para comparação independente do índice local do terreno
            int CompareByWorldPos(GrassBladeSample x, GrassBladeSample y)
            {
                int c = x.RootWorldPosition.x.CompareTo(y.RootWorldPosition.x);
                if (c != 0) return c;
                c = x.RootWorldPosition.z.CompareTo(y.RootWorldPosition.z);
                if (c != 0) return c;
                return x.SourceAttemptIndex.CompareTo(y.SourceAttemptIndex);
            }

            // Filtra a faixa ao redor da costura X ∈ [48..80], Z ∈ [4..60] (longe das bordas externas)
            List<GrassBladeSample> seamMerged = mergedAB.FindAll(s => s.RootWorldPosition.x >= 48f && s.RootWorldPosition.x <= 80f && s.RootWorldPosition.z >= 4f && s.RootWorldPosition.z <= 60f);
            List<GrassBladeSample> seamUni = batchUni.FindAll(s => s.RootWorldPosition.x >= 48f && s.RootWorldPosition.x <= 80f && s.RootWorldPosition.z >= 4f && s.RootWorldPosition.z <= 60f);
            seamMerged.Sort(CompareByWorldPos);
            seamUni.Sort(CompareByWorldPos);

            Assert.Greater(seamMerged.Count, 100);
            Assert.AreEqual(seamUni.Count, seamMerged.Count, "A soma de dois terrenos independentes na fronteira X=64 m deve bater exatamente com o terreno unificado.");
            for (int i = 0; i < seamMerged.Count; i++)
            {
                Assert.AreEqual(seamUni[i].BladeTypeIndex, seamMerged[i].BladeTypeIndex, "Espécie na fronteira entre terrenos adjacentes deve ser idêntica ao terreno unificado.");
                Assert.AreEqual(seamUni[i].RootWorldPosition.x, seamMerged[i].RootWorldPosition.x, 1e-3f);
                Assert.AreEqual(seamUni[i].RootWorldPosition.z, seamMerged[i].RootWorldPosition.z, 1e-3f);
                Assert.AreEqual(seamUni[i].YawRadians, seamMerged[i].YawRadians, 1e-4f, "Orientação do tufo na fronteira deve ser idêntica.");
                Assert.AreEqual(seamUni[i].Scale, seamMerged[i].Scale, 1e-4f);
            }

            // 3. Terreno em coordenadas negativas: todas as raízes dentro de [-65..1] e sem simetria espelhada
            for (int i = 0; i < batchNeg.Count; i++)
            {
                Assert.LessOrEqual(batchNeg[i].RootWorldPosition.x, 0.5f);
                Assert.GreaterOrEqual(batchNeg[i].RootWorldPosition.x, -64.5f);
                Assert.LessOrEqual(batchNeg[i].RootWorldPosition.z, 0.5f);
                Assert.GreaterOrEqual(batchNeg[i].RootWorldPosition.z, -64.5f);
            }
        }
        finally
        {
            CleanupTestTerrain(goNeg, tdNeg, l0Neg, l1Neg);
            CleanupTestTerrain(goA, tdA, l0A, l1A);
            CleanupTestTerrain(goB, tdB, l0B, l1B);
            CleanupTestTerrain(goUni, tdUni, l0Uni, l1Uni);
        }
    }

    [Test]
    public void Sprint04_HabitatWeights_UniformEnvironmentConvergesToExactNormalizedRatio()
    {
        // Terreno plano 64×64 m com 100% Camada 0, altitude uniforme (2 m) e inclinação uniforme (0°)
        TerrainData td = new TerrainData
        {
            heightmapResolution = 65,
            alphamapResolution = 32,
            size = new Vector3(64f, 20f, 64f)
        };
        float[,] flatHeights = new float[65, 65];
        for (int z = 0; z < 65; z++)
            for (int x = 0; x < 65; x++)
                flatHeights[z, x] = 2f / 20f; // 2 m exatos em todo o terreno
        td.SetHeights(0, 0, flatHeights);

        TerrainLayer l0 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { l0 };
        float[,,] allLayer0 = new float[32, 32, 1];
        for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++)
                allLayer0[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, allLayer0);

        GameObject terrainGo = new GameObject("Sprint04_UniformHabitatStats");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f,
                ClumpingWorldScaleMeters = 12f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            BladeType MakeUniformSpecies(string name, float weight, bool activeRules)
            {
                BladeType bt = new BladeType(name, new Vector2(0.06f, 0.7f), 5f, segs);
                bt.Appearance.SpeciesWeight = weight;
                if (activeRules)
                {
                    bt.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
                    bt.HabitatSettings.UseAltitudeFilter = true;
                    bt.HabitatSettings.MinAltitudeMeters = 0f;
                    bt.HabitatSettings.MaxAltitudeMeters = 10f;
                    bt.HabitatSettings.AltitudeCurve = AnimationCurve.Constant(0f, 1f, 1f);
                    bt.HabitatSettings.UseSlopeFilter = true;
                    bt.HabitatSettings.MinSlopeDegrees = 0f;
                    bt.HabitatSettings.MaxSlopeDegrees = 35f;
                    bt.HabitatSettings.SlopeCurve = AnimationCurve.Constant(0f, 1f, 1f);
                }
                return bt;
            }

            // 1. Pesos 2:1 em ambiente uniforme -> convergência estrita para 66,67% ± 2,0% (e 0 chamadas de Acos)
            List<BladeType> twoActive = new List<BladeType> { MakeUniformSpecies("S0", 2f, true), MakeUniformSpecies("S1", 1f, true) };
            GrassDistributionSampler sampler2 = new GrassDistributionSampler(proc, layers, twoActive, settings);
            Assert.IsTrue(sampler2.HasAnyHabitatRules);
            Assert.IsFalse(sampler2.AnySpeciesNeedsSlopeAcos, "Curvas de inclinação constantes devem rejeitar via cosseno sem Mathf.Acos.");

            List<GrassBladeSample> batch2 = new List<GrassBladeSample>(12000);
            sampler2.SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batch2, out _, out _);
            Assert.Greater(batch2.Count, 8000, "Amostra estatística deve superar 8.000 tufos.");

            int c0 = 0, c1 = 0;
            for (int i = 0; i < batch2.Count; i++)
            {
                if (batch2[i].BladeTypeIndex == 0) c0++; else c1++;
            }
            float ratio0 = c0 / (float)batch2.Count;
            Assert.AreEqual(2f / 3f, ratio0, 0.02f, $"Em ambiente uniforme, pesos 2:1 devem convergir para 66,67% ± 2% (obtido {ratio0:P2}).");

            // 2. Pesos 3:2:1 em ambiente uniforme -> convergência para 50,0% / 33,33% / 16,67% (± 2,0%)
            List<BladeType> threeActive = new List<BladeType>
            {
                MakeUniformSpecies("T0", 3f, true),
                MakeUniformSpecies("T1", 2f, true),
                MakeUniformSpecies("T2", 1f, true)
            };
            GrassDistributionSampler sampler3 = new GrassDistributionSampler(proc, layers, threeActive, settings);
            List<GrassBladeSample> batch3 = new List<GrassBladeSample>(12000);
            sampler3.SampleCellRangeProgressive(0, 64, 0, 64, 0f, 1f, batch3, out _, out _);
            Assert.Greater(batch3.Count, 8000);

            int[] cnt3 = new int[3];
            for (int i = 0; i < batch3.Count; i++) cnt3[batch3[i].BladeTypeIndex]++;
            Assert.AreEqual(3f / 6f, cnt3[0] / (float)batch3.Count, 0.02f, "Peso 3/6 deve convergir para 50,0% ± 2%.");
            Assert.AreEqual(2f / 6f, cnt3[1] / (float)batch3.Count, 0.02f, "Peso 2/6 deve convergir para 33,33% ± 2%.");
            Assert.AreEqual(1f / 6f, cnt3[2] / (float)batch3.Count, 0.02f, "Peso 1/6 deve convergir para 16,67% ± 2%.");

            // 3. Paridade numérica entre regras pré-compiladas (LUT + cosseno) e EvaluateHabitatMultiplier original
            BladeType curved = MakeUniformSpecies("Curved", 1.5f, true);
            curved.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0.25f, 0.25f);
            curved.HabitatSettings.SlopeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0.2f, 0.3f);
            GrassDistributionSampler curvedSampler = new GrassDistributionSampler(proc, layers, new List<BladeType> { curved }, settings);
            Assert.IsTrue(curvedSampler.AnySpeciesNeedsSlopeAcos, "Curva de inclinação não-constante deve ativar cálculo preguiçoso de ângulo.");

            float[] compiledOut = new float[1];
            float[] alphaBuf = new float[] { 1f };
            float[] testAlts = { -1f, 0.5f, 2f, 5f, 9f, 11f };
            float[] testSlopes = { 0f, 5f, 18f, 30f, 35f, 50f };
            for (int a = 0; a < testAlts.Length; a++)
            {
                for (int s = 0; s < testSlopes.Length; s++)
                {
                    float rad = testSlopes[s] * Mathf.Deg2Rad;
                    Vector3 n = new Vector3(Mathf.Sin(rad), Mathf.Cos(rad), 0f);
                    float refW = 1.5f * curved.HabitatSettings.EvaluateHabitatMultiplier(alphaBuf, 1, testAlts[a], testSlopes[s]);
                    float gotSum = curvedSampler.EvaluateHabitatWeightsAt(0.5f, 0.5f, testAlts[a], n, compiledOut);
                    Assert.AreEqual(refW, gotSum, 0.015f, $"Paridade compilado vs referência falhou em alt={testAlts[a]}, slope={testSlopes[s]}°.");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(l0);
        }
    }

    [Test]
    public void Sprint04_HabitatCoverageAndMeanColor_PreserveDistinctNearFarBiomeAppearance()
    {
        // Encosta 64×64 m com 2 biomas bem distintos + paredão proibido:
        // - Prado verde (X < 20 m, Camada 0): folhas largas (0.11 m) e altas (0.95 m), paleta GreenMeadow
        // - Encosta seca (X 44..52 m, Camada 1): folhas finas (0.03 m) e curtas (0.40 m), paleta DryVegetation
        // - Paredão íngreme (X >= 55 m): inclinação ~61°, proibido para ambas
        TerrainData td = new TerrainData
        {
            heightmapResolution = 65,
            alphamapResolution = 64,
            size = new Vector3(64f, 40f, 64f)
        };
        float[,] heights = new float[65, 65];
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                float yMeters = x <= 52 ? (x / 52f) * 14f : 14f + (x - 52) * 1.9f;
                heights[z, x] = Mathf.Clamp01(yMeters / 40f);
            }
        }
        td.SetHeights(0, 0, heights);

        TerrainLayer l0 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        TerrainLayer l1 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { l0, l1 };

        float[,,] alphas = new float[64, 64, 2];
        for (int z = 0; z < 64; z++)
        {
            for (int x = 0; x < 64; x++)
            {
                float blend = Mathf.Clamp01((x - 20f) / 24f);
                alphas[z, x, 0] = 1f - blend;
                alphas[z, x, 1] = blend;
            }
        }
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("Sprint04_BiomeNearFarParity");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;
        GrassCoverageMapGenerator.CoverageGenerationResult maps = default;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            BladeType meadowSp = new BladeType("PradoVerdeLargo", new Vector2(0.11f, 0.95f), 5f, segs, GrassAppearancePreset.GreenMeadow);
            meadowSp.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
            meadowSp.HabitatSettings.UseSlopeFilter = true;
            meadowSp.HabitatSettings.MinSlopeDegrees = 0f;
            meadowSp.HabitatSettings.MaxSlopeDegrees = 35f;

            BladeType drySp = new BladeType("EncostaSecaFina", new Vector2(0.03f, 0.40f), 5f, segs, GrassAppearancePreset.DryVegetation);
            drySp.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(1, 1f) };
            drySp.HabitatSettings.UseSlopeFilter = true;
            drySp.HabitatSettings.MinSlopeDegrees = 0f;
            drySp.HabitatSettings.MaxSlopeDegrees = 40f;

            List<BladeType> species = new List<BladeType> { meadowSp, drySp };
            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f,
                ClumpingWorldScaleMeters = 12f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 1f,
                MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            maps = GrassCoverageMapGenerator.GenerateFullMaps(proc, layers, species, settings, resolution: 64, generateMeanColorMap: true);
            Assert.IsNotNull(maps.CoverageMap);
            Assert.IsNotNull(maps.MeanColorMap);

            // Amostra cobertura (R), altura relativa (G) e máscara (A) nos 3 regimes
            Color covMeadow = maps.CoverageMap.GetPixel(10, 32);
            Color covTrans = maps.CoverageMap.GetPixel(32, 32);
            Color covDry = maps.CoverageMap.GetPixel(48, 32);
            Color covCliff = maps.CoverageMap.GetPixel(60, 32);

            Assert.AreEqual(1f, covMeadow.a, 1e-4f);
            Assert.AreEqual(1f, covDry.a, 1e-4f);
            Assert.AreEqual(0f, covCliff.a, 1e-4f, "Paredão sem espécies elegíveis deve manter A=0.");

            Assert.Greater(covMeadow.r, covDry.r + 0.08f,
                $"Prado com folhas largas deve gerar cobertura projetada maior que encosta seca de folhas finas (prado={covMeadow.r:F3}, seca={covDry.r:F3}).");
            Assert.Greater(covMeadow.g, covDry.g + 0.15f,
                $"Prado alto deve gravar altura relativa (G) maior que encosta seca baixa (prado={covMeadow.g:F3}, seca={covDry.g:F3}).");
            Assert.Greater(covTrans.r, covDry.r, "Transição deve apresentar cobertura intermediária acima da encosta seca.");
            Assert.Less(covTrans.r, covMeadow.r, "Transição deve apresentar cobertura intermediária abaixo do prado largo.");

            // Amostra cor distante no MeanColorMap (resolução 64×64)
            Color meanMeadow = maps.MeanColorMap.GetPixel(10, 32);
            Color meanTrans = maps.MeanColorMap.GetPixel(32, 32);
            Color meanDry = maps.MeanColorMap.GetPixel(48, 32);

            Color expectedMeadow = meadowSp.Appearance.EvaluateMeanVegetationColor();
            Color expectedDry = drySp.Appearance.EvaluateMeanVegetationColor();

            Assert.AreEqual(expectedMeadow.r, meanMeadow.r, 0.03f, "MeanColorMap no prado puro deve refletir a cor da espécie GreenMeadow.");
            Assert.AreEqual(expectedMeadow.g, meanMeadow.g, 0.03f);
            Assert.AreEqual(expectedDry.r, meanDry.r, 0.03f, "MeanColorMap na encosta seca pura deve refletir a cor da espécie DryVegetation.");
            Assert.AreEqual(expectedDry.g, meanDry.g, 0.03f);

            float greennessMeadow = meanMeadow.g - meanMeadow.r;
            float greennessTrans = meanTrans.g - meanTrans.r;
            float greennessDry = meanDry.g - meanDry.r;
            Assert.Greater(greennessMeadow, greennessDry + 0.08f,
                $"MeanColorMap deve preservar o contraste cromático entre prado verde (G-R={greennessMeadow:F3}) e encosta seca (G-R={greennessDry:F3}).");
            Assert.Greater(greennessTrans, greennessDry, "Transição deve ter croma intermediário acima da encosta seca.");
            Assert.Less(greennessTrans, greennessMeadow, "Transição deve ter croma intermediário abaixo do prado verde.");

            // Atualização regional (UpdateCoverageRegion) deve preservar exatamente os mesmos valores ponderados por habitat
            Bounds dryBounds = new Bounds(new Vector3(48f, 10f, 32f), new Vector3(6f, 20f, 6f));
            Assert.IsTrue(GrassCoverageMapGenerator.UpdateCoverageRegion(maps.CoverageMap, maps.MeanColorMap, dryBounds, proc, layers, species, settings));
            Color covDryAfterRegion = maps.CoverageMap.GetPixel(48, 32);
            Color meanDryAfterRegion = maps.MeanColorMap.GetPixel(48, 32);
            Assert.AreEqual(covDry.r, covDryAfterRegion.r, 0.015f, "UpdateCoverageRegion deve manter a mesma cobertura ponderada por habitat.");
            Assert.AreEqual(meanDry.r, meanDryAfterRegion.r, 0.015f, "UpdateCoverageRegion deve manter a mesma cor média ponderada por habitat.");
        }
        finally
        {
            if (maps.CoverageMap != null) Object.DestroyImmediate(maps.CoverageMap);
            if (maps.MeanColorMap != null) Object.DestroyImmediate(maps.MeanColorMap);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(l0);
            Object.DestroyImmediate(l1);
        }
    }

    [Test]
    public void Sprint05_SpeciesProfiles_UnifiedWidthHeightSegmentsAndChromaticParamsAcrossBothPaths()
    {
        // 3 perfis distintos: 1 segmento (3 tri), 2 segmentos larga (5 tri) e 3 segmentos alta (7 tri)
        BladeType sp1Seg = new BladeType("Compacta1Seg", new Vector2(0.03f, 0.30f), 5f,
            new List<BladeSegment> { new BladeSegment(0.015f, 0.55f) }, GrassAppearancePreset.Autumn);
        sp1Seg.ClumpSettings.BladesPerClump = 1;
        sp1Seg.ClumpSettings.TiltDegrees = 0f;
        sp1Seg.Appearance.TerrainColorInfluence = 0f; // 0 explícito deve ser preservado (não cair em fallback!)
        sp1Seg.Appearance.MaxHueShift = 0.08f;

        BladeType sp2Seg = new BladeType("Larga2Seg", new Vector2(0.10f, 0.60f), 5f,
            new List<BladeSegment> { new BladeSegment(0.06f, 0.45f), new BladeSegment(0.025f, 0.35f) }, GrassAppearancePreset.GreenMeadow);
        sp2Seg.ClumpSettings.BladesPerClump = 1;
        sp2Seg.ClumpSettings.TiltDegrees = 0f;
        sp2Seg.Appearance.TerrainColorInfluence = 0.45f;

        BladeType sp3Seg = new BladeType("Alta3Seg", new Vector2(0.06f, 1.20f), 5f,
            new List<BladeSegment> { new BladeSegment(0.048f, 0.30f), new BladeSegment(0.030f, 0.30f), new BladeSegment(0.012f, 0.25f) }, GrassAppearancePreset.DryVegetation);
        sp3Seg.ClumpSettings.BladesPerClump = 1;
        sp3Seg.ClumpSettings.TiltDegrees = 0f;
        sp3Seg.Appearance.TerrainColorInfluence = 0.22f;

        Mesh m1 = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp1Seg, geometryTier: 0, clumpBladeCount: 1);
        Mesh m2 = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp2Seg, geometryTier: 0, clumpBladeCount: 1);
        Mesh m3 = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp3Seg, geometryTier: 0, clumpBladeCount: 1);
        Mesh m3Tier1 = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp3Seg, geometryTier: 1, clumpBladeCount: 1);
        Mesh m3Tier2 = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp3Seg, geometryTier: 2, clumpBladeCount: 1);

        Texture2D lut = null;
        CreateTestTerrain(Vector3.zero, new Vector3(16f, 4f, 16f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GameObject container = new GameObject("__Sprint05_ParityContainer");

        try
        {
            // 1. Paridade exata de contagem de triângulos (1 seg -> 3 tri, 2 seg -> 5 tri, 3 seg -> 7 tri) e redução por LOD
            Assert.AreEqual(3, (int)(m1.GetIndexCount(0) / 3), "Perfil de 1 segmento deve gerar 3 triângulos no LOD 0.");
            Assert.AreEqual(5, (int)(m2.GetIndexCount(0) / 3), "Perfil de 2 segmentos deve gerar 5 triângulos no LOD 0.");
            Assert.AreEqual(7, (int)(m3.GetIndexCount(0) / 3), "Perfil de 3 segmentos deve preservar todos os 3 segmentos (7 tri) no LOD 0.");
            Assert.AreEqual(5, (int)(m3Tier1.GetIndexCount(0) / 3), "Tier 1 para 3 segmentos deve simplificar para 2 segmentos (5 tri).");
            Assert.AreEqual(1, (int)(m3Tier2.GetIndexCount(0) / 3), "Tier 2 deve simplificar para 1 triângulo.");

            // Dimensões métricas distinguíveis nos bounds das meshes de referência
            Assert.AreEqual(0.30f, m1.bounds.size.y, 0.01f);
            Assert.AreEqual(0.60f, m2.bounds.size.y, 0.01f);
            Assert.AreEqual(1.20f, m3.bounds.size.y, 0.01f);
            Assert.AreEqual(0.03f, m1.bounds.size.x, 0.005f);
            Assert.AreEqual(0.10f, m2.bounds.size.x, 0.005f);

            // 2. Paridade exata com ChunkMeshes: mesmas contagens de triângulos e largura proporcional sob escala 2x (UV0 em [0..1])
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, null);
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };

            List<GrassChunk> chunks3 = builder.BuildGrassChunksList(
                16, 1, 0f, layers, new List<BladeType> { sp3Seg }, 0.5f, 0.1f, 10f, 0f, 60000, 0f,
                minScaleMultiplier: 2f, maxScaleMultiplier: 2f, hasTerrainColorMap: true, deformationBoundsPadding: 0f,
                out GrassGenerationMetrics metrics3, randomSeed: 101, distributionMode: GrassDistributionMode.LegacyIndividual);

            Assert.Greater(metrics3.ResidentBlades, 0);
            Assert.AreEqual(metrics3.ResidentBlades * 7, metrics3.TotalTriangles,
                "ChunkMeshes e IndirectInstanced (LOD 0) devem gerar exatamente 7 triângulos/folha para perfil de 3 segmentos.");

            // Confirma largura do topo do segmento 0 escalada por 2x (0.048 * 2 = 0.096 m) e UV0 dentro de [0..1]
            Mesh chunkMesh = chunks3[0].ChunkMeshFilter.sharedMesh;
            Vector3[] verts = chunkMesh.vertices;
            Vector2[] uv0 = chunkMesh.uv;
            float seg0TopWidth = Vector3.Distance(verts[2], verts[3]);
            Assert.AreEqual(0.048f * 2f, seg0TopWidth, 0.002f, "Largura superior dos segmentos deve escalar proporcionalmente com scale.");
            for (int v = 0; v < uv0.Length; v++)
            {
                Assert.That(uv0[v].x, Is.InRange(0f, 1f), "UV0.x deve permanecer em [0..1] mesmo sob escala.");
                Assert.That(uv0[v].y, Is.InRange(0f, 1f), "UV0.y deve permanecer em [0..1].");
            }
            for (int c = 0; c < chunks3.Count; c++)
            {
                Object.DestroyImmediate(chunks3[c].ChunkMeshFilter.sharedMesh);
                Object.DestroyImmediate(chunks3[c].ChunkGameObject);
            }

            // 3. Paridade cromática por espécie: PaletteLUT.a codifica o índice [0..15] e varParams.w == 1 preserva TerrainColorInfluence == 0
            Vector4[] colParams = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
            Vector4[] varParams = new Vector4[GrassPaletteLutBuilder.MaxSupportedSpecies];
            GrassPaletteLutBuilder.BuildOrUpdateLut(new List<BladeType> { sp1Seg, sp2Seg, sp3Seg }, ref lut, colParams, varParams);

            for (int row = 0; row < 3; row++)
            {
                float alpha = lut.GetPixel(128, row).a;
                int decoded = Mathf.Clamp(Mathf.FloorToInt(alpha * GrassPaletteLutBuilder.MaxSupportedSpecies), 0, 15);
                Assert.AreEqual(row, decoded, $"Canal alfa da linha {row} da PaletteLUT deve decodificar exatamente para o índice {row}.");
                Assert.AreEqual(1f, varParams[row].w, 1e-4f, "Flag de presença de parâmetros por espécie deve ser 1.");
            }
            Assert.AreEqual(0f, colParams[0].x, 1e-5f, "TerrainColorInfluence == 0 explícito da espécie 0 deve ser preservado.");
            Assert.AreEqual(0.45f, colParams[1].x, 1e-4f);
            Assert.AreEqual(0.22f, colParams[2].x, 1e-4f);
        }
        finally
        {
            if (m1 != null) Object.DestroyImmediate(m1);
            if (m2 != null) Object.DestroyImmediate(m2);
            if (m3 != null) Object.DestroyImmediate(m3);
            if (m3Tier1 != null) Object.DestroyImmediate(m3Tier1);
            if (m3Tier2 != null) Object.DestroyImmediate(m3Tier2);
            if (lut != null) Object.DestroyImmediate(lut);
            Object.DestroyImmediate(container);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint05_ClumpOrientationAndIndividualTilt_CombinedDeterministicallyAndSharedAcrossPaths()
    {
        BladeType sp = new BladeType("TiltTest", new Vector2(0.06f, 0.8f), 5f,
            new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) }, GrassAppearancePreset.GreenMeadow);
        sp.ClumpSettings.BladesPerClump = 5;
        sp.ClumpSettings.DominantDirectionDegrees = 60f;
        sp.ClumpSettings.AngularDispersion = 0.25f;
        sp.ClumpSettings.TiltDegrees = 10f;
        sp.ClumpSettings.IndividualTiltVariationDegrees = 0f;

        // 1. Variação 0 preserva layout determinístico exato entre chamadas
        ClumpBladeLayout[] baseLayoutA = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, variantSeed: 42);
        ClumpBladeLayout[] baseLayoutB = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, variantSeed: 42);
        Assert.AreEqual(5, baseLayoutA.Length);
        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(baseLayoutA[i].LocalRotation, baseLayoutB[i].LocalRotation);
        }

        // 2. Com IndividualTiltVariationDegrees > 0, cada folha recebe inclinação individual determinística combinada à orientação do tufo
        sp.ClumpSettings.IndividualTiltVariationDegrees = 18f;
        ClumpBladeLayout[] tiltedA = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, variantSeed: 42);
        ClumpBladeLayout[] tiltedB = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, variantSeed: 42);

        int changedRotations = 0;
        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(tiltedA[i].LocalRotation, tiltedB[i].LocalRotation, "Inclinação individual deve ser estritamente determinística.");
            if (Quaternion.Angle(baseLayoutA[i].LocalRotation, tiltedA[i].LocalRotation) > 0.5f)
                changedRotations++;
            // Raiz local preservada sem deslocamento vertical
            Assert.AreEqual(0f, tiltedA[i].LocalRootOffset.y, 1e-6f);
        }
        Assert.GreaterOrEqual(changedRotations, 4, "Variação individual de inclinação deve diversificar as folhas do tufo.");

        // 3. Mesmo para perfil de 1 folha, inclinação base + variação individual são aplicadas na mesh de referência
        sp.ClumpSettings.BladesPerClump = 1;
        sp.ClumpSettings.TiltDegrees = 20f;
        sp.ClumpSettings.IndividualTiltVariationDegrees = 5f;
        Mesh singleMesh = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: 0, clumpBladeCount: 1, variantSeed: 42);
        try
        {
            // Ponta da folha inclinada deve deslocar-se horizontalmente mantendo a raiz em y=0
            Vector3[] verts = singleMesh.vertices;
            Assert.AreEqual(0f, verts[0].y, 1e-5f, "Raiz da folha individual inclinada deve permanecer em Y=0.");
            Vector3 tip = verts[verts.Length - 1];
            Assert.Greater(new Vector2(tip.x, tip.z).magnitude, 0.15f, "Folha de 1 haste com TiltDegrees=20° deve inclinar visivelmente.");
        }
        finally
        {
            Object.DestroyImmediate(singleMesh);
        }
    }

    [Test]
    public void Sprint05_DenseCellsSmallestAndLargestProfiles_SplitsMeshesZeroTruncationValidIndices()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(16f, 4f, 16f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        // Pinta 100% do terreno com camada 0 para maximizar densidade em todas as células
        float[,,] allGrass = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++)
                allGrass[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, allGrass);

        GameObject container = new GameObject("__Sprint05_DenseSplitContainer");

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };

            // Menor perfil (0 segmentos · 3 vértices/folha · 3 folhas/tufo)
            BladeType smallest = new BladeType("Menor0Seg", new Vector2(0.025f, 0.20f), 5f, new List<BladeSegment>(), GrassAppearancePreset.DryVegetation);
            smallest.ClumpSettings.BladesPerClump = 3;

            // Maior perfil (4 segmentos · 19 vértices/folha · 8 folhas/tufo = 152 vértices/tufo)
            BladeType largest = new BladeType("Maior4Seg", new Vector2(0.10f, 1.35f), 5f,
                new List<BladeSegment>
                {
                    new BladeSegment(0.08f, 0.22f),
                    new BladeSegment(0.06f, 0.22f),
                    new BladeSegment(0.04f, 0.22f),
                    new BladeSegment(0.02f, 0.20f)
                }, GrassAppearancePreset.GreenMeadow);
            largest.ClumpSettings.BladesPerClump = 8;

            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, null);

            void AssertProfileSplitsCleanly(BladeType profile, int maxVertsPerSubmesh, bool expectMultipleParts, bool expectUInt32 = false)
            {
                List<GrassChunk> chunks = builder.BuildGrassChunksList(
                    chunkSize: 16,
                    grassDensity: 4,
                    leafDispersion: 0.2f,
                    grassLayersList: layers,
                    bladeTypesList: new List<BladeType> { profile },
                    minTextureWeight: 0.1f,
                    perlinNoiseScale: 0.1f,
                    clumpingScale: 10f,
                    minimumAcceptableNoise: 0f,
                    maxVerticesPerChunk: maxVertsPerSubmesh,
                    terrainNormalBlend: 0.7f,
                    minScaleMultiplier: 0.9f,
                    maxScaleMultiplier: 1.1f,
                    hasTerrainColorMap: true,
                    deformationBoundsPadding: 0.5f,
                    out GrassGenerationMetrics metrics,
                    randomSeed: 2027,
                    distributionMode: GrassDistributionMode.Clumps,
                    targetBladesPerSquareMeter: 40f,
                    noiseSpaceMode: GrassNoiseSpaceMode.WorldMeters
                );

                Assert.Greater(metrics.PotentialBlades, 5000, $"[{profile.Name}] Deve amostrar célula densa.");
                Assert.AreEqual(0, metrics.TruncatedBladesByVertexLimit, $"[{profile.Name}] Nenhuma célula/folha pode ser truncada pelo limite de vértices.");
                Assert.AreEqual(metrics.PotentialBlades, metrics.ResidentBlades, $"[{profile.Name}] Folhas emitidas devem igualar exatamente as folhas solicitadas antes do LOD.");

                if (expectMultipleParts)
                    Assert.Greater(chunks.Count, 1, $"[{profile.Name}] Deve dividir automaticamente em múltiplas submalhas.");

                bool sawUInt32 = false;
                for (int c = 0; c < chunks.Count; c++)
                {
                    Mesh m = chunks[c].ChunkMeshFilter.sharedMesh;
                    Assert.IsNotNull(m);
                    Assert.Greater(m.vertexCount, 0);
                    Assert.LessOrEqual(m.vertexCount, maxVertsPerSubmesh, $"[{profile.Name}] Submalha {c} excedeu maxVerticesPerChunk.");

                    if (m.vertexCount > 65000)
                    {
                        Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt32, m.indexFormat, "Malha > 65.000 vértices deve usar IndexFormat.UInt32.");
                        sawUInt32 = true;
                    }
                    else
                    {
                        Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt16, m.indexFormat);
                    }

                    int[] tris = m.triangles;
                    Assert.Greater(tris.Length, 0);
                    Assert.AreEqual(0, tris.Length % 3);
                    for (int t = 0; t < tris.Length; t++)
                    {
                        Assert.GreaterOrEqual(tris[t], 0, "Índice negativo detectado.");
                        Assert.Less(tris[t], m.vertexCount, "Índice fora do limite de vértices detectado.");
                    }

                    Object.DestroyImmediate(m);
                    Object.DestroyImmediate(chunks[c].ChunkGameObject);
                }

                if (expectUInt32)
                    Assert.IsTrue(sawUInt32, "Teste UInt32 deve exercitar efetivamente uma malha com > 65.000 vértices.");
            }

            // 1. Menor perfil com limite apertado (2.500 vértices) -> múltiplas submalhas UInt16, 0 truncamento
            AssertProfileSplitsCleanly(smallest, maxVertsPerSubmesh: 2500, expectMultipleParts: true);

            // 2. Maior perfil com limite apertado (4.000 vértices) -> dezenas de submalhas UInt16, 0 truncamento
            AssertProfileSplitsCleanly(largest, maxVertsPerSubmesh: 4000, expectMultipleParts: true);

            // 3. Maior perfil permitindo > 65.535 vértices (100.000) -> ativa UInt32 automaticamente com índices 100% válidos
            AssertProfileSplitsCleanly(largest, maxVertsPerSubmesh: 100000, expectMultipleParts: true, expectUInt32: true);
        }
        finally
        {
            Object.DestroyImmediate(container);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint06_BezierCurvatureAndAxialTwist_PreservesRootValidNormalsNoFaceInversionAndLegacyZeroDefault()
    {
        // 1. Identidade exata quando bend == 0 e twist == 0 (preserva perfis antigos)
        GrassBladeDeformationUtility.EvaluateSectionDeformation(
            new Vector3(0f, 0.5f, 0f), new Vector3(0.04f, 0f, 0f),
            Vector3.up, Vector3.forward, Vector3.back,
            height01: 0.5f, totalBladeHeight: 1f, isSegmented: true,
            bendAmount: 0f, signedTwistDegrees: 0f,
            out Vector3 idPos, out Vector3 idNorm, out Vector3 idTan);
        Assert.AreEqual(new Vector3(0.04f, 0.5f, 0f), idPos);
        Assert.AreEqual(Vector3.back, idNorm);
        Assert.AreEqual(Vector3.up, idTan);

        // 2. Testa 4 perfis (1, 2, 3 e 4 segmentos) nos 3 níveis de LOD (0, 1 e 2)
        BladeType[] profiles =
        {
            new BladeType("1Seg", new Vector2(0.045f, 0.30f), 5f, new List<BladeSegment> { new BladeSegment(0.022f, 0.55f) }),
            new BladeType("2Seg", new Vector2(0.085f, 0.60f), 5f, new List<BladeSegment> { new BladeSegment(0.055f, 0.45f), new BladeSegment(0.022f, 0.35f) }),
            new BladeType("3Seg", new Vector2(0.065f, 1.15f), 5f, new List<BladeSegment> { new BladeSegment(0.050f, 0.30f), new BladeSegment(0.032f, 0.30f), new BladeSegment(0.014f, 0.25f) }),
            new BladeType("4Seg", new Vector2(0.090f, 1.30f), 5f, new List<BladeSegment> { new BladeSegment(0.072f, 0.22f), new BladeSegment(0.052f, 0.22f), new BladeSegment(0.032f, 0.22f), new BladeSegment(0.014f, 0.20f) })
        };

        float[] testTwists = { -120f, -55f, 0f, 35f, 90f, 120f };

        for (int p = 0; p < profiles.Length; p++)
        {
            BladeType sp = profiles[p];
            sp.ClumpSettings.BladesPerClump = 1;
            sp.ClumpSettings.TiltDegrees = 0f;

            for (int tier = 0; tier <= 2; tier++)
            {
                bool isSeg = GrassMeshBuilder.ResolveSegmentsForGeometryTier(sp, tier) > 0;
                Mesh straight = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, tier, 1, bakedCurvatureStrength: 0f, bakedSignedTwistDegrees: 0f);
                Mesh deformed = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, tier, 1, bakedCurvatureStrength: 0.55f, bakedSignedTwistDegrees: 75f);

                try
                {
                    Vector3[] sv = straight.vertices;
                    Vector3[] dv = deformed.vertices;
                    Vector2[] su = straight.uv;
                    Vector2[] du = deformed.uv;
                    Color[] sc = straight.colors;
                    Color[] dc = deformed.colors;
                    int[] tris = deformed.triangles;

                    Assert.AreEqual(sv.Length, dv.Length);

                    // Raiz fixa em t=0, UV0 e gradiente (color.a) 100% preservados em TODOS os LODs
                    for (int v = 0; v < dv.Length; v++)
                    {
                        if (du[v].y <= 1e-4f)
                            Assert.AreEqual(0f, Vector3.Distance(sv[v], dv[v]), 1e-6f, $"[{sp.Name} LOD {tier}] Raiz não pode deslocar com curvatura/torção.");
                        Assert.AreEqual(su[v].x, du[v].x, 1e-5f);
                        Assert.AreEqual(su[v].y, du[v].y, 1e-5f);
                        Assert.AreEqual(sc[v].a, dc[v].a, 1e-5f);
                    }

                    // LOD 2 (1 triângulo) mantém silhueta simples sem curvatura/torção
                    if (!isSeg)
                    {
                        for (int v = 0; v < dv.Length; v++)
                            Assert.AreEqual(0f, Vector3.Distance(sv[v], dv[v]), 1e-6f, "LOD 2 (1 triângulo) deve preservar silhueta simples.");
                        continue;
                    }

                    // Nenhuma inversão de face em toda a malha curvada + torcida
                    for (int ti = 0; ti < tris.Length; ti += 3)
                    {
                        Vector3 a = dv[tris[ti]];
                        Vector3 b = dv[tris[ti + 1]];
                        Vector3 c = dv[tris[ti + 2]];
                        Vector3 triN = Vector3.Cross(b - a, c - a);
                        Assert.Greater(triN.sqrMagnitude, 1e-12f, $"[{sp.Name} LOD {tier}] Triângulo degenerado detectado.");
                        float avgT = Mathf.Clamp01((du[tris[ti]].y + du[tris[ti + 1]].y + du[tris[ti + 2]].y) / 3f);
                        GrassBladeDeformationUtility.EvaluateSectionDeformation(
                            new Vector3(0f, sp.BladeSize.y * avgT, 0f), Vector3.zero,
                            Vector3.up, Vector3.forward, Vector3.back,
                            avgT, sp.BladeSize.y, isSegmented: true, bendAmount: 0.55f, signedTwistDegrees: 75f,
                            out _, out Vector3 analyticalN, out _);
                        Assert.Greater(Vector3.Dot(triN.normalized, analyticalN), 0f,
                            $"[{sp.Name} LOD {tier}] Inversão de face detectada no triângulo {ti / 3}.");
                    }
                }
                finally
                {
                    Object.DestroyImmediate(straight);
                    Object.DestroyImmediate(deformed);
                }
            }
        }

        // 3. Validação analítica de normais unitárias e ortogonais à tangente e à largura para -120°..+120°
        for (int k = 0; k < testTwists.Length; k++)
        {
            float tw = testTwists[k];
            for (int step = 0; step <= 10; step++)
            {
                float t = step / 10f;
                Vector3 lat = new Vector3(0.04f * (1f - t), 0f, 0f);
                GrassBladeDeformationUtility.EvaluateSectionDeformation(
                    new Vector3(0f, t, 0f), lat,
                    Vector3.up, Vector3.forward, Vector3.back,
                    t, 1f, isSegmented: true, bendAmount: 0.5f, signedTwistDegrees: tw,
                    out Vector3 pos, out Vector3 n, out Vector3 tan);

                Assert.IsFalse(float.IsNaN(pos.x) || float.IsNaN(n.x));
                Assert.AreEqual(1f, n.magnitude, 1e-4f, "Normal deve permanecer unitária sob curvatura e torção.");
                Assert.AreEqual(0f, Mathf.Abs(Vector3.Dot(n, tan)), 1e-4f, "Normal deve permanecer ortogonal à tangente local.");
                if (t == 0f)
                {
                    Assert.AreEqual(lat, pos, "Em t=0 (raiz), posição deve ser estritamente preservada.");
                }
            }
        }
    }

    [Test]
    public void Sprint06_ChunkMeshesCurvatureTwistAndMinClumpLimit_UpdatesBoundsNormalsAndNeverTruncates()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(16f, 4f, 16f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GameObject container = new GameObject("__Sprint06_ChunkTwistContainer");
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };

            BladeType sp = new BladeType("TwistedTall", new Vector2(0.08f, 1.10f), 5f,
                new List<BladeSegment> { new BladeSegment(0.06f, 0.35f), new BladeSegment(0.03f, 0.35f) });
            sp.ClumpSettings.BladesPerClump = 8; // 8 × 11 = 88 vértices por tufo

            GrassMeshBuilder builder = new GrassMeshBuilder(proc, container.transform, null);

            // 1. Limite extremo (maxVerticesPerChunk = 10 < 88 vértices do maior tufo) é elevado com segurança sem truncar!
            List<GrassChunk> tinyLimitChunks = builder.BuildGrassChunksList(
                16, 1, 0f, layers, new List<BladeType> { sp }, 0.5f, 0.1f, 10f, 0f,
                maxVerticesPerChunk: 10, terrainNormalBlend: 0f, minScaleMultiplier: 1f, maxScaleMultiplier: 1f,
                hasTerrainColorMap: true, deformationBoundsPadding: 0.5f, out GrassGenerationMetrics tinyMetrics,
                randomSeed: 303, distributionMode: GrassDistributionMode.Clumps, targetBladesPerSquareMeter: 8f,
                bladeCurvatureStrength: 0.45f, bladeCurvatureVariation: 0.2f, bladeTwistDegrees: 60f, bladeTwistVariation: 0.2f);

            Assert.Greater(tinyMetrics.ResidentBlades, 0);
            Assert.AreEqual(0, tinyMetrics.TruncatedBladesByVertexLimit, "Mesmo com maxVerticesPerChunk < 1 tufo, o limite mínimo compatível deve impedir truncamento.");
            Assert.AreEqual(tinyMetrics.PotentialBlades, tinyMetrics.ResidentBlades);

            // Confirma que todos os vértices deformados cabem dentro dos bounds atualizados da mesh
            for (int c = 0; c < tinyLimitChunks.Count; c++)
            {
                Mesh m = tinyLimitChunks[c].ChunkMeshFilter.sharedMesh;
                Vector3[] verts = m.vertices;
                Vector3[] norms = m.normals;
                Bounds mb = m.bounds;
                for (int v = 0; v < verts.Length; v++)
                {
                    Assert.IsTrue(mb.Contains(verts[v]), "Todos os vértices curvados/torcidos devem permanecer dentro dos bounds da mesh.");
                    Assert.AreEqual(1f, norms[v].magnitude, 1e-3f, "Normais recalculadas devem ser unitárias.");
                }
                Object.DestroyImmediate(m);
                Object.DestroyImmediate(tinyLimitChunks[c].ChunkGameObject);
            }
        }
        finally
        {
            Object.DestroyImmediate(container);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint06_ControllerTwistDefaultsPerSpeciesShapeAndBoundsMargin_LiveWithoutResampling()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(32f, 6f, 32f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        try
        {
            GrassGenerationController ctrl = AddLegacyController(terrainGo);
            ctrl.BladeTypesList.Clear();
            BladeType bt = new BladeType("ShapeSp", new Vector2(0.08f, 1.0f), 5f,
                new List<BladeSegment> { new BladeSegment(0.05f, 0.45f), new BladeSegment(0.02f, 0.35f) });
            ctrl.BladeTypesList.Add(bt);

            // 1. Padrão estritamente 0 preserva perfis antigos
            Assert.AreEqual(0f, ctrl.BladeTwistDegrees, 1e-6f, "Torção padrão deve ser 0° para preservar perfis antigos.");
            Assert.IsFalse(bt.ClumpSettings.UseCustomBladeShape, "Sobrescrita por espécie deve iniciar desligada.");

            // 2. Alterar torção ao vivo NÃO exige reamostragem (hash de geração permanece idêntico)
            int hashBefore = ctrl.ComputeGenerationConfigHash();
            float marginZero = ctrl.CalculateMaxDeformationMargin();

            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(ctrl);
            so.FindProperty("_bladeCurvatureStrength").floatValue = 0.45f;
            so.FindProperty("_bladeTwistDegrees").floatValue = 65f;
            so.ApplyModifiedPropertiesWithoutUndo();

            Assert.AreEqual(hashBefore, ctrl.ComputeGenerationConfigHash(), "Curvatura e torção ao vivo no shader não devem invalidar o hash de geração.");
            Assert.Greater(ctrl.CalculateMaxDeformationMargin(), marginZero, "Limites de deformação devem crescer quando curvatura e torção são ativadas.");

            // 3. Presets salvam e restauram torção integralmente
            ctrl.ApplyLushFieldPreset(205f);
            Assert.IsTrue(ctrl.RestorePreviousPreset());
            Assert.AreEqual(65f, ctrl.BladeTwistDegrees, 0.01f);

            // 4. Parâmetros artísticos por espécie (Relva Alpina / Encosta Seca / Prado Largo / Capim Alto)
            List<BladeType> fourBiomes = CampoMultibiomaSceneBuilder.CreateFourDistinctBiomeSpecies();
            Assert.AreEqual(4, fourBiomes.Count);
            Assert.IsTrue(fourBiomes[0].ClumpSettings.UseCustomBladeShape);
            Assert.AreEqual(0.30f, fourBiomes[0].ClumpSettings.BladeCurvature, 1e-3f); // Prado Largo
            Assert.AreEqual(15f, fourBiomes[0].ClumpSettings.MaxTwistDegrees, 1e-3f);
            Assert.AreEqual(0.52f, fourBiomes[1].ClumpSettings.BladeCurvature, 1e-3f); // Capim Alto
            Assert.AreEqual(35f, fourBiomes[1].ClumpSettings.MaxTwistDegrees, 1e-3f);
            Assert.AreEqual(0.28f, fourBiomes[2].ClumpSettings.BladeCurvature, 1e-3f); // Encosta Seca
            Assert.AreEqual(20f, fourBiomes[2].ClumpSettings.MaxTwistDegrees, 1e-3f);
            Assert.AreEqual(0.12f, fourBiomes[3].ClumpSettings.BladeCurvature, 1e-3f); // Relva Alpina
            Assert.AreEqual(5f, fourBiomes[3].ClumpSettings.MaxTwistDegrees, 1e-3f);
            Assert.Greater(fourBiomes[3].ClumpSettings.Stiffness, fourBiomes[1].ClumpSettings.Stiffness,
                "Relva Alpina deve ter rigidez maior que Capim Alto.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void DemoMode_RepeatedToggleCameraRecoveryWindWithoutRegenAndNoDuplicates()
    {
        // Desativa temporariamente qualquer Main Camera pré-existente da cena de EditMode
        List<Camera> preExistingCams = new List<Camera>();
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (c != null && c.enabled)
            {
                c.enabled = false;
                preExistingCams.Add(c);
            }
        }

        CreateTestTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GameObject camGo1 = new GameObject("DemoCam1");
        Camera cam1 = camGo1.AddComponent<Camera>();
        cam1.tag = "MainCamera";
        camGo1.transform.position = new Vector3(20f, 6f, 20f);
        camGo1.transform.LookAt(new Vector3(32f, 0f, 32f));

        GameObject camGo2 = null;
        GrassDemoController demo = null;

        try
        {
            GrassGenerationController ctrl = AddLegacyController(terrainGo);
            ctrl.InjectDefaultTestData();

            demo = GrassDemoController.EnsureSingletonInstance();
            // Chamar EnsureSingletonInstance novamente ou tentar criar duplicata nunca gera dois controladores
            GrassDemoController demoAgain = GrassDemoController.EnsureSingletonInstance();
            Assert.AreSame(demo, demoAgain);
            GameObject dupGo = new GameObject("DupDemo");
            dupGo.AddComponent<GrassDemoController>();
            Assert.AreSame(demo, GrassDemoController.EnsureSingletonInstance());
            Assert.AreEqual(1, Object.FindObjectsByType<GrassDemoController>(FindObjectsSortMode.None).Length,
                "Nunca deve existir mais de um GrassDemoController na cena.");

            // 1. Alternância repetida (12x) entre Inspetor e Jogador (Bola) -> sem objetos duplicados
            for (int i = 0; i < 12; i++)
            {
                demo.ToggleControlMode();
                demo.StepSimulation(0.016f, Vector3.forward, Vector2.up, Vector2.zero, false, 0f, false, false);
            }

            Assert.AreEqual(GrassDemoController.ControlMode.Inspector, demo.CurrentMode);
            int ballCount = 0;
            foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            {
                if (go.name == GrassBallController.BallObjectName) ballCount++;
            }
            Assert.AreEqual(1, ballCount, "Alternância repetida entre modos nunca pode criar esferas duplicadas.");

            // 2. Alteração de vento em tempo real não invalida o hash de geração (0 regeneração)
            int hashBefore = ctrl.ComputeGenerationConfigHash();
            demo.SetWindRuntime(false, 0f);
            Assert.IsFalse(ctrl.IsWindEnabled);
            Assert.AreEqual(0f, ctrl.WindStrength, 1e-4f);
            demo.SetWindRuntime(true, 1.9f);
            Assert.IsTrue(ctrl.IsWindEnabled);
            Assert.AreEqual(1.9f, ctrl.WindStrength, 1e-4f);
            Assert.AreEqual(hashBefore, ctrl.ComputeGenerationConfigHash(),
                "Alteração de vento em runtime não deve exigir regeneração.");

            // 3. Recuperação da câmera após troca de cena com esfera ativa
            demo.SetControlMode(GrassDemoController.ControlMode.PlayerBall);
            Assert.IsNotNull(demo.BallController.BallObject);

            Object.DestroyImmediate(camGo1);
            camGo1 = null;

            camGo2 = new GameObject("DemoCam2");
            Camera cam2 = camGo2.AddComponent<Camera>();
            cam2.tag = "MainCamera";
            camGo2.transform.position = new Vector3(40f, 10f, 40f);
            camGo2.transform.LookAt(new Vector3(32f, 0f, 32f));

            demo.HandleSceneTransition();
            Assert.AreSame(cam2, demo.FreeCamera.TrackedCamera, "Câmera deve ser recuperada automaticamente após troca de cena.");
            Assert.IsNotNull(demo.BallController.BallObject, "Esfera deve ser recriada no novo terreno quando em Modo Jogador.");
            Assert.IsTrue(ctrl.CanInteract);
            Assert.AreSame(demo.BallController.BallTransform, ctrl.PlayerTransform);

            // Confirma apenas 1 esfera após troca de cena
            int ballsAfterSwitch = 0;
            foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            {
                if (go.name == GrassBallController.BallObjectName) ballsAfterSwitch++;
            }
            Assert.AreEqual(1, ballsAfterSwitch, "Troca de cena com esfera ativa não pode deixar esferas duplicadas.");
        }
        finally
        {
            if (demo != null)
            {
                demo.BallController.Dispose();
                Object.DestroyImmediate(demo.gameObject);
            }
            if (camGo1 != null) Object.DestroyImmediate(camGo1);
            if (camGo2 != null) Object.DestroyImmediate(camGo2);
            foreach (Camera c in preExistingCams)
                if (c != null) c.enabled = true;
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint07_DemoThreeStateInteractionStatusAndControllerCache()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(32f, 4f, 32f), out var terrainGo, out _, out var td, out var l0, out var l1);
        GameObject dummyTarget = new GameObject("DummyBallTarget");
        try
        {
            GrassGenerationController ctrl = AddLegacyController(terrainGo);
            GrassRuntimeControls controls = new GrassRuntimeControls();
            controls.SyncInitialFromScene();

            Assert.GreaterOrEqual(controls.CachedControllerCount, 1, "Controladores da cena devem estar em cache.");
            Assert.AreEqual(GrassRuntimeControls.InteractionStatus.ArmedWaitingTarget, controls.GetInteractionStatus(null),
                "Sem esfera conectada e interação ligada, estado deve ser ArmedWaitingTarget.");
            Assert.AreEqual(GrassRuntimeControls.InteractionStatus.Active, controls.GetInteractionStatus(dummyTarget.transform),
                "Com esfera conectada e interação ligada, estado deve ser Active.");

            controls.SetInteraction(dummyTarget.transform, enabled: false, radius: 3f);
            Assert.AreEqual(GrassRuntimeControls.InteractionStatus.Disabled, controls.GetInteractionStatus(dummyTarget.transform),
                "Com interação desligada, estado deve ser Disabled mesmo com esfera presente.");
            Assert.IsFalse(ctrl.CanInteract);
        }
        finally
        {
            Object.DestroyImmediate(dummyTarget);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint07_FourLodRegimes_DeterministicNestedSubsetsAndMonotonicTriangleReduction()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 6f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            BladeType sp = new BladeType("LodSp", new Vector2(0.06f, 0.7f), 5f,
                new List<BladeSegment> { new BladeSegment(0.04f, 0.45f), new BladeSegment(0.02f, 0.35f) });
            sp.ClumpSettings.BladesPerClump = 5;
            sp.ClumpSettings.RootFill.Enabled = true;
            sp.ClumpSettings.RootFill.MaxFillBlades = 5;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 2, TargetBladesPerSquareMeter = 16f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters, MinimumAcceptableNoise = 0f,
                MinTextureWeight = 0.1f, MinScaleMultiplier = 1f, MaxScaleMultiplier = 1f, Seed = 2027
            };
            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, new List<BladeType> { sp }, settings);

            // 1. Prova de subconjuntos determinísticos aninhados: 20% ⊂ 60% ⊂ 100%
            List<GrassBladeSample> b20 = new List<GrassBladeSample>();
            List<GrassBladeSample> b60 = new List<GrassBladeSample>();
            List<GrassBladeSample> b100 = new List<GrassBladeSample>();
            sampler.SampleCellRangeProgressive(0, 32, 0, 32, 0f, 0.20f, b20, out _, out _);
            sampler.SampleCellRangeProgressive(0, 32, 0, 32, 0f, 0.60f, b60, out _, out _);
            sampler.SampleCellRangeProgressive(0, 32, 0, 32, 0f, 1.00f, b100, out _, out _);

            Assert.Greater(b20.Count, 10);
            Assert.Greater(b60.Count, b20.Count);
            Assert.Greater(b100.Count, b60.Count);
            HashSet<Vector3> set60 = new HashSet<Vector3>();
            HashSet<Vector3> set100 = new HashSet<Vector3>();
            foreach (var s in b60) set60.Add(s.RootWorldPosition);
            foreach (var s in b100) set100.Add(s.RootWorldPosition);
            foreach (var s in b20) Assert.IsTrue(set60.Contains(s.RootWorldPosition), "Subconjunto 20% deve estar contido em 60%.");
            foreach (var s in b60) Assert.IsTrue(set100.Contains(s.RootWorldPosition), "Subconjunto 60% deve estar contido em 100%.");

            // 2. Comparação de custo teórico dos 4 regimes + 7 vs 9 faixas na faixa distante (150 m)
            GrassLodSettings lodRef = new GrassLodSettings();
            lodRef.SetCustomBands(new[] { new GrassLodBand(205f, 1f, 0, 1f, 1f, 1f, 1f) });
            GrassLodSettings lod7 = new GrassLodSettings();
            lod7.ApplyPreset(GrassLodPreset.ContinuousField7Bands, 205f, 1f);
            GrassLodSettings lod9 = new GrassLodSettings();
            lod9.ApplyPreset(GrassLodPreset.LushField9Bands, 205f, 1f);

            int refTrisAt150 = lodRef.GetBand(0).EstimateTrianglesPerClump(5, 5, true);
            int band7At150 = lod7.EvaluateBandIndex(150f);
            int band9At150 = lod9.EvaluateBandIndex(150f);
            float costRef = refTrisAt150 * 1.0f;
            float cost7 = lod7.GetBand(band7At150).EstimateTrianglesPerClump(5, 5, true) * lod7.GetBand(band7At150).DensityFraction;
            float cost9 = lod9.GetBand(band9At150).EstimateTrianglesPerClump(5, 5, true) * lod9.GetBand(band9At150).DensityFraction;

            Assert.Less(cost7, costRef * 0.10f, "Preset 7 faixas deve reduzir > 90% dos triângulos a 150 m.");
            Assert.Less(cost9, costRef * 0.10f, "Preset 9 faixas deve reduzir > 90% dos triângulos a 150 m.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    private static int CountLitPixels(Texture2D tex, int xMin, int xMax, int yMin, int yMax, out int minX, out int maxX, out int minY, out int maxY)
    {
        int count = 0;
        minX = int.MaxValue; maxX = -1; minY = int.MaxValue; maxY = -1;
        for (int y = yMin; y < yMax; y++)
        {
            for (int x = xMin; x < xMax; x++)
            {
                Color c = tex.GetPixel(x, y);
                if (c.r > 0.05f || c.g > 0.05f || c.b > 0.05f)
                {
                    count++;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        return count;
    }

    private static bool HasLitPixelInRect(Texture2D tex, int xMin, int xMax, int yMin, int yMax)
    {
        for (int y = yMin; y < yMax; y++)
        {
            for (int x = xMin; x < xMax; x++)
            {
                Color c = tex.GetPixel(x, y);
                if (c.r > 0.05f || c.g > 0.05f || c.b > 0.05f)
                    return true;
            }
        }
        return false;
    }

    private static List<GrassBladeSample> CreateDummySamples(int count)
    {
        List<GrassBladeSample> list = new List<GrassBladeSample>(count);
        for (int i = 0; i < count; i++)
        {
            list.Add(new GrassBladeSample
            {
                RootWorldPosition = new Vector3(i * 0.05f, 0f, 0f),
                TerrainNormal = Vector3.up,
                Scale = 1f,
                BladeRandom01 = 0.5f,
                BaseColor = Color.white
            });
        }
        return list;
    }

    private static void CreateTestTerrain(
        Vector3 position,
        Vector3 size,
        out GameObject terrainGo,
        out Terrain terrain,
        out TerrainData terrainData,
        out TerrainLayer grassLayer,
        out TerrainLayer roadLayer)
    {
        terrainData = new TerrainData
        {
            heightmapResolution = 33,
            alphamapResolution = 32,
            size = size
        };

        grassLayer = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        roadLayer = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        terrainData.terrainLayers = new[] { grassLayer, roadLayer };

        float[,,] alphamaps = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
        {
            for (int x = 0; x < 32; x++)
            {
                bool isGrassHalf = x < 16;
                alphamaps[z, x, 0] = isGrassHalf ? 1f : 0f;
                alphamaps[z, x, 1] = isGrassHalf ? 0f : 1f;
            }
        }
        terrainData.SetAlphamaps(0, 0, alphamaps);

        terrainGo = new GameObject("TestDisplacedTerrain");
        terrainGo.transform.position = position;
        terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = terrainData;
    }

    private static void CleanupTestTerrain(GameObject terrainGo, TerrainData terrainData, TerrainLayer grassLayer, TerrainLayer roadLayer)
    {
        if (terrainGo != null) Object.DestroyImmediate(terrainGo);
        if (terrainData != null) Object.DestroyImmediate(terrainData);
        if (grassLayer != null) Object.DestroyImmediate(grassLayer);
        if (roadLayer != null) Object.DestroyImmediate(roadLayer);
    }

    [Test]
    public void Sprint07_1_SmoothLod_PerRootDensityFade_Geomorphing_WidthCompensation_AndConservativeSelection()
    {
        GrassLodSettings lod = new GrassLodSettings();
        lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 250f, nearMultiplier: 1f);
        lod.SmoothLod.Enabled = true;
        lod.SmoothLod.PerRootDistance = true;
        lod.SmoothLod.DeterministicDensityFade = true;
        lod.SmoothLod.GeometryMorphing = true;
        lod.SmoothLod.ContinuousWidthCompensation = true;
        lod.SmoothLod.TransitionRatio = 0.25f;
        lod.SmoothLod.MinimumTransitionWidth = 2f;
        lod.SmoothLod.MaximumTransitionWidth = 20f;
        lod.SmoothLod.RootDistanceJitter = 0.15f;
        lod.SmoothLod.DensityFadeSoftness = 0.08f;
        lod.SmoothLod.WidthCompensationStrength = 0.85f;

        // 1. Janelas parametrizadas crescentes, positivas e dentro dos limites
        for (int i = 0; i < lod.ActiveBandCount - 1; i++)
        {
            lod.ComputeSmoothTransitionWindow(i, out float tStart, out float tEnd);
            float width = tEnd - tStart;
            Assert.Greater(tEnd, tStart, $"Janela da faixa {i} deve ter tEnd > tStart.");
            Assert.LessOrEqual(width, lod.SmoothLod.MaximumTransitionWidth + 1e-3f, $"Largura da faixa {i} excedeu o máximo.");
            float boundary = lod.GetBand(i).MaxDistance;
            Assert.LessOrEqual(tStart, boundary, $"tStart da faixa {i} deve iniciar antes ou na fronteira nominal.");
            Assert.GreaterOrEqual(tEnd, boundary, $"tEnd da faixa {i} deve terminar na fronteira nominal ou depois dela.");
        }

        // 2. Seleção conservadora mantém faixa detalhada até que chunkMinDistance ultrapasse tEnd
        lod.ComputeSmoothTransitionWindow(3, out _, out float band3End); // Fronteira 45 m (100% -> 65%)
        Assert.AreEqual(3, lod.EvaluateBandIndexConservative(45f), "No limite nominal 45m, chunk ainda deve permanecer na faixa 3 (conservadora).");
        Assert.AreEqual(3, lod.EvaluateBandIndexConservative(band3End - 0.1f), "Antes de tEnd, chunk deve permanecer na faixa 3.");
        Assert.GreaterOrEqual(lod.EvaluateBandIndexConservative(band3End + 0.5f), 4, "Após tEnd, chunk pode descer para a faixa 4.");

        // 3. Cobertura integral a 100% e redução estocástica determinística progressiva por raiz
        lod.EvaluateContinuousLodAtRoot(10f, 0.99f, 1, 2.5f, out float dNear, out float visNear, out _, out _, out _);
        Assert.AreEqual(1f, dNear, 1e-4f, "A 10m a densidade efetiva deve ser 100%.");
        Assert.AreEqual(1f, visNear, 1e-4f, "Em densidade 100%, nenhuma folha pode encolher mesmo com clumpRandom01=0.99.");

        // Na transição 3->4 (45m: 100% -> 65%), raízes com random alto somem antes das raízes com random baixo
        lod.EvaluateContinuousLodAtRoot(46.5f, 0.20f, 3, 2.5f, out float dMidLow, out float visMidLow, out _, out float wMid, out float heatMid);
        lod.EvaluateContinuousLodAtRoot(46.5f, 0.92f, 3, 2.5f, out float dMidHigh, out float visMidHigh, out _, out _, out _);
        Assert.Less(dMidLow, 1f);
        Assert.Greater(dMidLow, 0.60f);
        Assert.AreEqual(1f, visMidLow, 1e-3f, "Raiz com random=0.20 deve permanecer 100% visível quando densidade > 0.65.");
        Assert.Less(visMidHigh, 0.2f, "Raiz com random=0.92 deve encolher quando a densidade cai abaixo de 0.85.");
        Assert.Greater(wMid, 1.05f, "Compensação contínua de largura deve aumentar ao reduzir densidade.");
        Assert.Greater(heatMid, 0.5f, "Calor de transição deve ser alto próximo ao centro da janela.");

        // Determinismo: chamadas repetidas com mesmos parâmetros retornam exatamente o mesmo resultado
        lod.EvaluateContinuousLodAtRoot(46.5f, 0.92f, 3, 2.5f, out float dRep, out float visRep, out _, out float wRep, out float heatRep);
        Assert.AreEqual(dMidHigh, dRep, 1e-6f);
        Assert.AreEqual(visMidHigh, visRep, 1e-6f);
        Assert.Greater(wRep, 1f);
        Assert.GreaterOrEqual(heatRep, 0f);

        // 4. Geomorphing monotônico 0 -> 1 na transição de GeometryTier (faixa 2 -> 3: tier 0 -> 1 em 25m)
        lod.ComputeSmoothTransitionWindow(2, out float gStart, out float gEnd);
        lod.EvaluateContinuousLodAtRoot(gStart - 4f, 0.5f, 2, 2.5f, out _, out _, out float morphBefore, out _, out float heatOutside);
        lod.EvaluateContinuousLodAtRoot((gStart + gEnd) * 0.5f, 0.5f, 2, 2.5f, out _, out _, out float morphMid, out _, out float heatCenter);
        lod.EvaluateContinuousLodAtRoot(gEnd + 4f, 0.5f, 2, 2.5f, out _, out _, out float morphAfter, out _, out _);
        Assert.AreEqual(0f, morphBefore, 1e-4f);
        Assert.AreEqual(0.5f, morphMid, 0.05f);
        Assert.AreEqual(1f, morphAfter, 1e-4f);
        Assert.AreEqual(0f, heatOutside, 1e-4f, "Fora da janela de transição o calor deve ser zero.");
        Assert.AreEqual(1f, heatCenter, 0.05f, "No centro da janela de transição o calor deve ser máximo (1.0).");

        // 5. Preenchimento dos buffers GPU com 0 alocações GC (sem boxing do NUnit dentro do trecho medido)
        Vector4[] bandParams = new Vector4[GrassLodSettings.MaxSupportedBands];
        Vector4[] transWins = new Vector4[GrassLodSettings.MaxSupportedBands];
        lod.FillSmoothLodGpuBuffers(bandParams, transWins, 2.5f); // aquecimento JIT
        bool allNine = true;
        long gcBefore = System.GC.GetTotalMemory(false);
        for (int k = 0; k < 200; k++)
        {
            if (lod.FillSmoothLodGpuBuffers(bandParams, transWins, 2.5f) != 9)
                allNine = false;
        }
        long gcAfter = System.GC.GetTotalMemory(false);
        Assert.IsTrue(allNine);
        Assert.AreEqual(gcBefore, gcAfter, "FillSmoothLodGpuBuffers deve executar com 0 bytes de alocação GC.");
    }

    [Test]
    public void Sprint07_1_GeomorphingExactEdgeProjection_AndStreamingLodSync()
    {
        // 1. Constrói espécie de 2 segmentos (5 tri) com largura não-linear para testar projeção exata nas arestas LOD 1 e LOD 2
        BladeType bt = new BladeType(
            "MorphTest",
            new Vector2(0.08f, 1.0f),
            1f,
            new List<BladeSegment>
            {
                new BladeSegment(0.06f, 0.40f),
                new BladeSegment(0.03f, 0.35f)
            }
        );
        bt.ClumpSettings.BladesPerClump = 1;
        bt.ClumpSettings.RootFill.Enabled = false;

        Mesh refMesh = GrassMeshBuilder.BuildSharedLodReferenceMesh(
            bt, geometryTier: 0, clumpBladeCount: 1, variantSeed: 42, fillBladeCount: 0);
        try
        {
            List<Vector4> uv3 = new List<Vector4>();
            List<Vector2> uv5 = new List<Vector2>();
            Color[] colors = refMesh.colors;
            refMesh.GetUVs(3, uv3);
            refMesh.GetUVs(5, uv5);

            Assert.AreEqual(refMesh.vertexCount, uv3.Count);
            Assert.AreEqual(refMesh.vertexCount, uv5.Count);

            float halfBaseW = 0.04f; // 0.08 / 2 (escala local = 1 na folha única)
            int intermediateChecked = 0;
            for (int v = 0; v < refMesh.vertexCount; v++)
            {
                float h = colors[v].a;
                float latMag = new Vector3(uv3[v].x, uv3[v].y, uv3[v].z).magnitude;
                Vector2 ratios = uv5[v];

                if (h <= 1e-4f)
                {
                    Assert.AreEqual(1f, ratios.x, 1e-4f, "Raiz deve manter ratioToTier1 = 1 (imóvel).");
                    Assert.AreEqual(1f, ratios.y, 1e-4f, "Raiz deve manter ratioToTier2 = 1 (imóvel).");
                }
                else if (h < 0.99f && latMag > 1e-5f)
                {
                    intermediateChecked++;
                    // Projeção sobre LOD 2 (triângulo reto) deve coincidir exatamente com halfBaseW * (1 - h)
                    float expectedTier2 = halfBaseW * (1f - h);
                    float projectedTier2 = latMag * ratios.y;
                    Assert.AreEqual(expectedTier2, projectedTier2, 1e-4f,
                        $"Vértice em h={h:F2} projetado para LOD 2 deve coincidir exatamente com a aresta reta.");

                    // Projeção sobre LOD 1 (3 tri com junção em h1=0.40, halfW1=0.03)
                    float expectedTier1 = h <= 0.40f
                        ? Mathf.Lerp(halfBaseW, 0.03f, h / 0.40f)
                        : Mathf.Lerp(0.03f, 0f, (h - 0.40f) / 0.60f);
                    float projectedTier1 = latMag * ratios.x;
                    Assert.AreEqual(expectedTier1, projectedTier1, 1e-4f,
                        $"Vértice em h={h:F2} projetado para LOD 1 deve coincidir exatamente com a aresta de 3 tri.");
                }
            }

            Assert.GreaterOrEqual(intermediateChecked, 4, "Deve validar vértices intermediários da folha segmentada.");
        }
        finally
        {
            Object.DestroyImmediate(refMesh);
        }

        // 2. Verifica coerência de faixa conservadora entre renderer e streaming ao longo de [0..250m]
        GrassLodSettings lod = new GrassLodSettings();
        lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 250f, nearMultiplier: 1f);
        lod.SmoothLod.Enabled = true;

        int prevBand = 0;
        for (float d = 0f; d <= 250f; d += 2.5f)
        {
            int conservative = lod.EvaluateBandIndexConservative(d, -1);
            int legacy = lod.EvaluateBandIndex(d, -1);
            Assert.LessOrEqual(conservative, legacy,
                $"Seleção conservadora em d={d:F1}m nunca pode ser menos detalhada que a seleção discreta.");
            Assert.GreaterOrEqual(conservative, prevBand, "Seleção conservadora deve ser monotonicamente não-decrescente.");
            prevBand = conservative;
        }
    }

    [Test]
    public void Sprint07_1_NearSubcells4mAnd8m_UnloadBoundaryRespectsFadeWindow()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);
        float[,,] allGrass = new float[32, 32, 2];
        for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++)
                allGrass[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, allGrass);

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            BladeType sp = new BladeType("SubcellFadeSp", new Vector2(0.06f, 0.8f), 1f,
                new List<BladeSegment> { new BladeSegment(0.03f, 0.5f), new BladeSegment(0.01f, 0.3f) });
            sp.ClumpSettings.BladesPerClump = 5;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 1,
                TargetBladesPerSquareMeter = 15f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f,
                MinTextureWeight = 0.5f,
                PerlinNoiseScale = 0.1f,
                ClumpingScale = 10f,
                MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.9f,
                MaxScaleMultiplier = 1.1f,
                HasTerrainColorMap = true,
                Seed = 7104
            };

            GrassLodSettings lod9 = new GrassLodSettings();
            lod9.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 120f, nearMultiplier: 3f);
            lod9.SmoothLod.Enabled = true;

            GrassDistributionSampler sampler = new GrassDistributionSampler(
                proc, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, new List<BladeType> { sp }, settings);
            Assert.IsTrue(renderer.Initialize(
                new[] { sp }, null, 64L * 1024L * 1024L, 16384,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod9));

            GrassStreamingManager streaming = new GrassStreamingManager();
            streaming.Initialize(sampler, renderer, chunkSize: 32, maxBladeHeight: 1f, deformationMargin: 0.5f);

            const float r4m = 15f;
            const float r8m = 40f;
            Vector3 startPos = new Vector3(64f, 0f, 32f);

            // Estabiliza subcélulas de 4m e 8m ao redor do ponto inicial
            for (int step = 0; step < 30; step++)
            {
                streaming.UpdateStreaming(startPos, 100f, 120f, 140f, 16f, 8L * 1024L * 1024L, 0.7f, false, lod9,
                    GrassDistanceMetric.Distance3D, enableNearSubcells: true, nearSubcell4mRadius: r4m, nearSubcell8mRadius: r8m);
            }

            int initial4m = streaming.ActiveNearSubcell4mCount;
            int initial8m = streaming.ActiveNearSubcell8mCount;
            Assert.Greater(initial4m, 0, "Subcélulas de 4 m devem estar ativas na origem.");
            Assert.Greater(initial8m, 0, "Subcélulas de 8 m devem estar ativas na origem.");

            // Confere que as janelas de fade das faixas de enriquecimento (0, 1, 2) terminam ANTES dos raios de descarga (r4m + 4m e r8m + 6m)
            for (int b = 0; b <= 2; b++)
            {
                lod9.GetOutgoingTransitionWindow(b, out float fStart, out float fEnd);
                Assert.Less(fStart, fEnd, $"Janela de fade da faixa {b} deve ter fStart < fEnd.");
                if (b == 0)
                    Assert.LessOrEqual(fEnd, r4m + 4f, "Fade da faixa 0 (4m) deve encerrar antes do raio de descarga unload4m.");
                else
                    Assert.LessOrEqual(fEnd, r8m + 6f, $"Fade da faixa {b} (8m) deve encerrar antes do raio de descarga unload8m.");
            }

            // Afasta a câmera passo a passo cruzando as fronteiras de 4m (15m) e 8m (40m) -> zero erros e zero desaparecimento total
            for (float offset = 0f; offset <= 55f; offset += 5f)
            {
                Vector3 camPos = startPos + new Vector3(0f, 0f, offset);
                streaming.UpdateStreaming(camPos, 100f, 120f, 140f, 16f, 8L * 1024L * 1024L, 0.7f, false, lod9,
                    GrassDistanceMetric.Distance3D, enableNearSubcells: true, nearSubcell4mRadius: r4m, nearSubcell8mRadius: r8m);
                Assert.Greater(renderer.ResidentInstanceCount, 0, $"Ao cruzar fronteira em offset={offset}m, instâncias residentes não podem zerar.");
            }
        }
        finally
        {
            renderer.Dispose();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint08_GpuComputeCulling_FallbackWhenUnsupported_AndZeroFalseNegativesVsCpu()
    {
        if (!GrassIndirectRenderer.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a RenderMeshIndirect.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);
        GameObject camGo = new GameObject("Sprint08_EditCam");
        Camera cam = camGo.AddComponent<Camera>();
        camGo.transform.position = new Vector3(32f, 12f, 16f);
        camGo.transform.LookAt(new Vector3(64f, 0f, 80f));

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            BladeType sp = new BladeType("GpuCullSp", new Vector2(0.06f, 0.8f), 1f,
                new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) });
            sp.ClumpSettings.BladesPerClump = 3;

            GrassLodSettings lod = new GrassLodSettings();
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 120f, nearMultiplier: 1f);

            Assert.IsTrue(renderer.Initialize(
                new[] { sp }, null, 32L * 1024L * 1024L, 16384,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod));

            // Aloca 2 chunks visíveis dentro do frustum
            var samples = new List<GrassBladeSample>();
            for (int i = 0; i < 64; i++)
            {
                samples.Add(new GrassBladeSample
                {
                    RootWorldPosition = new Vector3(40f + (i % 8) * 3f, 0f, 40f + (i / 8) * 3f),
                    TerrainNormal = Vector3.up,
                    YawRadians = i * 0.2f,
                    Scale = 1f,
                    BladeRandom01 = (i + 0.5f) / 64f,
                    BladeTypeIndex = 0,
                    BaseColor = Color.white
                });
            }

            Bounds chunkBounds = new Bounds(new Vector3(52f, 0.5f, 52f), new Vector3(28f, 2f, 28f));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(
                samples, chunkBounds, Vector3.zero, 0.7f, false, out var handle, residentLodBand: 0));

            GrassCullingStats stats = default;
            Bounds worldBounds = new Bounds(new Vector3(64f, 5f, 64f), new Vector3(128f, 20f, 128f));

            // 1. Simula plataforma SEM suporte a Compute Shaders -> fallback automático para CPU sem exceção nem perda de desenho
            GrassGpuCullingSystem.ForceUnsupportedForTesting = true;
            renderer.RenderVisibleChunks(
                cam, true, 120f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D,
                useGpuComputeCulling: true, useGpuTerrainOcclusion: false, occlusionTerrain: terrain);
            Assert.IsFalse(renderer.LastFrameUsedGpuCulling, "Sem suporte a compute, não deve marcar GPU culling como ativo.");
            Assert.IsTrue(renderer.LastFrameGpuCullingFallback, "Sem suporte a compute, deve ativar fallback automático para CPU.");
            Assert.Greater(renderer.LastDrawCallCount, 0, "Fallback CPU deve desenhar os chunks visíveis normalmente.");
            int cpuDrawnInstances = renderer.LastDrawnInstanceCount;
            Assert.AreEqual(64, cpuDrawnInstances);

            // 2. Restaura suporte -> GPU Compute Culling executa sem readback e despacha corretamente
            GrassGpuCullingSystem.ForceUnsupportedForTesting = false;
            if (GrassGpuCullingSystem.IsPlatformSupported())
            {
                renderer.RenderVisibleChunks(
                    cam, true, 120f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D,
                    useGpuComputeCulling: true, useGpuTerrainOcclusion: false, occlusionTerrain: terrain);
                Assert.IsTrue(renderer.LastFrameUsedGpuCulling, "Com compute suportado, GPU culling deve executar.");
                Assert.IsFalse(renderer.LastFrameGpuCullingFallback);
                Assert.Greater(renderer.GpuCullingSystem.LastDispatchCount, 0);
                Assert.Greater(renderer.LastDrawCallCount, 0);

                // Telemetria real da GPU (separada de residentes): 1 fatia candidata, 1 visível, 64 instâncias desenhadas
                GrassGpuCullingTelemetry tel = renderer.GpuCullingSystem.ReadTelemetryForValidationSync();
                Assert.IsTrue(tel.HasValidSample);
                Assert.AreEqual(1, tel.CandidateSlices);
                Assert.AreEqual(1, tel.VisibleSlices);
                Assert.AreEqual(0, tel.DistanceCulledSlices);
                Assert.AreEqual(0, tel.FrustumCulledSlices);
                Assert.AreEqual(64, tel.DrawnInstances);
                Assert.AreEqual(1, tel.ActiveCommands);
            }
        }
        finally
        {
            GrassGpuCullingSystem.ForceUnsupportedForTesting = false;
            renderer.Dispose();
            Object.DestroyImmediate(camGo);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint08_1_GpuCulling_StrictlySeparatesResidentFromDrawnBeforeAsyncReadback()
    {
        if (!GrassGpuCullingSystem.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a Compute Shaders.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 10f, 128f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);
        GameObject camGo = new GameObject("Sprint08_1_TelemetryCam");
        Camera cam = camGo.AddComponent<Camera>();
        // Câmera olhando na direção oposta para o chunk ficar fora do frustum
        camGo.transform.position = new Vector3(10f, 8f, 10f);
        camGo.transform.LookAt(new Vector3(-50f, 0f, -50f));

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            BladeType sp = new BladeType("TelSp", new Vector2(0.06f, 0.8f), 1f,
                new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) });
            sp.ClumpSettings.BladesPerClump = 3;
            GrassLodSettings lod = new GrassLodSettings();
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 120f, nearMultiplier: 1f);

            Assert.IsTrue(renderer.Initialize(
                new[] { sp }, null, 32L * 1024L * 1024L, 16384,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod));

            var samples = new List<GrassBladeSample>();
            for (int i = 0; i < 32; i++)
            {
                samples.Add(new GrassBladeSample
                {
                    RootWorldPosition = new Vector3(60f + (i % 4) * 2f, 0f, 60f + (i / 4) * 2f),
                    TerrainNormal = Vector3.up,
                    YawRadians = 0f,
                    Scale = 1f,
                    BladeRandom01 = 0.5f,
                    BladeTypeIndex = 0,
                    BaseColor = Color.white
                });
            }

            Bounds chunkBounds = new Bounds(new Vector3(64f, 0.5f, 64f), new Vector3(16f, 2f, 16f));
            Assert.IsTrue(renderer.TryAllocateAndUploadChunk(samples, chunkBounds, Vector3.zero, 0.7f, false, out _, residentLodBand: 0));
            Assert.AreEqual(32, renderer.ResidentInstanceCount);

            GrassCullingStats stats = default;
            Bounds worldBounds = new Bounds(new Vector3(64f, 5f, 64f), new Vector3(128f, 20f, 128f));

            renderer.RenderVisibleChunks(
                cam, true, 120f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D,
                useGpuComputeCulling: true, useGpuTerrainOcclusion: false, occlusionTerrain: terrain);

            // Não pode reportar residentes (32) como desenhadas quando fora do frustum!
            Assert.AreEqual(32, renderer.ResidentInstanceCount);
            Assert.AreEqual(0, renderer.LastDrawnInstanceCount, "Não deve confundir instâncias residentes com instâncias desenhadas.");

            GrassGpuCullingTelemetry tel = renderer.GpuCullingSystem.ReadTelemetryForValidationSync();
            Assert.AreEqual(1, tel.CandidateSlices);
            Assert.AreEqual(0, tel.VisibleSlices);
            Assert.AreEqual(1, tel.FrustumCulledSlices);
            Assert.AreEqual(0, tel.DrawnInstances);
        }
        finally
        {
            renderer.Dispose();
            Object.DestroyImmediate(camGo);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint08_1_CpuVsGpuCommandIdentityParity_ZeroMissingZeroExtra()
    {
        if (!GrassGpuCullingSystem.IsPlatformSupported())
        {
            Assert.Ignore("Plataforma sem suporte a Compute Shaders.");
            return;
        }

        CreateTestTerrain(Vector3.zero, new Vector3(256f, 10f, 256f), out GameObject terrainGo, out Terrain terrain, out TerrainData td, out TerrainLayer l0, out TerrainLayer l1);
        GameObject camGo = new GameObject("Sprint08_1_IdentityCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.farClipPlane = 400f;
        camGo.transform.position = new Vector3(64f, 12f, 20f);
        camGo.transform.LookAt(new Vector3(128f, 0f, 160f));

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            BladeType sp0 = new BladeType("IdSp0", new Vector2(0.06f, 0.8f), 1f, new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) });
            BladeType sp1 = new BladeType("IdSp1", new Vector2(0.08f, 1.1f), 1f, new List<BladeSegment> { new BladeSegment(0.04f, 0.5f) });
            sp0.ClumpSettings.BladesPerClump = 3;
            sp1.ClumpSettings.BladesPerClump = 5;

            GrassLodSettings lod = new GrassLodSettings();
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 200f, nearMultiplier: 1f);
            lod.SmoothLod.Enabled = true;

            Assert.IsTrue(renderer.Initialize(
                new[] { sp0, sp1 }, null, 32L * 1024L * 1024L, 16384,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod));

            // Aloca 16 chunks espalhados (alguns visíveis, alguns fora do frustum, alguns distantes)
            for (int gz = 0; gz < 4; gz++)
            {
                for (int gx = 0; gx < 4; gx++)
                {
                    var samples = new List<GrassBladeSample>();
                    for (int k = 0; k < 16; k++)
                    {
                        samples.Add(new GrassBladeSample
                        {
                            RootWorldPosition = new Vector3(gx * 64f + 8f + (k % 4) * 4f, 0f, gz * 64f + 8f + (k / 4) * 4f),
                            TerrainNormal = Vector3.up,
                            YawRadians = k * 0.3f,
                            Scale = 1f,
                            BladeRandom01 = (k + 0.5f) / 16f,
                            BladeTypeIndex = k % 2,
                            BaseColor = Color.white
                        });
                    }
                    Bounds b = new Bounds(new Vector3(gx * 64f + 16f, 0.5f, gz * 64f + 16f), new Vector3(32f, 2f, 32f));
                    Assert.IsTrue(renderer.TryAllocateAndUploadChunk(samples, b, Vector3.zero, 0.7f, false, out _, residentLodBand: 0));
                }
            }

            GrassCullingStats stats = default;
            Bounds worldBounds = new Bounds(new Vector3(128f, 5f, 128f), new Vector3(256f, 20f, 256f));

            // CPU
            renderer.RenderVisibleChunks(cam, true, 200f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: false);
            var cpuIds = renderer.CollectLastFrameCommandIdentitiesForValidation();
            Assert.Greater(cpuIds.Count, 0);

            // GPU sobre o mesmo conjunto
            renderer.RenderVisibleChunks(cam, true, 200f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: true);
            var gpuIds = renderer.CollectLastFrameCommandIdentitiesForValidation();

            var cpuSet = new HashSet<GrassIndirectRenderer.ValidatedCommandIdentity>(cpuIds);
            var gpuSet = new HashSet<GrassIndirectRenderer.ValidatedCommandIdentity>(gpuIds);

            Assert.AreEqual(cpuSet.Count, gpuSet.Count, "CPU e GPU devem emitir exatamente a mesma quantidade de comandos únicos.");
            foreach (var c in cpuSet)
                Assert.IsTrue(gpuSet.Contains(c), $"Comando ausente na GPU: block={c.BlockIndex}, sp={c.SpeciesIndex}, lod={c.LodBand}, start={c.StartInstance}, count={c.InstanceCount}.");
        }
        finally
        {
            renderer.Dispose();
            Object.DestroyImmediate(camGo);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint11_MultiInteractor_ShapesVelocityDirectionPriorityAndZeroGc()
    {
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        List<GameObject> created = new List<GameObject>();
        try
        {
            // 1. Registra 20 interatores -> FillGpuInteractorBuffers deve priorizar os 16 mais próximos com 0 B GC
            for (int i = 0; i < 20; i++)
            {
                GameObject go = new GameObject($"Interactor_{i}");
                go.transform.position = new Vector3(i * 5f, 0f, 0f);
                GrassInteractor inter = go.AddComponent<GrassInteractor>();
                inter.Radius = 2.0f;
                inter.Strength = 1.5f;
                created.Add(go);
            }

            Vector4[] posRad = new Vector4[GrassInteractionManager.MaxGpuInteractors];
            Vector4[] velStr = new Vector4[GrassInteractionManager.MaxGpuInteractors];
            Vector4[] shapeP = new Vector4[GrassInteractionManager.MaxGpuInteractors];

            int count = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Assert.AreEqual(GrassInteractionManager.MaxGpuInteractors, count);

            // Garante que nenhum dos 4 mais distantes (x >= 80) foi selecionado
            for (int i = 0; i < count; i++)
                Assert.Less(posRad[i].x, 80f, "Priorização espacial deve manter os 16 interatores mais próximos da câmera.");

            // Verifica 0 B de alocação GC em 200 chamadas
            bool okCount = true;
            long gcBefore = System.GC.GetTotalMemory(false);
            for (int k = 0; k < 200; k++)
            {
                if (GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP) != GrassInteractionManager.MaxGpuInteractors)
                    okCount = false;
            }
            long gcAfter = System.GC.GetTotalMemory(false);
            Assert.IsTrue(okCount);
            Assert.AreEqual(gcBefore, gcAfter, "FillGpuInteractorBuffers deve executar com 0 bytes de alocação GC.");

            // Limpa para testar formatos e velocidade isoladamente
            foreach (var g in created) Object.DestroyImmediate(g);
            created.Clear();
            GrassInteractionManager.ClearAllForTesting();

            // 2. Esfera parada vs em movimento rápido (+X a 10 m/s) -> maior força e direção inclinada para +X
            GameObject spGo = new GameObject("MovingSphere");
            spGo.transform.position = new Vector3(10f, 0f, 10f);
            GrassInteractor spInter = spGo.AddComponent<GrassInteractor>();
            spInter.Shape = GrassInteractorShape.Sphere;
            spInter.Radius = 3.0f;
            spInter.Strength = 1.5f;
            spInter.VelocityInfluence = 1.0f;
            spInter.MaxSpeedReference = 10f;
            created.Add(spGo);

            Vector3 samplePt = new Vector3(10f, 0.5f, 11.2f); // ao norte do centro (+Z)

            spInter.SetExternalVelocity(Vector3.zero);
            int cStatic = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Vector3 dispStatic = GrassInteractionManager.EvaluateCpuDisplacement(samplePt, 1f, cStatic, posRad, velStr, shapeP, out _);

            spInter.SetExternalVelocity(new Vector3(10f, 0f, 0f));
            int cFast = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Vector3 dispFast = GrassInteractionManager.EvaluateCpuDisplacement(samplePt, 1f, cFast, posRad, velStr, shapeP, out _);

            Assert.Greater(dispFast.magnitude, dispStatic.magnitude, "Movimento rápido deve amplificar a intensidade da deformação.");
            Assert.Greater(dispFast.x, 0.08f, "Movimento em +X deve inclinar a vegetação na direção +X (conservando o comprimento da folha).");
            Assert.AreEqual(0f, dispStatic.x, 1e-4f, "Esfera parada ao sul deve empurrar apenas em +Z.");

            // Raiz fixa: bendMask = 0 -> deslocamento estritamente zero
            Vector3 dispRoot = GrassInteractionManager.EvaluateCpuDisplacement(samplePt, 0f, cFast, posRad, velStr, shapeP, out _);
            Assert.AreEqual(Vector3.zero, dispRoot);

            // 3. Cápsula vertical alcança folha elevada em +halfHeight; Caixa alcança face estendida em +Z
            spInter.Shape = GrassInteractorShape.Capsule;
            spInter.Radius = 1.5f;
            spInter.CapsuleHalfHeight = 2.0f;
            spInter.SetExternalVelocity(Vector3.zero);
            int cCap = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Vector3 dispCapHigh = GrassInteractionManager.EvaluateCpuDisplacement(new Vector3(10.5f, 1.8f, 10f), 1f, cCap, posRad, velStr, shapeP, out float capMask);
            Assert.Greater(capMask, 0.35f, "Cápsula vertical deve deformar vegetação na altura +1,8m.");
            Assert.Greater(dispCapHigh.magnitude, 0.15f);

            spInter.Shape = GrassInteractorShape.Box;
            spInter.Radius = 1.2f;
            spInter.BoxHalfExtents = new Vector3(0.8f, 1.0f, 3.5f);
            int cBox = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Vector3 dispBoxEnd = GrassInteractionManager.EvaluateCpuDisplacement(new Vector3(10f, 0.5f, 13.8f), 1f, cBox, posRad, velStr, shapeP, out float boxMask);
            Assert.Greater(boxMask, 0.35f, "Caixa com extZ=3.5m deve deformar vegetação a 3.8m no eixo Z.");
            Assert.Greater(dispBoxEnd.magnitude, 0.15f);

            // 4. Múltiplos interatores sobrepostos -> saturação suave (sem explosão)
            for (int m = 0; m < 4; m++)
            {
                GameObject ov = new GameObject($"Overlap_{m}");
                ov.transform.position = new Vector3(10f, 0f, 10f);
                var ovI = ov.AddComponent<GrassInteractor>();
                ovI.Radius = 3f;
                ovI.Strength = 4f;
                created.Add(ov);
            }
            int cMulti = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Vector3 dispMulti = GrassInteractionManager.EvaluateCpuDisplacement(samplePt, 1f, cMulti, posRad, velStr, shapeP, out _);
            Assert.LessOrEqual(dispMulti.magnitude, 2.501f, "Múltiplos interatores sobrepostos devem respeitar saturação suave.");
        }
        finally
        {
            foreach (var g in created)
                if (g != null) Object.DestroyImmediate(g);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint11_1_CircularArcBend_ConservesLengthWidthRootAndNormal_AndGlobalDisable()
    {
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        List<GameObject> created = new List<GameObject>();
        Vector4[] posRad = new Vector4[GrassInteractionManager.MaxGpuInteractors];
        Vector4[] velStr = new Vector4[GrassInteractionManager.MaxGpuInteractors];
        Vector4[] shapeP = new Vector4[GrassInteractionManager.MaxGpuInteractors];

        try
        {
            float[] testRadii = { 0.5f, 1.5f, 4.0f, 12.0f };
            int[] testCounts = { 1, 4, 8, 16 };
            const float bladeLen = 0.60f;
            const float halfWidth = 0.03f;
            const int samples = 16;
            Vector3 rootWS = new Vector3(10f, 0f, 10f);
            Vector3 upWS = Vector3.up;
            Vector3 baseNormal = Vector3.forward;

            foreach (float radius in testRadii)
            {
                foreach (int nInteractors in testCounts)
                {
                    foreach (var g in created) Object.DestroyImmediate(g);
                    created.Clear();
                    GrassInteractionManager.ClearAllForTesting();

                    for (int i = 0; i < nInteractors; i++)
                    {
                        GameObject go = new GameObject($"ArcInter_{radius}_{nInteractors}_{i}");
                        float ang = (i / (float)nInteractors) * Mathf.PI * 0.5f;
                        go.transform.position = rootWS + new Vector3(Mathf.Cos(ang) * 0.2f, 0.2f, Mathf.Sin(ang) * 0.2f);
                        var inter = go.AddComponent<GrassInteractor>();
                        inter.Shape = GrassInteractorShape.Sphere;
                        inter.Radius = radius;
                        inter.Strength = 2.0f;
                        inter.SetExternalVelocity(new Vector3(5f, 0f, 2f));
                        created.Add(go);
                    }

                    int count = GrassInteractionManager.FillGpuInteractorBuffers(rootWS, posRad, velStr, shapeP);
                    Assert.AreEqual(nInteractors, count);

                    // 1. Raiz (t = 0) deve permanecer estritamente imóvel (0 mm)
                    GrassInteractionManager.EvaluateCircularArcBendCpu(
                        rootWS, rootWS, Vector3.zero, baseNormal, 0f, bladeLen, 0.5f,
                        count, posRad, velStr, shapeP,
                        maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: 0f,
                        out Vector3 rootPos, out _, out _, out _);
                    Assert.AreEqual(0f, Vector3.Distance(rootPos, rootWS), 1e-5f,
                        $"Deslocamento da raiz deve ser 0 mm (r={radius}, n={nInteractors}).");

                    // 2. Comprimento total da linha poligonal (t=0..1) deve variar <= 2% (conservação de comprimento)
                    // 3. Largura transversal (|left - right|) deve variar <= 1% (conservação de largura sem rasgo triangular)
                    // 4. Normal deve manter norma unitária
                    float bentArcLen = 0f;
                    Vector3 prevCenter = rootWS;
                    for (int s = 0; s <= samples; s++)
                    {
                        float t = s / (float)samples;
                        Vector3 center = rootWS + upWS * (bladeLen * t);
                        GrassInteractionManager.EvaluateCircularArcBendCpu(
                            rootWS, center, Vector3.zero, baseNormal, t, bladeLen, 0.5f,
                            count, posRad, velStr, shapeP,
                            maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: 0f,
                            out Vector3 bentCenter, out Vector3 rotN, out _, out _);

                        Assert.AreEqual(1f, rotN.magnitude, 1e-4f, "Normal rotacionada deve permanecer unitária.");

                        GrassInteractionManager.EvaluateCircularArcBendCpu(
                            rootWS, center, Vector3.left * halfWidth, baseNormal, t, bladeLen, 0.5f,
                            count, posRad, velStr, shapeP,
                            maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: 0f,
                            out Vector3 bentLeft, out _, out _, out _);
                        GrassInteractionManager.EvaluateCircularArcBendCpu(
                            rootWS, center, Vector3.right * halfWidth, baseNormal, t, bladeLen, 0.5f,
                            count, posRad, velStr, shapeP,
                            maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: 0f,
                            out Vector3 bentRight, out _, out _, out _);

                        float origWidth = halfWidth * 2f;
                        float bentWidth = Vector3.Distance(bentLeft, bentRight);
                        float widthErr = Mathf.Abs(bentWidth - origWidth) / origWidth;
                        Assert.LessOrEqual(widthErr, 0.01f,
                            $"Largura da seção deve variar <= 1% (r={radius}, n={nInteractors}, t={t:F2}, err={widthErr:P2}).");

                        if (s > 0)
                            bentArcLen += Vector3.Distance(prevCenter, bentCenter);
                        prevCenter = bentCenter;
                    }

                    float lenErr = Mathf.Abs(bentArcLen - bladeLen) / bladeLen;
                    Assert.LessOrEqual(lenErr, 0.02f,
                        $"Comprimento físico da folha deve variar <= 2% (r={radius}, n={nInteractors}, bent={bentArcLen:F4}m, orig={bladeLen:F4}m).");
                }
            }

            // 5. Desativação global deve zerar completamente qualquer deslocamento
            GrassInteractionManager.GlobalInteractionEnabled = false;
            Vector3 tipOrig = rootWS + upWS * bladeLen;
            GrassInteractionManager.EvaluateCircularArcBendCpu(
                rootWS, tipOrig, Vector3.zero, baseNormal, 1f, bladeLen, 0.5f,
                GrassInteractionManager.MaxGpuInteractors, posRad, velStr, shapeP,
                maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: 0.15f,
                out Vector3 tipDisabled, out _, out _, out float disabledMask);
            Assert.AreEqual(0f, disabledMask, 1e-6f);
            Assert.AreEqual(0f, Vector3.Distance(tipDisabled, tipOrig), 1e-5f,
                "GlobalInteractionEnabled=false deve anular 100% da flexão.");
        }
        finally
        {
            GrassInteractionManager.GlobalInteractionEnabled = true;
            foreach (var g in created)
                if (g != null) Object.DestroyImmediate(g);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint11_2_CurvedSlopeSpeciesCompressionAndSpatialChunkMask()
    {
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        List<GameObject> created = new List<GameObject>();
        Vector4[] posRad = new Vector4[GrassInteractionManager.MaxGpuInteractors];
        Vector4[] velStr = new Vector4[GrassInteractionManager.MaxGpuInteractors];
        Vector4[] shapeP = new Vector4[GrassInteractionManager.MaxGpuInteractors];

        try
        {
            // 1. Valida máscara espacial de 16 bits por chunk (0 GC e isolamento exato por AABB)
            GameObject i0 = new GameObject("MaskInter0");
            i0.transform.position = new Vector3(10f, 0f, 10f);
            var c0 = i0.AddComponent<GrassInteractor>(); c0.Radius = 2.5f; c0.Strength = 1.5f;
            created.Add(i0);

            GameObject i1 = new GameObject("MaskInter1");
            i1.transform.position = new Vector3(80f, 0f, 80f);
            var c1 = i1.AddComponent<GrassInteractor>(); c1.Radius = 3.0f; c1.Strength = 1.5f;
            created.Add(i1);

            int cnt = GrassInteractionManager.FillGpuInteractorBuffers(Vector3.zero, posRad, velStr, shapeP);
            Assert.AreEqual(2, cnt);

            uint maskNear0 = GrassInteractionManager.ComputeChunkInteractorMask(new Bounds(new Vector3(16f, 0f, 16f), new Vector3(32f, 10f, 32f)), cnt, posRad, shapeP);
            uint maskNear1 = GrassInteractionManager.ComputeChunkInteractorMask(new Bounds(new Vector3(80f, 0f, 80f), new Vector3(32f, 10f, 32f)), cnt, posRad, shapeP);
            uint maskFar = GrassInteractionManager.ComputeChunkInteractorMask(new Bounds(new Vector3(200f, 0f, 200f), new Vector3(32f, 10f, 32f)), cnt, posRad, shapeP);

            Assert.AreEqual(1u, maskNear0, "Chunk próximo apenas ao interator 0 deve ativar somente o bit 0.");
            Assert.AreEqual(2u, maskNear1, "Chunk próximo apenas ao interator 1 deve ativar somente o bit 1.");
            Assert.AreEqual(0u, maskFar, "Chunk distante de todos os interatores deve retornar máscara 0.");

            // 1b. Garante que LastInteractionAffectedChunkCount zera a cada quadro (nunca acumula entre chamadas)
            CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out var tGo, out _, out var tData, out var tl0, out var tl1);
            try
            {
                var ctrl = tGo.AddComponent<GrassGenerationController>();
                ctrl.InjectDefaultTestData();
                typeof(GrassGenerationController).GetField("_renderingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(ctrl, GrassRenderingMode.IndirectInstanced);
                typeof(GrassGenerationController).GetField("_enableProximityStreaming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(ctrl, false);
                ctrl.GenerateGrass();
                ctrl.SetPlayerInteraction(null, true);

                var cStats = ctrl.CullingStats;
                Bounds wb = new Bounds(new Vector3(32f, 5f, 32f), new Vector3(64f, 20f, 64f));
                ctrl.IndirectRenderer.RenderVisibleChunks(null, false, 100f, false, 2f, wb, ref cStats, ctrl.LodSettings);
                int firstFrameAffected = ctrl.IndirectRenderer.LastInteractionAffectedChunkCount;
                ctrl.IndirectRenderer.RenderVisibleChunks(null, false, 100f, false, 2f, wb, ref cStats, ctrl.LodSettings);
                int secondFrameAffected = ctrl.IndirectRenderer.LastInteractionAffectedChunkCount;

                Assert.Greater(firstFrameAffected, 0, "Deve haver pelo menos 1 chunk afetado pelo interator em (10,0,10).");
                Assert.AreEqual(firstFrameAffected, secondFrameAffected,
                    "LastInteractionAffectedChunkCount deve ser reinicializado a cada quadro e nunca acumular.");
            }
            finally
            {
                CleanupTestTerrain(tGo, tData, tl0, tl1);
            }

            // 2. Valida todas as 4 espécies (curvadas + rigidez + compressão máxima) e terreno inclinado (30°)
            var speciesProfiles = new (string name, float length, float halfW, float curv, float stiff)[]
            {
                ("Relva Alpina", 0.28f, 0.0225f, 0.10f, 0.85f),
                ("Encosta Seca", 0.48f, 0.0150f, 0.25f, 0.55f),
                ("Prado Largo",  0.56f, 0.0425f, 0.25f, 0.55f),
                ("Capim Alto",   1.15f, 0.0325f, 0.45f, 0.25f),
            };

            Vector3[] slopeUps =
            {
                Vector3.up,
                new Vector3(0.5f, 0.8660254f, 0f).normalized // encosta de 30°
            };

            Vector3 rootWS = new Vector3(10.8f, 0f, 10.4f);
            const int samples = 16;

            foreach (Vector3 slopeUp in slopeUps)
            {
                Vector3 slopeFwd = Vector3.Cross(slopeUp, Vector3.right).normalized;
                Vector3 slopeRight = Vector3.Cross(slopeFwd, slopeUp).normalized;

                foreach (var sp in speciesProfiles)
                {
                    float[] compressions = { 0f, 0.5f };
                    foreach (float comp in compressions)
                    {
                        float origCurvedLen = 0f;
                        float bentCurvedLen = 0f;
                        Vector3 prevOrig = rootWS;
                        Vector3 prevBent = rootWS;

                        for (int s = 0; s <= samples; s++)
                        {
                            float t = s / (float)samples;
                            float du = -0.22f * sp.curv * sp.curv * t * t * sp.length;
                            float df = sp.curv * sp.length * (0.70f * t + 0.30f * t * t);
                            Vector3 center = rootWS + slopeUp * (sp.length * t + du) + slopeFwd * df;

                            GrassInteractionManager.EvaluateCircularArcBendCpuOnSlope(
                                rootWS, center, Vector3.zero, slopeUp, slopeFwd, t, sp.length, 1f - sp.stiff * 0.75f,
                                cnt, posRad, velStr, shapeP,
                                maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: comp,
                                out Vector3 bentCenter, out Vector3 rotN, out _, out _);

                            Assert.AreEqual(1f, rotN.magnitude, 1e-4f, $"Normal deve ser unitária ({sp.name}).");

                            if (s == 0)
                            {
                                Assert.AreEqual(0f, Vector3.Distance(bentCenter, rootWS), 1e-5f,
                                    $"Raiz deve permanecer imóvel em {sp.name} (slope={slopeUp}).");
                            }
                            else
                            {
                                origCurvedLen += Vector3.Distance(prevOrig, center);
                                bentCurvedLen += Vector3.Distance(prevBent, bentCenter);
                            }

                            GrassInteractionManager.EvaluateCircularArcBendCpuOnSlope(
                                rootWS, center, -slopeRight * sp.halfW, slopeUp, slopeFwd, t, sp.length, 1f - sp.stiff * 0.75f,
                                cnt, posRad, velStr, shapeP,
                                maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: comp,
                                out Vector3 bLeft, out _, out _, out _);
                            GrassInteractionManager.EvaluateCircularArcBendCpuOnSlope(
                                rootWS, center, slopeRight * sp.halfW, slopeUp, slopeFwd, t, sp.length, 1f - sp.stiff * 0.75f,
                                cnt, posRad, velStr, shapeP,
                                maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: comp,
                                out Vector3 bRight, out _, out _, out _);

                            float widthErr = Mathf.Abs(Vector3.Distance(bLeft, bRight) - sp.halfW * 2f) / (sp.halfW * 2f);
                            Assert.LessOrEqual(widthErr, 0.01f, $"Largura deve variar <= 1% ({sp.name}, comp={comp}).");

                            prevOrig = center;
                            prevBent = bentCenter;
                        }

                        // Folha curvada/comprimida nunca pode estirar além de 5% do comprimento original
                        Assert.LessOrEqual(bentCurvedLen, origCurvedLen * 1.05f,
                            $"Folha curvada ({sp.name}, comp={comp}) não pode sofrer estiramento elástico.");
                        if (comp <= 0.001f && sp.curv <= 0.15f)
                        {
                            float lenErr = Mathf.Abs(bentCurvedLen - origCurvedLen) / origCurvedLen;
                            Assert.LessOrEqual(lenErr, 0.025f, $"Comprimento de {sp.name} sem compressão deve conservar-se em <= 2,5%.");
                        }
                    }
                }
            }
        }
        finally
        {
            GrassInteractionManager.GlobalInteractionEnabled = true;
            foreach (var g in created)
                if (g != null) Object.DestroyImmediate(g);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint09_TerrainNativeSnapshot_VersioningRegionalInvalidationAndZeroLeaks()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(128f, 25f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        TerrainNativeSnapshot snap = null;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            proc.ConfigureAllowedLayers(new List<GrassLayerConfig>
            {
                new GrassLayerConfig(0, true)
            });

            uint v0 = proc.DataVersion;
            uint h0 = proc.HeightmapVersion;
            uint a0 = proc.AlphamapVersion;

            byte[] density = new byte[64 * 64];
            for (int i = 0; i < density.Length; i++) density[i] = 200;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f,
                ClumpingWorldScaleMeters = 12f,
                MinimumAcceptableNoise = 0.25f
            };

            snap = proc.BuildOrUpdateNativeSnapshot(null, density, 64, 64, settings);
            Assert.IsTrue(snap.IsCreated);
            Assert.AreEqual(v0, snap.DataVersion);
            Assert.Greater(snap.EstimatedNativeBytes, 0L);

            // 1. Escultura regional de relevo -> incrementa HeightmapVersion e invalida apenas chunks afetados (com halo)
            float[,] patchH = td.GetHeights(10, 10, 4, 4);
            for (int z = 0; z < 4; z++)
                for (int x = 0; x < 4; x++)
                    patchH[z, x] = 0.45f;
            td.SetHeights(10, 10, patchH);

            Bounds sculptBounds = new Bounds(new Vector3(20f, 0f, 20f), new Vector3(8f, 10f, 8f));
            Assert.IsTrue(proc.RefreshHeightmapRegion(sculptBounds));
            TerrainInvalidationRegion rHeight = proc.RefreshNativeSnapshotRegion(snap, sculptBounds, TerrainInvalidationKind.HeightSculpt, 32);

            Assert.Greater(proc.HeightmapVersion, h0);
            Assert.AreEqual(proc.HeightmapVersion, snap.HeightVersion);
            Assert.IsFalse(rHeight.IsGlobal);
            Assert.Greater(rHeight.AffectedChunkCount, 0);
            Assert.Less(rHeight.AffectedChunkCount, 16, "Edição localizada não deve invalidar o terreno inteiro.");

            // 2. Pintura regional de alphamap -> incrementa AlphamapVersion
            Bounds paintBounds = new Bounds(new Vector3(96f, 0f, 96f), new Vector3(6f, 10f, 6f));
            Assert.IsTrue(proc.RefreshAlphamapRegion(paintBounds));
            TerrainInvalidationRegion rAlpha = proc.RefreshNativeSnapshotRegion(snap, paintBounds, TerrainInvalidationKind.AlphamapPaint, 32);
            Assert.Greater(proc.AlphamapVersion, a0);
            Assert.AreEqual(proc.AlphamapVersion, snap.AlphamapVersion);
            Assert.IsFalse(rAlpha.IsGlobal);

            // 3. Edição regional de máscara de densidade -> incrementa DensityMaskVersion E DataVersion (rejeita jobs obsoletos)
            uint d0 = snap.DensityMaskVersion;
            uint dataBeforeMask = snap.DataVersion;
            density[0] = 50;
            TerrainInvalidationRegion rMask = proc.RefreshNativeSnapshotRegion(snap, new Bounds(new Vector3(4f, 0f, 4f), new Vector3(4f, 4f, 4f)),
                TerrainInvalidationKind.DensityMaskEdit, 32, density, 64, 64);
            Assert.Greater(snap.DensityMaskVersion, d0);
            Assert.Greater(snap.DataVersion, dataBeforeMask, "Edição regional da máscara de densidade deve avançar DataVersion para rejeitar respostas antigas.");
            Assert.AreEqual(snap.DataVersion, rMask.ResultingVersion);
            Assert.AreEqual((byte)50, snap.DensityMaskR[0]);
            Assert.IsFalse(rMask.IsGlobal);

            // 3b. Proteção explícita de dependências: mutação do snapshot durante job leitor em voo aguarda conclusão sem race condition
            var testSpecies = new List<BladeType> { new BladeType("GuardTest", new Vector2(0.05f, 0.5f), 4f, null) };
            var syncGuard = new GrassDistributionSampler(proc, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, testSpecies, settings);
            using (var parGuard = new GrassParallelSampler(syncGuard, testSpecies, proc.AlphamapLayers))
            {
                GrassAsyncSampleRequest staleReq = parGuard.ScheduleRegionSamplingAsync(snap, 0, 64, 0, 64);
                Assert.IsFalse(staleReq.IsDisposed);
                uint reqVer = staleReq.SnapshotVersion;

                // Edita máscara enquanto job está potencialmente ativo -> CompleteActiveReaders protege a escrita
                density[1] = 80;
                proc.RefreshNativeSnapshotRegion(snap, new Bounds(new Vector3(6f, 0f, 6f), new Vector3(4f, 4f, 4f)),
                    TerrainInvalidationKind.DensityMaskEdit, 32, density, 64, 64);

                Assert.AreNotEqual(reqVer, snap.DataVersion, "Requisição gerada antes da edição da máscara deve ser detectada como obsoleta por DataVersion.");
                parGuard.CancelRequestSafely(staleReq);
            }

            // 4. Alteração global de perfil -> marca IsGlobal e cobre todos os 16 chunks (4×4)
            proc.MarkGlobalProfileChanged();
            TerrainInvalidationRegion rGlobal = proc.ComputeInvalidatedRegion(default, TerrainInvalidationKind.GlobalProfileChange, 32);
            Assert.IsTrue(rGlobal.IsGlobal);
            Assert.AreEqual(16, rGlobal.AffectedChunkCount);

            snap.Dispose();
            Assert.IsFalse(snap.IsCreated, "Dispose deve liberar todos os NativeArrays sem vazamento.");
            snap = null;
        }
        finally
        {
            snap?.Dispose();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Sprint09_RequestPool_StaleCopiesCannotReleaseNewJobs(bool cancelFirst)
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out var go, out var terrain,
            out var data, out var layer0, out var layer1);
        try
        {
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 4, TargetBladesPerSquareMeter = 12f,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                MinScaleMultiplier = 1f, MaxScaleMultiplier = 1f
            };
            var species = new List<BladeType> { new BladeType("Pool", new Vector2(0.05f, 0.5f), 4f, null) };
            var sync = new GrassDistributionSampler(proc, new List<GrassLayerConfig> { new GrassLayerConfig(0, true) }, species, settings);
            using var snap = proc.BuildOrUpdateNativeSnapshot(null, null, 0, 0, settings);
            using var sampler = new GrassParallelSampler(sync, species, proc.AlphamapLayers);
            using var other = new GrassParallelSampler(sync, species, proc.AlphamapLayers);
            var batch = new List<GrassBladeSample>();
            bool any = false;
            Vector3 min = default, max = default;
            var old = sampler.ScheduleRegionSamplingAsync(snap, 0, 32, 0, 32);
            Assert.IsFalse(old.IsDisposed);
            if (cancelFirst) sampler.CancelRequestSafely(old);
            else sampler.CompleteAndCopyToBatch(old, batch, ref any, ref min, ref max);
            sampler.CancelRequestSafely(old);
            Assert.AreEqual(0, sampler.CompleteAndCopyToBatch(old, batch, ref any, ref min, ref max));

            var a = sampler.ScheduleRegionSamplingAsync(snap, 0, 32, 0, 32);
            var b = sampler.ScheduleRegionSamplingAsync(snap, 32, 64, 0, 32);
            old.Dispose();
            sampler.CancelRequestSafely(old);
            other.CancelRequestSafely(a);
            Assert.AreEqual(0, other.CompleteAndCopyToBatch(b, batch, ref any, ref min, ref max));
            Assert.AreEqual(0, sampler.CompleteAndCopyToBatch(old, batch, ref any, ref min, ref max));
            Assert.IsTrue(old.IsDisposed);
            Assert.AreEqual(2, sampler.InFlightJobCount);
            a.Dispose();
            Assert.IsTrue(a.IsDisposed);
            Assert.IsFalse(b.IsDisposed);
            Assert.AreEqual(1, sampler.InFlightJobCount);
            sampler.CompleteAndCopyToBatch(b, batch, ref any, ref min, ref max);
            Assert.IsTrue(b.IsDisposed);
            Assert.AreEqual(0, sampler.InFlightJobCount);
        }
        finally { CleanupTestTerrain(go, data, layer0, layer1); }
    }

    [Test]
    public void Sprint09_BurstParallelSampler_ExactParityWithSync_MultiSeedHabitatAndFallback()
    {
        // Tolerância de posição documentada ANTES da execução do teste: 5 mm (0,005 m)
        const float maxPosTol = GrassParallelSampler.DocumentedMaxPositionToleranceMeters;

        CreateTestTerrain(new Vector3(-16f, 3f, 24f), new Vector3(64f, 20f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        Texture2D densityTex = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
        TerrainNativeSnapshot snap = null;

        try
        {
            // Aplica relevo inclinado para testar altitude + inclinação (encosta) em ambos os caminhos
            int hRes = td.heightmapResolution;
            float[,] heights = new float[hRes, hRes];
            for (int z = 0; z < hRes; z++)
                for (int x = 0; x < hRes; x++)
                    heights[z, x] = (x / (float)(hRes - 1)) * 0.45f + Mathf.Sin(z * 0.15f) * 0.05f + 0.05f;
            td.SetHeights(0, 0, heights);

            Color32[] dPx = new Color32[32 * 32];
            for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++)
                    dPx[z * 32 + x] = new Color32((byte)(x < 6 ? 0 : 210), 0, 0, 255);
            densityTex.SetPixels32(dPx);
            densityTex.Apply();

            TerrainDataProcessor proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));

            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var sp0 = new BladeType("Prado", new Vector2(0.05f, 0.5f), 4f, null);
            sp0.Appearance.SpeciesWeight = 2f;
            sp0.ClumpSettings.BladesPerClump = 5;
            sp0.ClumpSettings.ClumpRadius = 0.25f;
            sp0.HabitatSettings.UseAltitudeFilter = true;
            sp0.HabitatSettings.MinAltitudeMeters = 0f;
            sp0.HabitatSettings.MaxAltitudeMeters = 10f;

            var sp1 = new BladeType("Encosta", new Vector2(0.04f, 0.4f), 3f, null);
            sp1.Appearance.SpeciesWeight = 1.5f;
            sp1.ClumpSettings.BladesPerClump = 3;
            sp1.ClumpSettings.ClumpRadius = 0.18f;
            sp1.HabitatSettings.UseSlopeFilter = true;
            sp1.HabitatSettings.MinSlopeDegrees = 0f;
            sp1.HabitatSettings.MaxSlopeDegrees = 45f;

            var species = new List<BladeType> { sp0, sp1 };
            int[] seeds = { 42, 1337, 9001 };

            foreach (int seed in seeds)
            {
                GrassDistributionSettings settings = new GrassDistributionSettings
                {
                    ChunkSize = 32,
                    GrassDensity = 4,
                    TargetBladesPerSquareMeter = 12f,
                    DistributionMode = GrassDistributionMode.Clumps,
                    DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                    LeafDispersion = 0.4f,
                    MinTextureWeight = 0.3f,
                    NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                    PerlinWorldScaleMeters = 18f,
                    ClumpingWorldScaleMeters = 10f,
                    DensityMap = densityTex,
                    MinimumAcceptableNoise = 0.15f,
                    TerrainNormalBlend = 0.7f,
                    MinScaleMultiplier = 0.8f,
                    MaxScaleMultiplier = 1.25f,
                    HasTerrainColorMap = true,
                    Seed = seed
                };

                GrassDistributionSampler syncSampler = new GrassDistributionSampler(proc, layers, species, settings);
                snap = proc.BuildOrUpdateNativeSnapshot(snap, syncSampler.DensityMapR, syncSampler.DensityMapWidth, syncSampler.DensityMapHeight, settings);

                using (GrassParallelSampler parallelSampler = new GrassParallelSampler(syncSampler, species, proc.AlphamapLayers))
                {
                    var syncBatch = new List<GrassBladeSample>(2048);
                    var parBatch = new List<GrassBladeSample>(2048);
                    bool sHas = false, pHas = false;
                    Vector3 sMin = Vector3.zero, sMax = Vector3.zero, pMin = Vector3.zero, pMax = Vector3.zero;
                    long cands = 0L;

                    syncSampler.AppendCellRangeProgressive(0, 64, 0, 64, 0f, 1f, syncBatch, ref sHas, ref sMin, ref sMax, ref cands, computeFullRotation: true);
                    parallelSampler.SampleRegionWithFallback(snap, 0, 64, 0, 64, 0f, 1f, true, parBatch, ref pHas, ref pMin, ref pMax, out bool usedBurst);

                    Assert.IsTrue(usedBurst, "Caminho paralelo Jobs+Burst deve executar quando habilitado e com snapshot válido.");
                    Assert.Greater(syncBatch.Count, 50, $"Seed {seed} deve gerar amostras suficientes para comparação.");
                    Assert.AreEqual(syncBatch.Count, parBatch.Count, $"Seed {seed}: contagem exata deve coincidir entre síncrono e paralelo.");

                    GrassDistributionSampler.SortSamplesByCellAndAttempt(syncBatch);
                    GrassDistributionSampler.SortSamplesByCellAndAttempt(parBatch);

                    float maxPosDelta = 0f;
                    for (int i = 0; i < syncBatch.Count; i++)
                    {
                        var a = syncBatch[i];
                        var b = parBatch[i];
                        Assert.AreEqual(a.SourceCellX, b.SourceCellX, $"CellX divergente em idx={i} (seed={seed}).");
                        Assert.AreEqual(a.SourceCellZ, b.SourceCellZ, $"CellZ divergente em idx={i} (seed={seed}).");
                        Assert.AreEqual(a.SourceAttemptIndex, b.SourceAttemptIndex, $"Attempt divergente em idx={i} (seed={seed}).");
                        Assert.AreEqual(a.BladeTypeIndex, b.BladeTypeIndex, $"Espécie divergente em idx={i} (seed={seed}).");
                        Assert.AreEqual(a.ClumpBladeCount, b.ClumpBladeCount);
                        Assert.AreEqual(a.BladeRandom01, b.BladeRandom01, 1e-5f);
                        Assert.AreEqual(a.LodPriority01, b.LodPriority01, 1e-5f);
                        Assert.AreEqual(a.Scale, b.Scale, 1e-5f);

                        float posDelta = Vector3.Distance(a.RootWorldPosition, b.RootWorldPosition);
                        if (posDelta > maxPosDelta) maxPosDelta = posDelta;
                    }

                    Assert.LessOrEqual(maxPosDelta, maxPosTol,
                        $"Seed {seed}: erro máximo de posição ({maxPosDelta:F6} m) excedeu a tolerância documentada ({maxPosTol:F4} m).");

                    // Valida fallback síncrono explícito quando UseBurstParallel=false
                    parallelSampler.UseBurstParallel = false;
                    var fbBatch = new List<GrassBladeSample>(2048);
                    bool fbHas = false;
                    Vector3 fbMin = Vector3.zero, fbMax = Vector3.zero;
                    parallelSampler.SampleRegionWithFallback(snap, 0, 32, 0, 32, 0f, 1f, true, fbBatch, ref fbHas, ref fbMin, ref fbMax, out bool usedBurstFallback);
                    Assert.IsFalse(usedBurstFallback, "Com UseBurstParallel=false deve acionar fallback síncrono.");
                    Assert.Greater(fbBatch.Count, 0);

                    // Valida cancelamento seguro em voo (sem vazamento de NativeList)
                    parallelSampler.UseBurstParallel = true;
                    var inFlight = parallelSampler.ScheduleRegionSamplingAsync(snap, 0, 32, 0, 32);
                    Assert.IsFalse(inFlight.IsDisposed);
                    parallelSampler.CancelRequestSafely(inFlight);
                    Assert.IsTrue(inFlight.IsDisposed);
                    Assert.AreEqual(0, parallelSampler.InFlightJobCount);
                }
            }
        }
        finally
        {
            snap?.Dispose();
            Object.DestroyImmediate(densityTex);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint09_RequestPool_DuplicateCancel_CancelAfterComplete_AndStaleReferenceGuard()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 10f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        TerrainNativeSnapshot snap = null;

        try
        {
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("PoolGrass", new Vector2(0.05f, 0.5f), 4f, null) };
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 4, TargetBladesPerSquareMeter = 10f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                MinTextureWeight = 0.2f, MinimumAcceptableNoise = 0f, HasTerrainColorMap = true, Seed = 101
            };
            var sync = new GrassDistributionSampler(proc, layers, species, settings);
            snap = proc.BuildOrUpdateNativeSnapshot(null, null, 0, 0, settings);

            using (var par = new GrassParallelSampler(sync, species, proc.AlphamapLayers))
            {
                // 1. Cancelamento duplicado não devolve o mesmo slot duas vezes ao pool
                var rA = par.ScheduleRegionSamplingAsync(snap, 0, 32, 0, 32);
                par.CancelRequestSafely(rA);
                par.CancelRequestSafely(rA);
                Assert.IsTrue(rA.IsDisposed);
                Assert.AreEqual(0, par.InFlightJobCount);

                // 2. Duas novas requisições simultâneas nunca compartilham o mesmo Slot
                var r1 = par.ScheduleRegionSamplingAsync(snap, 0, 32, 0, 32);
                var r2 = par.ScheduleRegionSamplingAsync(snap, 32, 64, 0, 32);
                Assert.AreEqual(2, par.InFlightJobCount);
                Assert.IsFalse(r1.IsDisposed);
                Assert.IsFalse(r2.IsDisposed);

                // 3. Referência antiga (rA) após reutilização do slot pelo pool permanece IsDisposed e NÃO cancela r1
                Assert.IsTrue(rA.IsDisposed, "Referência antiga deve permanecer descartada mesmo após o Slot ser reutilizado.");
                par.CancelRequestSafely(rA);
                Assert.AreEqual(2, par.InFlightJobCount, "Cancelar referência antiga não pode afetar a nova requisição que reutilizou o Slot.");

                // 4. Cancelamento após conclusão normal é no-op seguro
                var outBatch = new List<GrassBladeSample>(512);
                bool hasAny = false; Vector3 minP = Vector3.zero, maxP = Vector3.zero;
                int c1 = par.CompleteAndCopyToBatch(r1, outBatch, ref hasAny, ref minP, ref maxP);
                Assert.Greater(c1, 0);
                Assert.IsTrue(r1.IsDisposed);
                par.CancelRequestSafely(r1);
                Assert.AreEqual(1, par.InFlightJobCount);

                // 5. Conclusão após cancelamento é no-op seguro (retorna 0)
                par.CancelRequestSafely(r2);
                int c2 = par.CompleteAndCopyToBatch(r2, outBatch, ref hasAny, ref minP, ref maxP);
                Assert.AreEqual(0, c2);
                Assert.AreEqual(0, par.InFlightJobCount);
            }
        }
        finally
        {
            snap?.Dispose();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint10_AsyncStreaming_EditCenterBorderCorner_NoDuplicates_NoStale_AtomicSwap()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("AsyncGrass", new Vector2(0.05f, 0.5f), 4f, null) };
            species[0].ClumpSettings.BladesPerClump = 4;

            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 4, TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.3f, MinTextureWeight = 0.2f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f, MinScaleMultiplier = 0.8f, MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true, Seed = 2025
            };

            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 120f, 1f);

            var sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(renderer.Initialize(
                species,
                customIndirectMaterial: null,
                maxPoolBudgetBytes: 64L * 1024L * 1024L,
                blockCapacityInstances: 16384,
                requestedFormat: GrassInstanceFormat.Compact16Bytes,
                requiresPerInstanceBakedColor: false,
                distributionMode: GrassDistributionMode.Clumps,
                minScale: 0.8f,
                maxScale: 1.2f,
                variantSeed: 2025,
                lodSettings: lod));

            streaming.Initialize(sampler, renderer, 32, 0.6f, 0.5f);
            streaming.ConfigureAsyncBurst(species, enableAsyncBurst: true, maxConcurrentJobs: 4);
            Assert.IsTrue(streaming.IsAsyncBurstEnabled);

            Vector3 camPos = new Vector3(64f, 6f, 64f);
            for (int step = 0; step < 80; step++)
            {
                streaming.UpdateStreaming(camPos, 120f, 140f, 180f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
                if (streaming.PendingRequestCount == 0 && streaming.AsyncJobsCompletedTotal >= 12)
                    break;
            }
            int initialResident = streaming.ResidentChunkCount;
            Assert.GreaterOrEqual(initialResident, 8, "Chunks elegíveis devem estar residentes.");
            Assert.AreEqual(0, streaming.PendingRequestCount, "Fila inicial deve drenar completamente.");
            Assert.Greater(streaming.AsyncJobsCompletedTotal, 0, "Jobs Burst assíncronos devem ter sido concluídos.");
            Assert.Greater(streaming.EndToEndLatencySampleCount, 0, "Latência ponta a ponta deve ter sido registrada.");

            // 1. Edição no CENTRO de 1 chunk (48, 48 -> chunk (1,1))
            int invCenter = streaming.InvalidateRegion(new Bounds(new Vector3(48f, 0f, 48f), new Vector3(4f, 10f, 4f)));
            Assert.AreEqual(1, invCenter, "Edição no centro de 1 chunk deve invalidar exatamente 1 chunk.");
            Assert.AreEqual(1, streaming.LastInvalidatedKeptVisibleCount, "Chunk anterior deve permanecer visível até substituto pronto.");
            Assert.AreEqual(initialResident, streaming.ResidentChunkCount, "Residência não deve cair (sem buraco visual durante recarga).");

            int jobsBeforeCenter = streaming.AsyncJobsScheduledTotal;
            for (int s = 0; s < 20 && (s == 0 || streaming.PendingRequestCount > 0); s++)
                streaming.UpdateStreaming(camPos, 120f, 140f, 180f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.AreEqual(1, streaming.AsyncJobsScheduledTotal - jobsBeforeCenter, "Apenas o 1 chunk afetado deve ser reagendado.");
            Assert.AreEqual(initialResident, streaming.ResidentChunkCount, "Sem duplicatas após substituição atômica no centro.");

            // 2. Edição na BORDA entre 2 chunks (32, 48 -> chunks (0,1) e (1,1), ambos com grama)
            int invBorder = streaming.InvalidateRegion(new Bounds(new Vector3(32f, 0f, 48f), new Vector3(4f, 10f, 4f)));
            Assert.AreEqual(2, invBorder, "Edição na borda deve invalidar exatamente 2 chunks.");
            Assert.AreEqual(2, streaming.LastInvalidatedKeptVisibleCount);
            int jobsBeforeBorder = streaming.AsyncJobsScheduledTotal;
            for (int s = 0; s < 20 && (s == 0 || streaming.PendingRequestCount > 0); s++)
                streaming.UpdateStreaming(camPos, 120f, 140f, 180f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.AreEqual(2, streaming.AsyncJobsScheduledTotal - jobsBeforeBorder, "Apenas os 2 chunks da borda devem ser reagendados.");
            Assert.AreEqual(initialResident, streaming.ResidentChunkCount, "Sem duplicatas após substituição na borda.");

            // 3. Edição no CANTO de 4 chunks (32, 64) DURANTE carregamento ativo -> descarta jobs obsoletos sem duplicatas
            int invCorner1 = streaming.InvalidateRegion(new Bounds(new Vector3(32f, 0f, 64f), new Vector3(4f, 10f, 4f)));
            Assert.AreEqual(4, invCorner1, "Edição no canto deve invalidar exatamente 4 chunks.");
            streaming.UpdateStreaming(camPos, 120f, 140f, 180f, 0.5f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            int staleBefore = streaming.DiscardedStaleJobCount;
            streaming.InvalidateRegion(new Bounds(new Vector3(32f, 0f, 64f), new Vector3(4f, 10f, 4f)));
            Assert.Greater(streaming.DiscardedStaleJobCount, staleBefore, "Jobs em voo na região editada devem ser descartados como obsoletos.");

            for (int s = 0; s < 30 && (s == 0 || streaming.PendingRequestCount > 0); s++)
                streaming.UpdateStreaming(camPos, 120f, 140f, 180f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.AreEqual(initialResident, streaming.ResidentChunkCount, "Sem duplicatas ou vazamento após edição concorrente no canto de 4 chunks.");
            Assert.AreEqual(0, streaming.InFlightAsyncJobCount);
        }
        finally
        {
            streaming.Reset();
            renderer.ReleaseAllResources();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint10_1_EmptySubcellNoInfiniteLoop_DistantJobsPreserved_LimitedUploadAndConsecutiveTeleports()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        Texture2D densityTex = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();

        try
        {
            Color32[] dPx = new Color32[32 * 32];
            for (int i = 0; i < dPx.Length; i++) dPx[i] = new Color32(220, 0, 0, 255);
            densityTex.SetPixels32(dPx);
            densityTex.Apply();

            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("SubcellGrass", new Vector2(0.05f, 0.5f), 4f, null) };
            species[0].ClumpSettings.BladesPerClump = 4;

            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 4, TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f, MinTextureWeight = 0.2f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, DensityMap = densityTex,
                MinimumAcceptableNoise = 0f, TerrainNormalBlend = 0.7f, MinScaleMultiplier = 0.8f, MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true, Seed = 2026
            };

            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 120f, nearMultiplier: 2.5f);

            var sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(renderer.Initialize(species, null, 64L * 1024L * 1024L, 16384, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 0.8f, 1.2f, 2026, lod));

            streaming.Initialize(sampler, renderer, 32, 0.6f, 0.5f);
            streaming.ConfigureAsyncBurst(species, enableAsyncBurst: true, maxConcurrentJobs: 4);

            // 1. Gera vegetação com subcélulas próximas (4 m / 8 m) ativas
            Vector3 camPos = new Vector3(32f, 4f, 32f);
            for (int f = 0; f < 120; f++)
            {
                streaming.UpdateStreaming(camPos, 100f, 120f, 160f, 8f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, true, 15f, 32f);
                if (streaming.PendingRequestCount == 0 && streaming.ActiveNearSubcellCount > 0)
                    break;
            }
            Assert.Greater(streaming.ActiveNearSubcellCount, 0, "Subcélulas próximas devem estar ativas antes da pintura.");

            // Pinta máscara de densidade = 0 na região da câmera -> subcélulas ficam ConfirmedEmpty
            for (int i = 0; i < dPx.Length; i++) dPx[i] = new Color32(0, 0, 0, 255);
            densityTex.SetPixels32(dPx);
            densityTex.Apply();
            streaming.InvalidateRegion(new Bounds(new Vector3(32f, 0f, 32f), new Vector3(40f, 10f, 40f)));

            for (int f = 0; f < 120 && (f == 0 || streaming.PendingRequestCount > 0); f++)
                streaming.UpdateStreaming(camPos, 100f, 120f, 160f, 8f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, true, 15f, 32f);
            Assert.AreEqual(0, streaming.PendingRequestCount, "Fila deve drenar após esvaziar subcélulas.");

            // Câmera parada por 120 quadros -> ZERO novas requisições (regressão de sub.NeedsRefresh=false)
            int scheduledAfterEmpty = streaming.AsyncJobsScheduledTotal;
            for (int idle = 0; idle < 120; idle++)
                streaming.UpdateStreaming(camPos, 100f, 120f, 160f, 2f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, true, 15f, 32f);
            Assert.AreEqual(scheduledAfterEmpty, streaming.AsyncJobsScheduledTotal,
                "Subcélula vazia após invalidação NÃO deve entrar em loop infinito de regeneração.");

            // 2. Edição regional preserva jobs distantes em voo (não descarta globalmente por DataVersion)
            for (int i = 0; i < dPx.Length; i++) dPx[i] = new Color32(220, 0, 0, 255);
            densityTex.SetPixels32(dPx);
            densityTex.Apply();
            streaming.InvalidateRegion(new Bounds(new Vector3(64f, 0f, 64f), new Vector3(128f, 10f, 128f)));
            // Agenda jobs em voo com orçamento reduzido (64 KiB/frame) para manter jobs pendentes
            streaming.UpdateStreaming(camPos, 100f, 120f, 160f, 0.3f, 64L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            int inFlightBefore = streaming.InFlightAsyncJobCount;
            Assert.Greater(inFlightBefore, 0, "Deve haver jobs em voo antes da edição distante.");

            // Edita região distante (112, 112) onde não há jobs próximos em voo -> jobs próximos sobrevivem!
            int staleBeforeFarEdit = streaming.DiscardedStaleJobCount;
            streaming.InvalidateRegion(new Bounds(new Vector3(112f, 0f, 112f), new Vector3(4f, 10f, 4f)));
            streaming.UpdateStreaming(camPos, 100f, 120f, 160f, 0.3f, 64L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.AreEqual(staleBeforeFarEdit, streaming.DiscardedStaleJobCount,
                "Edição regional em (112,112) não deve descartar jobs válidos em execução em outra região.");

            // 3. Teletransportes consecutivos cancelam em massa sem vazamento e respeitam ring buffer de 4096 amostras
            Vector3[] jumps = { new Vector3(10f, 4f, 10f), new Vector3(115f, 4f, 115f), new Vector3(12f, 4f, 115f), new Vector3(115f, 4f, 12f) };
            for (int j = 0; j < jumps.Length; j++)
                streaming.UpdateStreaming(jumps[j], 80f, 96f, 128f, 2f, 256L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.LessOrEqual(streaming.EndToEndLatencySampleCount, streaming.LatencyRingBufferCapacity);

            streaming.GetDetailedLatencyPercentiles(out float q50, out float q95, out float s50, out float s95, out float u50, out float u95, out float v50, out float v95);
            Assert.GreaterOrEqual(v95, 0f);
        }
        finally
        {
            streaming.Reset();
            renderer.ReleaseAllResources();
            Object.DestroyImmediate(densityTex);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint10_1_SyncVsAsyncBurstPostDrainEquivalence_PoolMemoryAndHeightSculptMargin()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GrassIndirectRenderer syncRenderer = new GrassIndirectRenderer();
        GrassStreamingManager syncStreaming = new GrassStreamingManager();
        GrassIndirectRenderer asyncRenderer = new GrassIndirectRenderer();
        GrassStreamingManager asyncStreaming = new GrassStreamingManager();

        try
        {
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType>
            {
                new BladeType("SpA", new Vector2(0.05f, 0.5f), 4f, null),
                new BladeType("SpB", new Vector2(0.07f, 0.8f), 4f, null)
            };
            species[0].ClumpSettings.BladesPerClump = 4;
            species[1].ClumpSettings.BladesPerClump = 3;

            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 4, TargetBladesPerSquareMeter = 12f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.25f, MinTextureWeight = 0.2f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f, MinScaleMultiplier = 0.8f, MaxScaleMultiplier = 1.2f,
                HasTerrainColorMap = true, Seed = 4242
            };

            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 120f, nearMultiplier: 2.0f);

            var sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(syncRenderer.Initialize(species, null, 64L * 1024L * 1024L, 16384, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 0.8f, 1.2f, 4242, lod));
            Assert.IsTrue(asyncRenderer.Initialize(species, null, 64L * 1024L * 1024L, 16384, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 0.8f, 1.2f, 4242, lod));

            syncStreaming.Initialize(sampler, syncRenderer, 32, 0.8f, 0.5f);
            syncStreaming.ConfigureAsyncBurst(species, enableAsyncBurst: false);

            asyncStreaming.Initialize(sampler, asyncRenderer, 32, 0.8f, 0.5f);
            asyncStreaming.ConfigureAsyncBurst(species, enableAsyncBurst: true, maxConcurrentJobs: 4);

            Vector3 camPos = new Vector3(64f, 6f, 64f);
            for (int f = 0; f < 160 && (f == 0 || syncStreaming.PendingRequestCount > 0); f++)
                syncStreaming.UpdateStreaming(camPos, 110f, 130f, 170f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, true, 15f, 32f);
            for (int f = 0; f < 160 && (f == 0 || asyncStreaming.PendingRequestCount > 0); f++)
                asyncStreaming.UpdateStreaming(camPos, 110f, 130f, 170f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, true, 15f, 32f);

            Assert.AreEqual(0, syncStreaming.PendingRequestCount, "Sync deve drenar completamente.");
            Assert.AreEqual(0, asyncStreaming.PendingRequestCount, "Async Burst deve drenar completamente.");
            Assert.AreEqual(syncStreaming.ResidentChunkCount, asyncStreaming.ResidentChunkCount, "Mesma quantidade de chunks base residentes.");
            Assert.AreEqual(syncStreaming.ActiveNearSubcellCount, asyncStreaming.ActiveNearSubcellCount, "Mesma quantidade de subcélulas próximas.");
            Assert.AreEqual(syncRenderer.ResidentInstanceCount, asyncRenderer.ResidentInstanceCount, "Mesma contagem exata de instâncias pós-drenagem (Sync vs Async Burst multi-espécie).");
            Assert.AreEqual(syncRenderer.ResidentBladesCount, asyncRenderer.ResidentBladesCount, "Mesma contagem exata de folhas pós-drenagem.");
            Assert.Greater(asyncRenderer.ResidentInstanceCount, 1000);

            // Telemetria real do pool nativo persistente
            Assert.Greater(asyncStreaming.PooledNativeBufferCount, 0, "Pool persistente deve reter buffers reutilizáveis.");
            Assert.Greater(asyncStreaming.PooledNativeCapacityBytes, 0L, "Capacidade em pool deve ser > 0.");
            Assert.AreEqual(0L, asyncStreaming.ActiveNativeCapacityBytes, "Sem jobs em voo após drenagem.");
            Assert.GreaterOrEqual(asyncStreaming.PeakTotalNativeBytes, asyncStreaming.PooledNativeCapacityBytes, "Pico total deve incluir buffers em pool.");

            // Coerência de invalidação: HeightSculpt próximo à borda (x=31.0) deve incluir o vizinho pelo halo de normais
            Bounds edgeEdit = new Bounds(new Vector3(31.0f, 0f, 48f), new Vector3(0.5f, 10f, 2f));
            int invAlpha = asyncStreaming.InvalidateRegion(edgeEdit, TerrainInvalidationKind.AlphamapPaint);
            for (int f = 0; f < 30 && (f == 0 || asyncStreaming.PendingRequestCount > 0); f++)
                asyncStreaming.UpdateStreaming(camPos, 110f, 130f, 170f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            int invHeight = asyncStreaming.InvalidateRegion(edgeEdit, TerrainInvalidationKind.HeightSculpt);
            Assert.GreaterOrEqual(invHeight, invAlpha, "HeightSculpt deve invalidar ao menos os mesmos chunks (ou mais pelo halo de normais).");
        }
        finally
        {
            syncStreaming.Reset();
            asyncStreaming.Reset();
            syncRenderer.ReleaseAllResources();
            asyncRenderer.ReleaseAllResources();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint12_TrailMap_StampDirectionAccumulationLimitAndScrollPreservation()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        using var trail = new GrassTrailMapSystem();
        Assert.IsTrue(trail.Initialize(resolution: 256, worldSizeMeters: 64f, maxTrailMagnitude: 1.25f, trampleAccumRate: 0.8f, maxSpeciesRecoveryTime: 6f));
        Assert.IsFalse(trail.HasActiveTrails, "Sem interatores, HasActiveTrails deve iniciar falso (0 custo GPU).");

        Vector4[] posRad = new Vector4[GrassInteractionManager.MaxGpuInteractors];
        Vector4[] velStr = new Vector4[GrassInteractionManager.MaxGpuInteractors];
        Vector4[] shape = new Vector4[GrassInteractionManager.MaxGpuInteractors];

        Vector3 center = new Vector3(32f, 0f, 32f);
        Vector3 samplePt = new Vector3(33.2f, 0f, 32f); // +1.2 m em X -> empurrão deve apontar para +X

        // 1. Primeiro impacto
        posRad[0] = new Vector4(32f, 0f, 32f, 2.5f);
        velStr[0] = new Vector4(0.6f, 0f, 0f, 1.8f);
        shape[0] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);
        trail.StepSimulation(center, 0.05f, 1, posRad, velStr, shape);
        Assert.IsTrue(trail.HasActiveTrails);

        Color px1 = trail.ReadTrailPixelForTesting(samplePt);
        Vector2 bend1 = new Vector2(px1.r, px1.g);
        Assert.Greater(bend1.x, 0.05f, "Direção do rastro deve apontar para +X.");
        Assert.Greater(px1.b, 0.001f, "Primeiro impacto deve registrar amassamento inicial.");
        Assert.Less(px1.a, 0.02f, "Tempo decorrido logo após impacto deve ser ~0.");

        // 2. Impactos consecutivos com intervalo -> acumulam deformação e amassamento, respeitando limite máximo
        for (int hit = 0; hit < 6; hit++)
        {
            trail.StepSimulation(center, 0.25f, 0, posRad, velStr, shape); // breve intervalo > 0.12s
            trail.StepSimulation(center, 0.05f, 1, posRad, velStr, shape); // novo impacto no mesmo ponto
        }
        Color pxRepeated = trail.ReadTrailPixelForTesting(samplePt);
        Vector2 bendRep = new Vector2(pxRepeated.r, pxRepeated.g);
        Assert.Greater(bendRep.magnitude, bend1.magnitude, "Impactos consecutivos devem acumular deformação.");
        Assert.LessOrEqual(bendRep.magnitude, 1.25f + 0.02f, "Deformação acumulada deve respeitar teto suave maxTrailMagnitude.");
        Assert.Greater(pxRepeated.b, px1.b + 0.15f, "Impactos repetidos devem aumentar trampleLevel (vegetação parcialmente amassada).");

        // 3. Scroll da câmera desloca a janela mundial em múltiplos de texels preservando o rastro + tempo decorrido
        Vector3 movedCenter = new Vector3(40f, 0f, 36f);
        trail.StepSimulation(movedCenter, 0.5f, 0, posRad, velStr, shape);
        trail.StepSimulation(movedCenter, 0.5f, 0, posRad, velStr, shape);
        Color pxAfterScroll = trail.ReadTrailPixelForTesting(samplePt);
        Assert.AreEqual(pxRepeated.r, pxAfterScroll.r, 0.02f, "Scroll por texel deve preservar direção X do rastro.");
        Assert.AreEqual(pxRepeated.b, pxAfterScroll.b, 0.02f, "Scroll por texel deve preservar amassamento.");
        Assert.AreEqual(1.0f, pxAfterScroll.a, 0.08f, "Tempo decorrido deve avançar exatamente +1.0 s durante o scroll.");

        // 4. Expiração automática após maxExpirySeconds sem interatores -> HasActiveTrails volta a false
        Assert.AreEqual(2.25f, trail.GetShaderTrailMapParams(true, 2.25f).w, 1e-4f, "Força do rastro deve ser propagada em _GrassTrailMapParams.w.");
        Assert.AreEqual(0f, trail.GetShaderTrailMapParams(true, 0f).w, 1e-4f, "Força 0 deve desativar amostragem do rastro no shader.");
        for (int s = 0; s < 50; s++)
            trail.StepSimulation(movedCenter, 0.5f, 0, posRad, velStr, shape);
        Assert.IsFalse(trail.HasActiveTrails, "Rastros expirados devem voltar a HasActiveTrails=false para zerar custo GPU.");
    }

    [Test]
    public void Sprint12_ElasticRecovery_PerSpeciesCurvesDampingAndTrampleRetention()
    {
        Vector4 sampleSingle = new Vector4(1.0f, 0.0f, 0.0f, 0.0f);
        Vector2 atZero = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(sampleSingle, 6f, 0.5f, 0.65f, 0.4f, out _);
        Assert.AreEqual(1.0f, atZero.x, 1e-4f, "Continuidade exata em t=0.");

        // 1. Espécie rápida (2s) recupera muito antes de espécie lenta (12s) no mesmo instante t=3s
        Vector4 sampleAt3s = new Vector4(1.0f, 0.0f, 0.2f, 3.0f);
        Vector2 fastSp = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(sampleAt3s, 2.0f, 0.3f, 0.9f, 0.2f, out _);
        Vector2 slowSp = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(sampleAt3s, 12.0f, 0.3f, 0.9f, 0.2f, out _);
        Assert.Less(fastSp.magnitude, slowSp.magnitude * 0.4f, "Espécie de recuperação rápida deve estar mais próxima do repouso que espécie lenta.");

        // 2. Criticamente amortecida (damping=1.0) é estritamente monotônica sem overshoot negativo
        float prevX = 1.0f;
        for (int i = 1; i <= 40; i++)
        {
            float t = i * 0.25f;
            Vector2 v = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(new Vector4(1f, 0f, 0f, t), 4f, 0.5f, 1.0f, 0f, out _);
            Assert.GreaterOrEqual(v.x, 0f, "Damping=1.0 não deve produzir overshoot negativo.");
            Assert.LessOrEqual(v.x, prevX + 1e-5f, "Damping=1.0 deve decair monotonicamente.");
            prevX = v.x;
        }

        // 3. Subamortecida elástica (elasticity=0.95, damping=0.15) produz oscilação elástica suave e converge a 0
        bool sawElasticOvershoot = false;
        for (int i = 1; i <= 60; i++)
        {
            float t = i * 0.1f;
            Vector2 v = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(new Vector4(1f, 0f, 0f, t), 4f, 0.95f, 0.15f, 0f, out _);
            if (v.x < -0.01f) sawElasticOvershoot = true;
        }
        Assert.IsTrue(sawElasticOvershoot, "Espécie muito elástica e pouco amortecida deve exibir retorno elástico com leve overshoot.");

        // 4. Vegetação parcialmente amassada (trample=0.85, retention=0.65) permanece mais inclinada que impacto único
        Vector2 singleAt5s = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(new Vector4(1f, 0f, 0.0f, 5f), 4f, 0.4f, 0.8f, 0.65f, out float trSingle);
        Vector2 trampledAt5s = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(new Vector4(1f, 0f, 0.85f, 5f), 4f, 0.4f, 0.8f, 0.65f, out float trMulti);
        Assert.Greater(trampledAt5s.x, singleAt5s.x + 0.15f, "Impactos repetidos devem deixar vegetação parcialmente amassada por mais tempo.");
        Assert.Greater(trMulti, trSingle + 0.1f);

        // 5. Ambas retornam completamente ao repouso (0) após tempo suficiente
        Vector2 finalRest = GrassTrailMapSystem.EvaluateElasticRecoveryCpu(new Vector4(1f, 0f, 0.85f, 120f), 4f, 0.4f, 0.8f, 0.65f, out _);
        Assert.AreEqual(0f, finalRest.magnitude, 1e-4f, "Mesmo vegetação fortemente amassada deve retornar ao repouso completo.");
    }

    [Test]
    public void Sprint12_TrailPreservedAcrossChunkUnloadAndReloadWithElapsedTime()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();
        using var trail = new GrassTrailMapSystem();

        try
        {
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("TrailSp", new Vector2(0.05f, 0.5f), 4f, null) };
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 3, TargetBladesPerSquareMeter = 8f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f, MinTextureWeight = 0.1f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f, MinScaleMultiplier = 1f, MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true, Seed = 1212
            };
            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 60f, 1f);
            var sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(renderer.Initialize(species, null, 32L * 1024L * 1024L, 16384, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 1f, 1f, 1212, lod));
            streaming.Initialize(sampler, renderer, 32, 0.6f, 0.5f);
            Assert.IsTrue(trail.Initialize(256, 128f, 1.25f, 0.7f, 10f));

            Vector3 nearCam = new Vector3(32f, 4f, 32f);
            for (int f = 0; f < 40 && (f == 0 || streaming.PendingRequestCount > 0); f++)
                streaming.UpdateStreaming(nearCam, 40f, 45f, 52f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.Greater(streaming.ResidentChunkCount, 0);

            // Carimba rastro em (33, 32)
            Vector4[] pr = new Vector4[16];
            Vector4[] vs = new Vector4[16];
            Vector4[] sp = new Vector4[16];
            pr[0] = new Vector4(32f, 0f, 32f, 3f);
            vs[0] = new Vector4(0.8f, 0f, 0f, 2f);
            trail.StepSimulation(nearCam, 0.05f, 1, pr, vs, sp);
            Color stamped = trail.ReadTrailPixelForTesting(new Vector3(33.2f, 0f, 32f));
            Assert.Greater(new Vector2(stamped.r, stamped.g).magnitude, 0.05f);

            // Afasta câmera -> descarrega o chunk de (32, 32) enquanto o tempo avança 2.5s
            Vector3 farCam = new Vector3(110f, 4f, 110f);
            streaming.UpdateStreaming(farCam, 40f, 45f, 52f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            for (int s = 0; s < 5; s++)
                trail.StepSimulation(nearCam, 0.5f, 0, pr, vs, sp); // mantém janela cobrindo o rastro enquanto avança 2.5s

            // Retorna câmera -> recarrega o chunk de (32, 32)
            for (int f = 0; f < 40 && (f == 0 || streaming.PendingRequestCount > 0); f++)
                streaming.UpdateStreaming(nearCam, 40f, 45f, 52f, 10f, 4L * 1024L * 1024L, 0.7f, false, lod, GrassDistanceMetric.Distance3D, false);
            Assert.Greater(streaming.ResidentChunkCount, 0);

            Color reloaded = trail.ReadTrailPixelForTesting(new Vector3(33.2f, 0f, 32f));
            Assert.IsTrue(trail.HasActiveTrails, "Rastro deve permanecer ativo após descarregar e recarregar o chunk.");
            Assert.AreEqual(stamped.r, reloaded.r, 0.02f, "Direção do rastro deve ser preservada após recarga do chunk.");
            Assert.AreEqual(2.5f, reloaded.a, 0.1f, "Tempo decorrido durante o descarregamento/recarga deve ser respeitado.");
        }
        finally
        {
            streaming.Reset();
            renderer.ReleaseAllResources();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint12_1_FpsIndependence_30To240FpsWithin5PercentAndPauseZeroChange()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        int[] fpsList = { 30, 60, 120, 144, 240 };
        float[] bends = new float[fpsList.Length];
        float[] tramples = new float[fpsList.Length];

        Vector3 center = new Vector3(32f, 0f, 32f);
        Vector3 samplePt = new Vector3(33.0f, 0f, 32f);
        Vector4[] pr = new Vector4[16];
        Vector4[] vs = new Vector4[16];
        Vector4[] sp = new Vector4[16];
        pr[0] = new Vector4(32f, 0f, 32f, 2.5f);
        vs[0] = new Vector4(0.5f, 0f, 0f, 1.4f);
        sp[0] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);

        // Simula exatamente 2.0 segundos de contato contínuo em 30, 60, 120, 144 e 240 FPS
        for (int idx = 0; idx < fpsList.Length; idx++)
        {
            int fps = fpsList[idx];
            float dt = 1f / fps;
            int steps = fps * 2;
            using var trail = new GrassTrailMapSystem();
            Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.55f, 8f));
            for (int s = 0; s < steps; s++)
                trail.StepSimulation(center, dt, 1, pr, vs, sp);

            Color px = trail.ReadTrailPixelForTesting(samplePt);
            bends[idx] = new Vector2(px.r, px.g).magnitude;
            tramples[idx] = px.b;
            Assert.Greater(bends[idx], 0.2f);
            Assert.Greater(tramples[idx], 0.2f);

            // Pausa (dt == 0): 0 alterações e 0 dispatches GPU
            int stepsBeforePause = trail.StepCount;
            for (int p = 0; p < 10; p++)
                trail.StepSimulation(center, 0f, 1, pr, vs, sp);
            Assert.AreEqual(stepsBeforePause, trail.StepCount, "Simulação pausada (dt=0) não deve despachar compute shader.");
            Color pxAfterPause = trail.ReadTrailPixelForTesting(samplePt);
            Assert.AreEqual(px.r, pxAfterPause.r, 1e-5f, "Pausa não deve alterar deformação X.");
            Assert.AreEqual(px.b, pxAfterPause.b, 1e-5f, "Pausa não deve alterar amassamento.");
            Assert.AreEqual(px.a, pxAfterPause.a, 1e-5f, "Pausa não deve avançar tempo decorrido.");
        }

        // Variação máxima entre 30 FPS e 240 FPS deve ser <= 5% (referência: 60 FPS)
        float refBend = bends[1];
        float refTrample = tramples[1];
        for (int idx = 0; idx < fpsList.Length; idx++)
        {
            float bendErr = Mathf.Abs(bends[idx] - refBend) / Mathf.Max(1e-4f, refBend);
            float trampleErr = Mathf.Abs(tramples[idx] - refTrample) / Mathf.Max(1e-4f, refTrample);
            Assert.LessOrEqual(bendErr, 0.05f, $"Deformação a {fpsList[idx]} FPS divergiu {bendErr * 100f:F2}% de 60 FPS (limite 5%).");
            Assert.LessOrEqual(trampleErr, 0.05f, $"Amassamento a {fpsList[idx]} FPS divergiu {trampleErr * 100f:F2}% de 60 FPS (limite 5%).");
        }
    }

    [Test]
    public void Sprint12_1_VerticalTerrainContact_ElevatedSphereProducesZeroTrail()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        using var trail = new GrassTrailMapSystem();

        try
        {
            Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 8f));
            trail.SetTerrainHeightmap(terrain, maxGrassHeight: 1.0f, forceRebuild: true);

            Vector3 groundPt = new Vector3(32f, 0f, 32f);
            float groundY = terrain.GetPosition().y + terrain.SampleHeight(groundPt);
            Vector3 samplePt = new Vector3(32.8f, groundY, 32f);

            Vector4[] pr = new Vector4[16];
            Vector4[] vs = new Vector4[16];
            Vector4[] sp = new Vector4[16];
            vs[0] = new Vector4(0.5f, 0f, 0f, 2.0f);
            sp[0] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);

            // 1. Esfera suspensa 5 m acima do terreno (raio 1.8 m, grama 1.0 m -> gap vertical 2.2 m) => ZERO rastro!
            pr[0] = new Vector4(32f, groundY + 5.0f, 32f, 1.8f);
            for (int s = 0; s < 10; s++)
                trail.StepSimulation(groundPt, 0.05f, 1, pr, vs, sp);

            Color pxAir = trail.ReadTrailPixelForTesting(samplePt);
            Assert.AreEqual(0f, new Vector2(pxAir.r, pxAir.g).magnitude, 1e-4f, "Esfera suspensa 5m acima do terreno não deve gerar rastro.");
            Assert.AreEqual(0f, pxAir.b, 1e-4f, "Esfera suspensa não deve gerar amassamento.");

            // 2. Esfera desce até tocar a vegetação (groundY + 0.6 m) => rastro real!
            pr[0] = new Vector4(32f, groundY + 0.6f, 32f, 1.8f);
            for (int s = 0; s < 10; s++)
                trail.StepSimulation(groundPt, 0.05f, 1, pr, vs, sp);

            Color pxGround = trail.ReadTrailPixelForTesting(samplePt);
            Assert.Greater(new Vector2(pxGround.r, pxGround.g).magnitude, 0.1f, "Esfera em contato com a vegetação deve registrar rastro.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint12_1_HighSpeedSweep_ContinuousTrailWithoutGapsAndTeleportSafe()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        using var trail = new GrassTrailMapSystem();
        Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 8f));

        Vector3 center = new Vector3(32f, 0f, 32f);
        Vector4[] pr = new Vector4[16];
        Vector4[] vs = new Vector4[16];
        Vector4[] sp = new Vector4[16];
        Vector4[] prev = new Vector4[16];

        // 1. Esfera pequena (r=0.9m) se movendo 4.0m em 1 frame (alta velocidade: 120 m/s @ 30 FPS)
        //    Sem sweep, o ponto médio (32, 32) estaria a 2.0m > 0.9m e ficaria VAZIO; com sweep fica contínuo!
        prev[0] = new Vector4(30f, 0f, 32f, 1f);
        pr[0] = new Vector4(34f, 0f, 32f, 0.9f);
        vs[0] = new Vector4(1.0f, 0f, 0f, 2.2f);
        sp[0] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);
        trail.StepSimulation(center, 0.033f, 1, pr, vs, sp, prev);

        Color midPx = trail.ReadTrailPixelForTesting(new Vector3(32f, 0f, 32.3f));
        Assert.Greater(new Vector2(midPx.r, midPx.g).magnitude, 0.08f, "Varredura contínua deve preencher o ponto médio em trajetórias de alta velocidade.");

        // 2. Teletransporte (salto de 40 m > 15 m): NÃO deve riscar o ponto intermediário (32, 42)
        trail.ClearTrails();
        prev[0] = new Vector4(12f, 0f, 42f, 1f);
        pr[0] = new Vector4(52f, 0f, 42f, 1.0f);
        trail.StepSimulation(center, 0.033f, 1, pr, vs, sp, prev);

        Color teleMidPx = trail.ReadTrailPixelForTesting(new Vector3(32f, 0f, 42f));
        Assert.AreEqual(0f, new Vector2(teleMidPx.r, teleMidPx.g).magnitude, 1e-4f, "Teletransporte > 15m não deve riscar o ponto intermediário.");
    }

    [Test]
    public void Sprint12_1_MultiResolutionTrailMap_256_512_1024_AndExpiryBoundsReset()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        int[] resolutions = { 256, 512, 1024 };
        long[] expectedBytes = { 1024L * 1024L, 4L * 1024L * 1024L, 16L * 1024L * 1024L };
        Vector4[] pr = new Vector4[16];
        Vector4[] vs = new Vector4[16];
        Vector4[] sp = new Vector4[16];
        pr[0] = new Vector4(32f, 0f, 32f, 2f);
        vs[0] = new Vector4(0.5f, 0f, 0f, 1.5f);

        for (int i = 0; i < resolutions.Length; i++)
        {
            using var trail = new GrassTrailMapSystem();
            Assert.IsTrue(trail.Initialize(resolutions[i], 128f, 1.25f, 0.65f, 3f));
            Assert.AreEqual(expectedBytes[i], trail.EstimatedTrailMapTexturesBytes);
            Assert.Greater(trail.EstimatedGpuBuffersBytes, 0L);
            trail.StepSimulation(new Vector3(32f, 0f, 32f), 0.05f, 1, pr, vs, sp);
            Assert.IsTrue(trail.HasActiveTrails);
            Assert.Greater(trail.ActiveTrailAreaM2, 0f);

            // Após expiração completa, limpa flags e zera ActiveTrailAreaM2
            for (int s = 0; s < 30; s++)
                trail.StepSimulation(new Vector3(32f, 0f, 32f), 0.5f, 0, pr, vs, sp);
            Assert.IsFalse(trail.HasActiveTrails);
            Assert.AreEqual(0f, trail.ActiveTrailAreaM2, 1e-4f, "Área ativa dos rastros deve zerar após expiração.");
        }
    }

    [Test]
    public void Sprint12_1_MovingTrajectoryFpsIndependence_30To240FpsWithExternalVelocity()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        int[] fpsList = { 30, 60, 120, 144, 240 };
        float[] avgBend = new float[fpsList.Length];
        float[] avgTrample = new float[fpsList.Length];

        GameObject go = new GameObject("MovingBall_FpsTest");
        try
        {
            var inter = go.AddComponent<GrassInteractor>();
            inter.Shape = GrassInteractorShape.Sphere;
            inter.Radius = 1.6f;
            inter.Strength = 2.0f;
            inter.SetExternalVelocity(new Vector3(10f, 0f, 0f)); // velocidade externa (igual GrassBallController!)

            Vector4[] pr = new Vector4[16];
            Vector4[] vs = new Vector4[16];
            Vector4[] sp = new Vector4[16];
            Vector4[] prev = new Vector4[16];
            GrassInteractor[] sel = new GrassInteractor[16];
            Vector3 mapCenter = new Vector3(32f, 0f, 32f);

            for (int idx = 0; idx < fpsList.Length; idx++)
            {
                int fps = fpsList[idx];
                float dt = 1f / fps;
                int steps = fps * 2; // 20 m em 2.0 s (10 m/s)
                using var trail = new GrassTrailMapSystem();
                Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 10f));
                go.transform.position = new Vector3(22f, 0f, 32f);
                inter.ResetTrailPositionHistory();

                for (int s = 1; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    go.transform.position = new Vector3(Mathf.Lerp(22f, 42f, t), 0f, 32f);
                    int cnt = GrassInteractionManager.FillGpuInteractorBuffers(mapCenter, pr, vs, sp, null, false, 0f, 0f, prev, sel);
                    trail.StepSimulation(mapCenter, dt, cnt, pr, vs, sp, prev, sel);
                }

                // Amostra 5 pontos ao longo da trajetória de 20 m (verifica continuidade e equivalência entre FPS)
                float sumB = 0f, sumT = 0f;
                for (int p = 0; p < 5; p++)
                {
                    float x = 25f + p * 3.5f;
                    Color px = trail.ReadTrailPixelForTesting(new Vector3(x, 0f, 32.4f));
                    float bMag = new Vector2(px.r, px.g).magnitude;
                    Assert.Greater(bMag, 0.1f, $"Trajetória a {fps} FPS deve ser contínua em x={x:F1}.");
                    sumB += bMag;
                    sumT += px.b;
                }
                avgBend[idx] = sumB / 5f;
                avgTrample[idx] = sumT / 5f;
            }

            float refB = avgBend[1]; // 60 FPS
            float refT = avgTrample[1];
            for (int idx = 0; idx < fpsList.Length; idx++)
            {
                float bErr = Mathf.Abs(avgBend[idx] - refB) / Mathf.Max(1e-4f, refB);
                float tErr = Mathf.Abs(avgTrample[idx] - refT) / Mathf.Max(1e-4f, refT);
                Assert.LessOrEqual(bErr, 0.05f, $"Trajetória em movimento a {fpsList[idx]} FPS divergiu {bErr * 100f:F2}% em deformação (limite 5%).");
                Assert.LessOrEqual(tErr, 0.05f, $"Trajetória em movimento a {fpsList[idx]} FPS divergiu {tErr * 100f:F2}% em amassamento (limite 5%).");
            }
        }
        finally
        {
            Object.DestroyImmediate(go);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint12_1_HeightmapInvalidation_UpdatesVerticalContactAfterTerrainEdit()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 20f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        using var trail = new GrassTrailMapSystem();

        try
        {
            Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 8f));
            trail.SetTerrainHeightmap(terrain, maxGrassHeight: 1.0f, forceRebuild: true, heightmapVersion: 1u);

            Vector3 pt = new Vector3(32f, 0f, 32f);
            float origY = terrain.GetPosition().y + terrain.SampleHeight(pt);
            Vector3 samplePt = new Vector3(32.6f, origY, 32f);

            // Esfera a origY + 6 m (no ar) -> 0 rastro inicialmente
            Vector4[] pr = new Vector4[16];
            Vector4[] vs = new Vector4[16];
            Vector4[] sp = new Vector4[16];
            pr[0] = new Vector4(32f, origY + 6.0f, 32f, 1.8f);
            vs[0] = new Vector4(0.5f, 0f, 0f, 2.0f);
            for (int s = 0; s < 5; s++)
                trail.StepSimulation(pt, 0.05f, 1, pr, vs, sp);
            Color beforeEdit = trail.ReadTrailPixelForTesting(samplePt);
            Assert.AreEqual(0f, new Vector2(beforeEdit.r, beforeEdit.g).magnitude, 1e-4f, "Antes da elevação do relevo, esfera a +6m não toca o solo.");

            // Eleva o relevo do terreno para ~origY + 6 m e invalida o heightmap
            int hRes = td.heightmapResolution;
            float[,] heights = td.GetHeights(0, 0, hRes, hRes);
            float targetNorm = Mathf.Clamp01((origY + 5.8f - terrain.GetPosition().y) / td.size.y);
            for (int z = 0; z < hRes; z++)
                for (int x = 0; x < hRes; x++)
                    heights[z, x] = targetNorm;
            td.SetHeights(0, 0, heights);

            trail.InvalidateTerrainHeightmap();
            trail.SetTerrainHeightmap(terrain, maxGrassHeight: 1.0f, forceRebuild: false, heightmapVersion: 2u);
            for (int s = 0; s < 5; s++)
                trail.StepSimulation(pt, 0.05f, 1, pr, vs, sp);

            Color afterEdit = trail.ReadTrailPixelForTesting(samplePt);
            Assert.Greater(new Vector2(afterEdit.r, afterEdit.g).magnitude, 0.1f, "Após edição do relevo e invalidação do heightmap, a esfera passa a tocar o solo e gerar rastro.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint13_TilePartitioning_128SimultaneousInteractors_ActiveTilesOnlyAndBufferReuse()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        List<GameObject> spawned = new List<GameObject>(128);
        using var trail = new GrassTrailMapSystem();

        try
        {
            Assert.IsTrue(trail.Initialize(512, 128f, 1.25f, 0.65f, 6f));
            Vector3 center = new Vector3(64f, 0f, 64f);

            // 1. Spawna 128 interatores simultâneos distribuídos em uma grade 16×8 na janela [24..104] × [32..96]
            for (int i = 0; i < 128; i++)
            {
                int gx = i % 16;
                int gz = i / 16;
                GameObject go = new GameObject($"Sprint13_Inter_{i}");
                go.transform.position = new Vector3(26f + gx * 5.0f, 0f, 36f + gz * 7.5f);
                var inter = go.AddComponent<GrassInteractor>();
                inter.Shape = (GrassInteractorShape)(i % 3);
                inter.Radius = 1.6f;
                inter.Strength = 1.8f;
                inter.SetExternalVelocity(new Vector3(3f, 0f, 1f));
                spawned.Add(go);
            }

            Vector4[] pr = new Vector4[GrassInteractionManager.MaxComputeInteractors];
            Vector4[] vs = new Vector4[GrassInteractionManager.MaxComputeInteractors];
            Vector4[] sp = new Vector4[GrassInteractionManager.MaxComputeInteractors];
            Vector4[] prev = new Vector4[GrassInteractionManager.MaxComputeInteractors];
            GrassInteractor[] sel = new GrassInteractor[GrassInteractionManager.MaxComputeInteractors];

            int count = GrassInteractionManager.FillComputeInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
            Assert.AreEqual(128, count, "FillComputeInteractorBuffers deve suportar todos os 128 interatores simultâneos.");

            trail.StepSimulation(center, 0.05f, count, pr, vs, sp, prev, sel);
            Assert.IsTrue(trail.HasActiveTrails);
            Assert.Greater(trail.ActiveTileCount, 0);
            Assert.Less(trail.ActiveTileCount, GrassTrailMapSystem.TotalTileCount, "Particionamento em tiles deve ativar apenas os tiles intersectados, não o mapa inteiro.");

            // Confirma que tanto o 1º quanto o 128º interator efetivamente gravaram no mapa GPU!
            Color firstPx = trail.ReadTrailPixelForTesting(spawned[0].transform.position + new Vector3(0.5f, 0f, 0f));
            Color lastPx = trail.ReadTrailPixelForTesting(spawned[127].transform.position + new Vector3(0.5f, 0f, 0f));
            Assert.Greater(new Vector2(firstPx.r, firstPx.g).magnitude, 0.05f, "Primeiro interator deve gravar rastro.");
            Assert.Greater(new Vector2(lastPx.r, lastPx.g).magnitude, 0.05f, "128º interator também deve gravar rastro simultaneamente.");

            // Consulta espacial por tile rejeita chunk vazio fora da região dos 128 interatores (ex.: canto (4, 4))
            Bounds emptyCornerChunk = new Bounds(new Vector3(4f, 0f, 4f), new Vector3(6f, 20f, 6f));
            Assert.IsFalse(trail.IntersectsAnyActiveTile(in emptyCornerChunk), "Consulta por tile deve descartar chunks sem rastros ativos.");
            Bounds activeChunk = new Bounds(spawned[64].transform.position, new Vector3(8f, 20f, 8f));
            Assert.IsTrue(trail.IntersectsAnyActiveTile(in activeChunk), "Consulta por tile deve identificar chunks sobre tiles ativos.");

            // Reutilização de buffers: múltiplos passos consecutivos preservam exatamente a mesma memória GPU sem realocar
            long memBefore = trail.EstimatedGpuMemoryBytes;
            for (int f = 0; f < 10; f++)
                trail.StepSimulation(center, 1f / 60f, count, pr, vs, sp, prev, sel);
            Assert.AreEqual(memBefore, trail.EstimatedGpuMemoryBytes, "Memória dos buffers GPU deve permanecer constante em regime estável.");
        }
        finally
        {
            for (int i = 0; i < spawned.Count; i++)
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint13_InteractionLod_ParametersAndDistanceCutoff()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out _, out var td, out var l0, out var l1);
        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            Vector4 lodParams = ctrl.GetInteractionLodParamsVector();
            Assert.Greater(lodParams.x, 0f, "FullDist deve ser > 0.");
            Assert.Greater(lodParams.y, lodParams.x, "TrailOnlyDist deve ser > FullDist.");
            Assert.Greater(lodParams.z, lodParams.y, "MaxDist deve ser > TrailOnlyDist.");
            Assert.GreaterOrEqual(lodParams.w, 4f, "FadeWidth deve garantir transição suave.");
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint13_1_Concentrated128Interactors_SingleTileAndFourTiles_ZeroSilentDiscard()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;
        List<GameObject> spawned = new List<GameObject>(128);
        using var trail = new GrassTrailMapSystem();

        try
        {
            Assert.IsTrue(trail.Initialize(512, 128f, 1.25f, 0.65f, 6f));
            Vector3 center = new Vector3(64f, 0f, 64f);
            Vector4[] pr = new Vector4[128], vs = new Vector4[128], sp = new Vector4[128], prev = new Vector4[128];
            GrassInteractor[] sel = new GrassInteractor[128];

            // 1. 128 objetos concentrados em 1 único tile (8m x 8m em torno de (64, 64))
            for (int i = 0; i < 128; i++)
            {
                GameObject go = new GameObject($"Conc1_{i}");
                go.transform.position = new Vector3(62f + (i % 16) * 0.25f, 0f, 62f + (i / 16) * 0.5f);
                var inter = go.AddComponent<GrassInteractor>();
                inter.Radius = 1.2f;
                inter.Strength = 1.4f;
                spawned.Add(go);
            }

            int cnt = GrassInteractionManager.FillComputeInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
            Assert.AreEqual(128, cnt);
            trail.StepSimulation(center, 0.05f, cnt, pr, vs, sp, prev, sel);

            Assert.AreEqual(0, trail.OverflowTileCount, "Lista dinâmica de tiles não deve sofrer overflow com 128 objetos concentrados em 1 tile.");
            Assert.AreEqual(0, trail.DiscardedTileInteractorReferences, "Zero descartes silenciosos com 128 objetos em 1 tile.");
            Assert.AreEqual(128, trail.UniqueProcessedInteractorCount, "Todos os 128 objetos concentrados devem ser processados.");
            Assert.GreaterOrEqual(trail.MaxInteractorsInSingleTile, 64, "Um único tile deve acomodar muito mais que o antigo limite de 16 interatores.");

            // 2. 128 objetos distribuídos em 4 tiles (32 por tile)
            for (int i = 0; i < 128; i++)
            {
                int q = i / 32;
                float qx = (q % 2 == 0) ? 58f : 70f;
                float qz = (q < 2) ? 58f : 70f;
                spawned[i].transform.position = new Vector3(qx + (i % 8) * 0.3f, 0f, qz + ((i % 32) / 8) * 0.5f);
            }
            cnt = GrassInteractionManager.FillComputeInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
            trail.StepSimulation(center, 0.05f, cnt, pr, vs, sp, prev, sel);
            Assert.AreEqual(0, trail.OverflowTileCount);
            Assert.AreEqual(0, trail.DiscardedTileInteractorReferences);
            Assert.AreEqual(128, trail.UniqueProcessedInteractorCount);
        }
        finally
        {
            for (int i = 0; i < spawned.Count; i++)
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint13_1_MultiTerrainIndependentHistory_BothDirectionsAndReversedOrder()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        GameObject ballGo = new GameObject("MultiTerrain_Ball");
        try
        {
            var inter = ballGo.AddComponent<GrassInteractor>();
            inter.Radius = 1.1f;
            inter.Strength = 2.0f;
            inter.SetExternalVelocity(new Vector3(12f, 0f, 0f));

            Vector4[] pr = new Vector4[16], vs = new Vector4[16], sp = new Vector4[16], prev = new Vector4[16];
            GrassInteractor[] sel = new GrassInteractor[16];

            // Executa travessia de fronteira A -> B em ordem normal (mapA depois mapB) e invertida (mapB depois mapA)
            float RunCrossing(bool reverseOrder)
            {
                using var mapA = new GrassTrailMapSystem();
                using var mapB = new GrassTrailMapSystem();
                Assert.IsTrue(mapA.Initialize(256, 64f, 1.25f, 0.65f, 8f));
                Assert.IsTrue(mapB.Initialize(256, 64f, 1.25f, 0.65f, 8f));
                Vector3 centerA = new Vector3(32f, 0f, 32f);
                Vector3 centerB = new Vector3(80f, 0f, 32f);

                // Passos largos de 3.0 m (> 2*raio) para depender 100% do sweep independente por mapa!
                float[] xs = { 56f, 59f, 62f, 65f, 68f };
                for (int s = 0; s < xs.Length; s++)
                {
                    ballGo.transform.position = new Vector3(xs[s], 0f, 32f);
                    int cnt = GrassInteractionManager.FillGpuInteractorBuffers(centerA, pr, vs, sp, null, false, 0f, 0f, prev, sel);
                    if (!reverseOrder)
                    {
                        mapA.StepSimulation(centerA, 0.05f, cnt, pr, vs, sp, prev, sel);
                        mapB.StepSimulation(centerB, 0.05f, cnt, pr, vs, sp, prev, sel);
                    }
                    else
                    {
                        mapB.StepSimulation(centerB, 0.05f, cnt, pr, vs, sp, prev, sel);
                        mapA.StepSimulation(centerA, 0.05f, cnt, pr, vs, sp, prev, sel);
                    }
                }

                // Ponto médio entre 59 e 62 (x=60.5) deve estar preenchido em ambos os mapas independente da ordem!
                Color pxA = mapA.ReadTrailPixelForTesting(new Vector3(60.5f, 0f, 32.3f));
                Color pxB = mapB.ReadTrailPixelForTesting(new Vector3(60.5f, 0f, 32.3f));
                float magA = new Vector2(pxA.r, pxA.g).magnitude;
                float magB = new Vector2(pxB.r, pxB.g).magnitude;
                Assert.Greater(magA, 0.08f, $"MapA deve preservar sweep contínuo (reverse={reverseOrder}).");
                Assert.Greater(magB, 0.08f, $"MapB deve preservar sweep contínuo (reverse={reverseOrder}).");
                return magA + magB;
            }

            float normalSum = RunCrossing(reverseOrder: false);
            float reverseSum = RunCrossing(reverseOrder: true);
            Assert.AreEqual(normalSum, reverseSum, 0.02f, "Ordem de atualização dos terrenos não deve alterar a continuidade dos rastros.");
        }
        finally
        {
            Object.DestroyImmediate(ballGo);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint13_1_DeactivationAnd8mMove_ZeroRetroactiveTrail()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        GameObject ballGo = new GameObject("Deactivate_Ball");
        using var trail = new GrassTrailMapSystem();
        try
        {
            Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 8f));
            var inter = ballGo.AddComponent<GrassInteractor>();
            inter.Radius = 1.2f;
            inter.Strength = 2.0f;

            Vector3 center = new Vector3(32f, 0f, 32f);
            Vector4[] pr = new Vector4[16], vs = new Vector4[16], sp = new Vector4[16], prev = new Vector4[16];
            GrassInteractor[] sel = new GrassInteractor[16];

            // 1. Carimba em x=26
            ballGo.transform.position = new Vector3(26f, 0f, 32f);
            int cnt = GrassInteractionManager.FillGpuInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
            trail.StepSimulation(center, 0.05f, cnt, pr, vs, sp, prev, sel);

            // 2. Desativa interator (sai da seleção), avança 1 passo, move 8 m até x=34 e reativa!
            inter.InteractionActive = false;
            cnt = GrassInteractionManager.FillGpuInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
            trail.StepSimulation(center, 0.05f, cnt, pr, vs, sp, prev, sel);

            ballGo.transform.position = new Vector3(34f, 0f, 32f);
            inter.InteractionActive = true;
            cnt = GrassInteractionManager.FillGpuInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
            trail.StepSimulation(center, 0.05f, cnt, pr, vs, sp, prev, sel);

            // Trecho intermediário (x=30) deve permanecer 100% intacto (0 rastro retroativo!)
            Color midPx = trail.ReadTrailPixelForTesting(new Vector3(30f, 0f, 32f));
            Assert.AreEqual(0f, new Vector2(midPx.r, midPx.g).magnitude, 1e-4f, "Deslocar 8m enquanto inativo não deve criar rastro retroativo no trecho intermediário.");
        }
        finally
        {
            Object.DestroyImmediate(ballGo);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint13_1_HeightVersionOnly_DensityAndAlphamapPaintDoNotRebuildHeightmap()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        GrassStreamingManager streaming = new GrassStreamingManager();
        using var trail = new GrassTrailMapSystem();

        try
        {
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("HVSp", new Vector2(0.05f, 0.5f), 4f, null) };
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 3, TargetBladesPerSquareMeter = 8f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f, MinTextureWeight = 0.1f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f, MinScaleMultiplier = 1f, MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true, Seed = 1313
            };
            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 60f, 1f);
            var sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(renderer.Initialize(species, null, 32L * 1024L * 1024L, 16384, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 1f, 1f, 1313, lod));
            streaming.Initialize(sampler, renderer, 32, 0.6f, 0.5f);
            streaming.ConfigureAsyncBurst(species, enableAsyncBurst: true, maxConcurrentJobs: 2);

            Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 8f));
            trail.SetTerrainHeightmap(terrain, 1.0f, forceRebuild: false, heightmapVersion: streaming.CurrentHeightmapVersion);
            int initialRebuilds = trail.HeightmapRebuildCount;
            Assert.AreEqual(1, initialRebuilds);

            // Pintura de alphamap e densidade NÃO deve avançar HeightVersion nem reconstruir heightmap!
            Bounds editB = new Bounds(new Vector3(48f, 0f, 48f), new Vector3(8f, 10f, 8f));
            streaming.InvalidateRegion(editB, TerrainInvalidationKind.AlphamapPaint);
            streaming.InvalidateRegion(editB, TerrainInvalidationKind.DensityMaskEdit);
            trail.SetTerrainHeightmap(terrain, 1.0f, forceRebuild: false, heightmapVersion: streaming.CurrentHeightmapVersion);
            Assert.AreEqual(initialRebuilds, trail.HeightmapRebuildCount, "Pinturas de textura/densidade não devem reconstruir o heightmap de rastros.");

            // Escultura de altura (HeightSculpt) DEVE avançar HeightVersion e reconstruir o heightmap!
            streaming.InvalidateRegion(editB, TerrainInvalidationKind.HeightSculpt);
            trail.SetTerrainHeightmap(terrain, 1.0f, forceRebuild: false, heightmapVersion: streaming.CurrentHeightmapVersion);
            Assert.AreEqual(initialRebuilds + 1, trail.HeightmapRebuildCount, "Escultura de relevo (HeightSculpt) deve reconstruir o heightmap.");
        }
        finally
        {
            streaming.Reset();
            renderer.ReleaseAllResources();
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint13_1_SubTileCameraOscillation_NoArtificialTileExpansion()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        using var trail = new GrassTrailMapSystem();
        Assert.IsTrue(trail.Initialize(512, 128f, 1.25f, 0.65f, 10f));

        Vector4[] pr = new Vector4[16], vs = new Vector4[16], sp = new Vector4[16];
        pr[0] = new Vector4(64f, 0f, 64f, 1.5f);
        vs[0] = new Vector4(0.5f, 0f, 0f, 2.0f);

        // 1 único impacto e retira o interator
        trail.StepSimulation(new Vector3(64f, 0f, 64f), 0.05f, 1, pr, vs, sp);
        int worldTilesAfterStamp = trail.ActiveWorldTileCount;
        Assert.Greater(worldTilesAfterStamp, 0);
        Assert.LessOrEqual(worldTilesAfterStamp, 4, "1 impacto pequeno deve ativar no máximo 4 tiles mundiais.");

        // Oscila a câmera 60 vezes em deslocamentos sub-tile (±2.5 m < 8 m) sem interator
        for (int i = 0; i < 60; i++)
        {
            float ox = Mathf.Sin(i * 0.7f) * 2.5f;
            float oz = Mathf.Cos(i * 0.9f) * 2.5f;
            trail.StepSimulation(new Vector3(64f + ox, 0f, 64f + oz), 1f / 60f, 0, pr, vs, sp);
        }

        Assert.LessOrEqual(trail.ActiveWorldTileCount, worldTilesAfterStamp, "Oscilações sub-tile da câmera não devem expandir artificialmente os tiles mundiais ativos.");
        Assert.LessOrEqual(trail.ActiveTileCount, 9, "Projeção local durante oscilações sub-tile não deve espalhar rastros pelo mapa.");
    }

    [Test]
    public void Sprint13_1_MovingTrajectory_90And165FpsAndVariableDt()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        GameObject go = new GameObject("MovingBall_90_165_VRR");
        try
        {
            var inter = go.AddComponent<GrassInteractor>();
            inter.Radius = 1.6f;
            inter.Strength = 2.0f;
            inter.SetExternalVelocity(new Vector3(10f, 0f, 0f));

            Vector4[] pr = new Vector4[16], vs = new Vector4[16], sp = new Vector4[16], prev = new Vector4[16];
            GrassInteractor[] sel = new GrassInteractor[16];
            Vector3 center = new Vector3(32f, 0f, 32f);

            float MeasureAvgBend(float[] dts)
            {
                using var trail = new GrassTrailMapSystem();
                Assert.IsTrue(trail.Initialize(256, 64f, 1.25f, 0.65f, 10f));
                float totalTime = 0f;
                for (int i = 0; i < dts.Length; i++) totalTime += dts[i];
                float elapsed = 0f;
                go.transform.position = new Vector3(22f, 0f, 32f);
                for (int i = 0; i < dts.Length; i++)
                {
                    elapsed += dts[i];
                    go.transform.position = new Vector3(Mathf.Lerp(22f, 42f, elapsed / totalTime), 0f, 32f);
                    int cnt = GrassInteractionManager.FillGpuInteractorBuffers(center, pr, vs, sp, null, false, 0f, 0f, prev, sel);
                    trail.StepSimulation(center, dts[i], cnt, pr, vs, sp, prev, sel);
                }
                float sum = 0f;
                for (int p = 0; p < 5; p++)
                {
                    Color px = trail.ReadTrailPixelForTesting(new Vector3(25f + p * 3.5f, 0f, 32.4f));
                    sum += new Vector2(px.r, px.g).magnitude;
                }
                return sum / 5f;
            }

            float[] MakeFixed(int fps) { var a = new float[fps * 2]; for (int i = 0; i < a.Length; i++) a[i] = 1f / fps; return a; }
            // VRR variável alternando entre 45, 75, 120 e 165 Hz totalizando ~2.0 s
            List<float> vrr = new List<float>();
            float[] cycle = { 1f / 45f, 1f / 75f, 1f / 120f, 1f / 165f };
            float acc = 0f; int ci = 0;
            while (acc < 2.0f) { float d = Mathf.Min(cycle[ci++ % cycle.Length], 2.0f - acc); vrr.Add(d); acc += d; }

            float ref60 = MeasureAvgBend(MakeFixed(60));
            float b90 = MeasureAvgBend(MakeFixed(90));
            float b165 = MeasureAvgBend(MakeFixed(165));
            float bVrr = MeasureAvgBend(vrr.ToArray());

            Assert.LessOrEqual(Mathf.Abs(b90 - ref60) / ref60, 0.05f, "90 FPS dentro de 5% de 60 FPS.");
            Assert.LessOrEqual(Mathf.Abs(b165 - ref60) / ref60, 0.05f, "165 FPS dentro de 5% de 60 FPS.");
            Assert.LessOrEqual(Mathf.Abs(bVrr - ref60) / ref60, 0.05f, "Intervalos variáveis (VRR) dentro de 5% de 60 FPS.");
        }
        finally
        {
            Object.DestroyImmediate(go);
            GrassInteractionManager.ClearAllForTesting();
        }
    }

    [Test]
    public void Sprint13_1_PerChunkInteractorMask_CpuVsGpuComputeEquivalence()
    {
        if (!GrassGpuCullingSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader indisponível.");

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GameObject camGo = new GameObject("MaskEqCam");
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(64f, 18f, 10f);
            cam.transform.LookAt(new Vector3(64f, 0f, 64f));

            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("MaskSp", new Vector2(0.05f, 0.5f), 4f, null) };
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 2, TargetBladesPerSquareMeter = 6f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f, MinTextureWeight = 0.1f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f, MinScaleMultiplier = 1f, MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true, Seed = 1314
            };
            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 120f, 1f);
            var sampler = new GrassDistributionSampler(proc, layers, species, settings);
            Assert.IsTrue(renderer.Initialize(species, null, 32L * 1024L * 1024L, 16384, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 1f, 1f, 1314, lod));

            var batch = new List<GrassBladeSample>();
            for (int cx = 0; cx < 4; cx++)
            {
                for (int cz = 0; cz < 4; cz++)
                {
                    batch.Clear();
                    sampler.SampleChunkProgressive(cx, cz, 32, 0f, 1f, batch, out Bounds b, out _);
                    if (batch.Count > 0)
                        renderer.TryAllocateAndUploadChunk(batch, b, Vector3.zero, 0.7f, false, out _, 0);
                }
            }

            Vector4[] pr = new Vector4[16], sp = new Vector4[16];
            pr[0] = new Vector4(20f, 0f, 50f, 3.0f);
            pr[1] = new Vector4(85f, 0f, 50f, 3.0f);
            renderer.SetActiveInteractors(2, pr, sp);
            renderer.SetTrailMapState(false, default, null, 110f);

            Bounds worldB = new Bounds(new Vector3(64f, 0f, 64f), new Vector3(140f, 40f, 140f));
            GrassCullingStats stats = default;
            renderer.RenderVisibleChunks(cam, true, 120f, true, 2f, worldB, ref stats, lod, false, GrassDistanceMetric.Distance3D, false, false, terrain);
            int cpuAffected = renderer.LastInteractionAffectedChunkCount;
            Assert.Greater(cpuAffected, 0, "Interatores devem afetar ao menos 1 chunk no CPU Culling.");
            Assert.Less(cpuAffected, renderer.ResidentChunkCount, "Máscara espacial não deve marcar todos os chunks.");

            int cpuCmdCount = renderer.ReadActiveCommandsAndMasksForValidation(0, out var cpuCmds, out var cpuMasks);
            Assert.Greater(cpuCmdCount, 0);
            var cpuMaskByStartInstance = new Dictionary<uint, uint>();
            for (int i = 0; i < cpuCmdCount; i++)
            {
                if (cpuCmds[i].instanceCount > 0)
                    cpuMaskByStartInstance[cpuCmds[i].startInstance] = cpuMasks[i];
            }

            // Executa também no caminho GPU Compute Culling e compara 1:1 por identidade (startInstance -> máscara)!
            renderer.RenderVisibleChunks(cam, true, 120f, true, 2f, worldB, ref stats, lod, false, GrassDistanceMetric.Distance3D, true, false, terrain);
            Assert.IsTrue(renderer.LastFrameUsedGpuCulling, "GPU Compute Culling com máscaras individuais por chunk deve executar sem fallback.");

            int gpuCmdCount = renderer.ReadActiveCommandsAndMasksForValidation(0, out var gpuCmds, out var gpuMasks);
            var gpuMaskByStartInstance = new Dictionary<uint, uint>();
            for (int i = 0; i < gpuCmdCount; i++)
            {
                if (gpuCmds[i].instanceCount > 0)
                    gpuMaskByStartInstance[gpuCmds[i].startInstance] = gpuMasks[i];
            }

            Assert.AreEqual(cpuMaskByStartInstance.Count, gpuMaskByStartInstance.Count, "Mesma quantidade de chunks/comandos ativos entre CPU e GPU Culling.");
            foreach (var kv in cpuMaskByStartInstance)
            {
                Assert.IsTrue(gpuMaskByStartInstance.TryGetValue(kv.Key, out uint gpuMask), $"Chunk startInstance={kv.Key} presente na CPU deve estar presente na GPU.");
                Assert.AreEqual(kv.Value, gpuMask, $"Máscara individual de interação deve ser idêntica entre CPU ({kv.Value}) e GPU ({gpuMask}) para startInstance={kv.Key}.");
            }

            // 2. Também valida paridade no regime somente-rastros (TrailOnly = bit 20) e sem interação (NoInteraction = bit 21)
            Bounds trailBounds = new Bounds(new Vector3(20f, 0f, 50f), new Vector3(12f, 40f, 12f));
            renderer.SetActiveInteractors(0, pr, sp);
            renderer.SetTrailMapState(true, trailBounds, null, 110f);
            renderer.RenderVisibleChunks(cam, true, 120f, true, 2f, worldB, ref stats, lod, false, GrassDistanceMetric.Distance3D, false, false, terrain);
            int cpuTrailCmdsN = renderer.ReadActiveCommandsAndMasksForValidation(0, out var cpuTCmds, out var cpuTMasks);
            var cpuTrailMap = new Dictionary<uint, uint>();
            for (int i = 0; i < cpuTrailCmdsN; i++) if (cpuTCmds[i].instanceCount > 0) cpuTrailMap[cpuTCmds[i].startInstance] = cpuTMasks[i];

            renderer.RenderVisibleChunks(cam, true, 120f, true, 2f, worldB, ref stats, lod, false, GrassDistanceMetric.Distance3D, true, false, terrain);
            int gpuTrailCmdsN = renderer.ReadActiveCommandsAndMasksForValidation(0, out var gpuTCmds, out var gpuTMasks);
            var gpuTrailMap = new Dictionary<uint, uint>();
            for (int i = 0; i < gpuTrailCmdsN; i++) if (gpuTCmds[i].instanceCount > 0) gpuTrailMap[gpuTCmds[i].startInstance] = gpuTMasks[i];

            Assert.AreEqual(cpuTrailMap.Count, gpuTrailMap.Count);
            bool sawTrailOnly = false, sawNoInteraction = false;
            foreach (var kv in cpuTrailMap)
            {
                Assert.IsTrue(gpuTrailMap.TryGetValue(kv.Key, out uint gm));
                Assert.AreEqual(kv.Value, gm, $"Paridade TrailOnly/NoInteraction divergente em startInstance={kv.Key}.");
                if (kv.Value == (1u << 20)) sawTrailOnly = true;
                if (kv.Value == (1u << 21)) sawNoInteraction = true;
            }
            Assert.IsTrue(sawTrailOnly, "Deve haver chunks marcados com TrailOnly (bit 20).");
            Assert.IsTrue(sawNoInteraction, "Deve haver chunks marcados com NoInteraction (bit 21).");
        }
        finally
        {
            renderer.ReleaseAllResources();
            Object.DestroyImmediate(camGo);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint13_1_WorstCase32768References_128GiantInteractorsZeroOverflow()
    {
        if (!GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader / R16G16B16A16_SFloat indisponível nesta plataforma.");

        using var trail = new GrassTrailMapSystem();
        Assert.IsTrue(trail.Initialize(256, 128f, 1.25f, 0.65f, 6f));

        Vector4[] pr = new Vector4[128], vs = new Vector4[128], sp = new Vector4[128];
        for (int i = 0; i < 128; i++)
        {
            // Raio gigantesco (80 m) cobrindo todos os 256 tiles simultaneamente -> pior caso teórico 128 × 256 = 32.768 referências!
            pr[i] = new Vector4(64f, 0f, 64f, 80f);
            vs[i] = new Vector4(0.3f, 0f, 0.3f, 1.0f);
        }
        trail.StepSimulation(new Vector3(64f, 0f, 64f), 0.05f, 128, pr, vs, sp);

        Assert.AreEqual(0, trail.OverflowTileCount, "Buffer de 32.768 slots deve acomodar o pior caso teórico sem overflow.");
        Assert.AreEqual(0, trail.DiscardedTileInteractorReferences);
        Assert.AreEqual(128, trail.UniqueProcessedInteractorCount);
        Assert.AreEqual(32768, trail.TotalTileReferences);
    }

    [Test]
    public void Sprint13_1_FrameTimingValidation_RejectsAnomaliesAndTracksReasons()
    {
        // Simula o wraparound D3D12 observado no benchmark (16.647.890.000.000 ms), NaN, Infinity, zero e negativo
        Assert.IsFalse(GrassValidationCourse.TryValidateFrameTimingMs(false, 4.0, out float v0, out string r0));
        Assert.AreEqual(GrassValidationCourse.TimingRejectNoSample, r0);
        Assert.Less(v0, 0f);

        Assert.IsFalse(GrassValidationCourse.TryValidateFrameTimingMs(true, double.NaN, out _, out string r1));
        Assert.AreEqual(GrassValidationCourse.TimingRejectNonFinite, r1);

        Assert.IsFalse(GrassValidationCourse.TryValidateFrameTimingMs(true, double.PositiveInfinity, out _, out string r2));
        Assert.AreEqual(GrassValidationCourse.TimingRejectNonFinite, r2);

        Assert.IsFalse(GrassValidationCourse.TryValidateFrameTimingMs(true, 0.0, out _, out string r3));
        Assert.AreEqual(GrassValidationCourse.TimingRejectNonPositive, r3);

        Assert.IsFalse(GrassValidationCourse.TryValidateFrameTimingMs(true, -2.5, out _, out string r4));
        Assert.AreEqual(GrassValidationCourse.TimingRejectNonPositive, r4);

        Assert.IsFalse(GrassValidationCourse.TryValidateFrameTimingMs(true, 16647890000000.0, out _, out string r5));
        Assert.AreEqual(GrassValidationCourse.TimingRejectAboveMaxPlausible, r5);

        Assert.IsTrue(GrassValidationCourse.TryValidateFrameTimingMs(true, 5.42, out float vOk, out string rOk));
        Assert.AreEqual(GrassValidationCourse.TimingRejectNone, rOk);
        Assert.AreEqual(5.42f, vOk, 1e-4f);

        // ComputePercentiles também deve blindar contra amostras absurdas mesmo se marcadas como HasValidGpuTiming = true
        var samples = new List<GrassValidationCourse.FrameSample>
        {
            new GrassValidationCourse.FrameSample { HasValidGpuTiming = true, GpuFrameMs = 4.0f, WallFrameMs = 5.0f, DrawnBlades = 100 },
            new GrassValidationCourse.FrameSample { HasValidGpuTiming = true, GpuFrameMs = 6.0f, WallFrameMs = 7.0f, DrawnBlades = 100 },
            new GrassValidationCourse.FrameSample { HasValidGpuTiming = true, GpuFrameMs = 1.66e13f, WallFrameMs = 6.0f, DrawnBlades = 100, GpuTimingRejectReason = GrassValidationCourse.TimingRejectAboveMaxPlausible },
            new GrassValidationCourse.FrameSample { HasValidGpuTiming = false, GpuFrameMs = -1f, WallFrameMs = 6.0f, DrawnBlades = 100, GpuTimingRejectReason = GrassValidationCourse.TimingRejectNoSample }
        };
        var summary = GrassValidationCourse.ComputePercentiles(samples);
        Assert.AreEqual(2, summary.ValidGpuSamples);
        Assert.AreEqual(2, summary.RejectedGpuSamples);
        Assert.AreEqual(1, summary.RejectedGpuAboveMaxPlausible);
        Assert.AreEqual(1, summary.RejectedGpuNoSample);
        Assert.LessOrEqual(summary.GpuP95, 6.1f, "Outlier > 1000 ms não pode contaminar os percentis.");
    }

    [Test]
    public void Sprint13_1_SeparatedTrailsABC_RealTrailMap_CpuVsGpuTileParity()
    {
        if (!GrassGpuCullingSystem.IsPlatformSupported() || !GrassTrailMapSystem.IsPlatformSupported())
            Assert.Ignore("ComputeShader ou GrassTrailMapSystem indisponível.");

        CreateTestTerrain(Vector3.zero, new Vector3(128f, 15f, 128f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        GameObject camGo = new GameObject("SepTrailCam");
        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        using var trail = new GrassTrailMapSystem();
        try
        {
            Assert.IsTrue(trail.Initialize(256, 128f, 1.25f, 0.65f, 6f));

            // Câmera elevada vendo toda a faixa [0..128] × [0..128]
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(64f, 60f, -20f);
            cam.transform.LookAt(new Vector3(64f, 0f, 64f));

            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("SepSp", new Vector2(0.05f, 0.5f), 4f, null) };
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 2, TargetBladesPerSquareMeter = 4f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.2f, MinTextureWeight = 0.1f, NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 24f, ClumpingWorldScaleMeters = 12f, MinimumAcceptableNoise = 0f,
                TerrainNormalBlend = 0.7f, MinScaleMultiplier = 1f, MaxScaleMultiplier = 1f,
                HasTerrainColorMap = true, Seed = 1319
            };
            var lod = new GrassLodSettings();
            lod.Enabled = true;
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, 220f, 1f);
            var sampler = new GrassDistributionSampler(proc, layers, species, settings);

            // Bloco pequeno (2048 instâncias) para forçar múltiplos blocos GPU no mesmo terreno
            Assert.IsTrue(renderer.Initialize(species, null, 32L * 1024L * 1024L, 2048, GrassInstanceFormat.Compact16Bytes,
                false, GrassDistributionMode.Clumps, 1f, 1f, 1319, lod));

            var batch = new List<GrassBladeSample>();
            for (int cx = 0; cx < 4; cx++)
            {
                for (int cz = 0; cz < 4; cz++)
                {
                    batch.Clear();
                    sampler.SampleChunkProgressive(cx, cz, 32, 0f, 1f, batch, out Bounds b, out _);
                    if (batch.Count > 0)
                        renderer.TryAllocateAndUploadChunk(batch, b, Vector3.zero, 0.7f, false, out _, 0);
                }
            }
            Assert.GreaterOrEqual(renderer.BlockCount, 2, "Teste deve exercitar múltiplos blocos GPU.");

            // Cenário [Rastro ativo A] [Região vazia B] [Rastro ativo C]
            // A em x=16, z=64 (chunk cx=0, cz=2), C em x=112, z=64 (chunk cx=3, cz=2), região B em x=[32..96] vazia!
            Vector4[] pr = new Vector4[16], vs = new Vector4[16], sp = new Vector4[16];
            pr[0] = new Vector4(16f, 0f, 64f, 3.0f);
            vs[0] = new Vector4(0.5f, 0f, 0f, 1.0f);
            pr[1] = new Vector4(112f, 0f, 64f, 3.0f);
            vs[1] = new Vector4(-0.5f, 0f, 0f, 1.0f);
            trail.StepSimulation(new Vector3(64f, 0f, 64f), 0.05f, 2, pr, vs, sp);

            Assert.IsTrue(trail.HasActiveTrails);
            // Confirma que a região B está DENTRO da AABB agregada dos rastros, mas NÃO intersecta nenhum tile ativo!
            Bounds emptyMiddleB = new Bounds(new Vector3(64f, 0f, 64f), new Vector3(24f, 20f, 24f));
            Assert.IsTrue(trail.ActiveTrailWorldBounds.Intersects(emptyMiddleB), "Região B deve estar dentro da AABB agregada A..C.");
            Assert.IsFalse(trail.IntersectsAnyActiveTile(in emptyMiddleB), "Região B não deve intersectar nenhum tile ativo.");

            // Sem interatores diretos (somente rastros residuais do GrassTrailMapSystem real!)
            renderer.SetActiveInteractors(0, pr, sp);
            renderer.SetTrailMapState(true, trail.ActiveTrailWorldBounds, trail, 220f);

            Bounds worldB = new Bounds(new Vector3(64f, 0f, 64f), new Vector3(140f, 40f, 140f));
            GrassCullingStats stats = default;

            // CPU Culling
            renderer.RenderVisibleChunks(cam, true, 220f, true, 2f, worldB, ref stats, lod, false, GrassDistanceMetric.Distance3D, false, false, terrain);
            var cpuAll = new Dictionary<(int block, uint start), uint>();
            for (int blk = 0; blk < renderer.BlockCount; blk++)
            {
                int n = renderer.ReadActiveCommandsAndMasksForValidation(blk, out var cmds, out var masks);
                for (int i = 0; i < n; i++)
                    if (cmds[i].instanceCount > 0)
                        cpuAll[(blk, cmds[i].startInstance)] = masks[i];
            }

            // GPU Compute Culling com bitmask 16x16 de tiles reais
            renderer.RenderVisibleChunks(cam, true, 220f, true, 2f, worldB, ref stats, lod, false, GrassDistanceMetric.Distance3D, true, false, terrain);
            Assert.IsTrue(renderer.LastFrameUsedGpuCulling);
            var gpuAll = new Dictionary<(int block, uint start), uint>();
            for (int blk = 0; blk < renderer.BlockCount; blk++)
            {
                int n = renderer.ReadActiveCommandsAndMasksForValidation(blk, out var cmds, out var masks);
                for (int i = 0; i < n; i++)
                    if (cmds[i].instanceCount > 0)
                        gpuAll[(blk, cmds[i].startInstance)] = masks[i];
            }

            Assert.AreEqual(cpuAll.Count, gpuAll.Count, "Mesmo número de comandos ativos entre CPU e GPU em múltiplos blocos.");
            int trailOnlyCount = 0, noInterCount = 0;
            foreach (var kv in cpuAll)
            {
                Assert.IsTrue(gpuAll.TryGetValue(kv.Key, out uint gm), $"Faltou comando {kv.Key} na GPU.");
                Assert.AreEqual(kv.Value, gm, $"Divergência CPU ({kv.Value}) vs GPU ({gm}) em {kv.Key} no cenário A-B-C.");
                if (kv.Value == (1u << 20)) trailOnlyCount++;
                else if (kv.Value == (1u << 21)) noInterCount++;
            }

            Assert.GreaterOrEqual(trailOnlyCount, 2, "Pelo menos os chunks em A e C devem receber TrailOnly (bit 20).");
            Assert.GreaterOrEqual(noInterCount, 4, "Chunks na região vazia B (dentro da AABB A..C) devem receber NoInteraction (bit 21) em CPU e GPU.");
        }
        finally
        {
            renderer.ReleaseAllResources();
            Object.DestroyImmediate(camGo);
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    private static T FindInSceneRoots<T>(UnityEngine.SceneManagement.Scene scene) where T : Component
    {
        var roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            T comp = roots[i].GetComponentInChildren<T>(true);
            if (comp != null) return comp;
        }
        return null;
    }

    [Test]
    public void Issue28_ChunkMeshesCompatibilityScene_PreservesLegacyChunkMeshesAndShaderGraphWithoutSerializedMeshes()
    {
        const string compatPath = "Assets/Scenes/Tests/ChunkMeshesCompatibility.unity";
        string fullPath = System.IO.Path.GetFullPath(compatPath);
        Assert.IsTrue(System.IO.File.Exists(fullPath), $"Cena de compatibilidade ausente em {compatPath}.");
        long sizeBytes = new System.IO.FileInfo(fullPath).Length;
        Assert.Less(sizeBytes, 100L * 1024L, $"ChunkMeshesCompatibility.unity não deve serializar malhas geradas ({sizeBytes} B).");

        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(compatPath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
        try
        {
            Assert.IsTrue(scene.IsValid());
            var ctrl = FindInSceneRoots<GrassGenerationController>(scene);
            var terrain = FindInSceneRoots<Terrain>(scene);
            Assert.IsNotNull(ctrl, "GrassGenerationController ausente em ChunkMeshesCompatibility.unity.");
            Assert.IsNotNull(terrain, "Terrain ausente em ChunkMeshesCompatibility.unity.");
            Assert.AreEqual(GrassRenderingMode.ChunkMeshes, ctrl.RenderingMode, "Cena de compatibilidade deve preservar o modo ChunkMeshes.");
            Assert.IsFalse(ctrl.EnableProximityStreaming, "Cena de compatibilidade não deve ativar streaming.");
            Assert.IsNotNull(ctrl.GrassMaterial, "Material Shader Graph (M_Grass) deve permanecer atribuído.");
            Assert.IsNotNull(ctrl.TerrainColorMap, "TerrainColorMap deve permanecer atribuído.");
            Assert.IsNotNull(ctrl.TerrainNormalMap, "TerrainNormalMap deve permanecer atribuído.");
        }
        finally
        {
            if (scene.IsValid())
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void Issue28_SampleScene_MigratedToIndirectStreamingWithCompatibleFallback()
    {
        const string samplePath = "Assets/Scenes/SampleScene.unity";
        string fullPath = System.IO.Path.GetFullPath(samplePath);
        Assert.IsTrue(System.IO.File.Exists(fullPath), $"SampleScene ausente em {samplePath}.");
        long sizeBytes = new System.IO.FileInfo(fullPath).Length;
        Assert.Less(sizeBytes, 100L * 1024L, $"SampleScene.unity não deve serializar malhas geradas ({sizeBytes} B).");

        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(samplePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
        try
        {
            Assert.IsTrue(scene.IsValid());
            var ctrl = FindInSceneRoots<GrassGenerationController>(scene);
            var terrain = FindInSceneRoots<Terrain>(scene);
            var cam = FindInSceneRoots<Camera>(scene);
            Assert.IsNotNull(ctrl);
            Assert.IsNotNull(terrain);
            Assert.IsNotNull(cam);

            Assert.AreEqual(GrassRenderingMode.IndirectInstanced, ctrl.RenderingMode, "SampleScene deve usar IndirectInstanced.");
            Assert.AreEqual(GrassInstanceFormat.Compact16Bytes, ctrl.InstanceFormat, "SampleScene deve usar Compact16Bytes.");
            Assert.IsTrue(ctrl.EnableProximityStreaming, "SampleScene deve ter streaming por proximidade habilitado.");
            Assert.IsTrue(ctrl.UseAsyncBurstStreaming, "SampleScene deve ter Async Burst Streaming habilitado.");
            Assert.AreEqual(512f, ctrl.MemoryBudgetMiB, 1f, "Orçamento da SampleScene migrada deve ser 512 MiB.");
            Assert.IsNotNull(ctrl.GrassMaterial, "Alternativa compatível (M_Grass / ChunkMeshes) deve permanecer atribuída.");
            Assert.IsNotNull(ctrl.TerrainColorMap, "TerrainColorMap deve permanecer atribuído.");
            Assert.IsNotNull(ctrl.TerrainNormalMap, "TerrainNormalMap deve permanecer atribuído.");
            Assert.IsNotNull(ctrl.GrassCoverageMap, "GrassCoverageMap deve estar presente e resolvido em disco.");
            Assert.IsNotNull(ctrl.GrassMeanColorMap, "GrassMeanColorMap deve estar presente e resolvido em disco.");
            Assert.AreEqual(95f, ctrl.MaxRenderDistance, 0.5f, "Alcance visual autoral (95 m) deve ser preservado.");
        }
        finally
        {
            if (scene.IsValid())
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void Issue28_MigrationTool_IdempotencyGuardNeverOverwritesLegacyReference()
    {
        Assert.IsTrue(GrassIssue28MigrationTool.CanCreateCompatibilityCopy(false, GrassRenderingMode.ChunkMeshes),
            "Deve permitir criar cópia apenas quando ainda não existe e a origem é ChunkMeshes.");
        Assert.IsFalse(GrassIssue28MigrationTool.CanCreateCompatibilityCopy(true, GrassRenderingMode.ChunkMeshes),
            "Nunca deve sobrescrever ChunkMeshesCompatibility.unity já existente.");
        Assert.IsFalse(GrassIssue28MigrationTool.CanCreateCompatibilityCopy(false, GrassRenderingMode.IndirectInstanced),
            "Nunca deve gerar cópia de compatibilidade a partir de uma cena já migrada.");
        Assert.IsFalse(GrassIssue28MigrationTool.CanCreateCompatibilityCopy(true, GrassRenderingMode.IndirectInstanced),
            "Reexecução após migração não deve sobrescrever a referência legada.");

        // Seleção de cena por etapa de captura (Before vs After)
        Assert.AreEqual("Assets/Scenes/SampleScene.unity",
            GrassIssue28MigrationTool.ResolveCaptureScenePath(isBeforeCapture: true, GrassRenderingMode.ChunkMeshes, compatSceneExists: false));
        Assert.AreEqual("Assets/Scenes/Tests/ChunkMeshesCompatibility.unity",
            GrassIssue28MigrationTool.ResolveCaptureScenePath(isBeforeCapture: true, GrassRenderingMode.IndirectInstanced, compatSceneExists: true),
            "Captura Before após migração deve usar ChunkMeshesCompatibility.unity.");
        Assert.AreEqual("Assets/Scenes/SampleScene.unity",
            GrassIssue28MigrationTool.ResolveCaptureScenePath(isBeforeCapture: false, GrassRenderingMode.IndirectInstanced, compatSceneExists: true),
            "Captura After nunca deve voltar para ChunkMeshesCompatibility.unity.");
        Assert.AreEqual("Assets/Scenes/SampleScene.unity",
            GrassIssue28MigrationTool.ResolveCaptureScenePath(isBeforeCapture: false, GrassRenderingMode.ChunkMeshes, compatSceneExists: true),
            "Captura After deve sempre apontar para SampleScene.unity.");

        Assert.IsTrue(System.IO.File.Exists(System.IO.Path.GetFullPath("Assets/Generated/GrassMaps/Terrain_GrassCoverageMap.png")),
            "Terrain_GrassCoverageMap.png deve existir para versionamento limpo.");
        Assert.IsTrue(System.IO.File.Exists(System.IO.Path.GetFullPath("Assets/Generated/GrassMaps/Terrain_GrassMeanColorMap.png")),
            "Terrain_GrassMeanColorMap.png deve existir para versionamento limpo.");
    }

    [Test]
    public void Sprint14_EnhancedLighting_TranslucencyBacklitExceedsFrontLit_AndGreenExceedsDry()
    {
        var green = GrassSpeciesAppearance.CreateDefault(GrassAppearancePreset.GreenMeadow);
        var dry = GrassSpeciesAppearance.CreateDefault(GrassAppearancePreset.DryVegetation);
        var legacy = GrassSpeciesAppearance.CreateDefault(GrassAppearancePreset.Legacy);

        Assert.Greater(green.TranslucencyStrength, dry.TranslucencyStrength, "Folhas verdes devem transmitir mais luz que folhas secas.");
        Assert.Less(green.Roughness, dry.Roughness, "Folhas verdes frescas devem ter menor rugosidade que folhas secas.");
        Assert.Greater(green.AnisotropicSpecStrength, dry.AnisotropicSpecStrength, "Folhas verdes devem ter brilho anisotrópico mais forte que folhas secas.");
        Assert.AreEqual(0f, legacy.TranslucencyStrength, 1e-4f, "Preset Legacy deve preservar translucência neutra (0).");

        Vector3 baseCol = new Vector3(0.25f, 0.55f, 0.12f);
        Vector3 n = Vector3.forward;
        Vector3 lightDir = Vector3.forward; // luz vindo de +Z
        Vector3 viewBacklit = -Vector3.forward; // câmera olhando para +Z (V = -Z, contraluz!)
        Vector3 viewFrontlit = Vector3.forward; // câmera do mesmo lado da luz (luz frontal)
        Vector3 lightCol = Vector3.one;
        Vector3 tint = new Vector3(0.88f, 0.96f, 0.48f);

        Vector3 backTip = GrassLightingEvaluator.EvaluateTranslucency(baseCol, n, viewBacklit, lightDir, lightCol, 1f, 0.9f, 0f, 0f, green.TranslucencyStrength, 1f, 3.2f, tint);
        Vector3 frontTip = GrassLightingEvaluator.EvaluateTranslucency(baseCol, n, viewFrontlit, lightDir, lightCol, 1f, 0.9f, 0f, 0f, green.TranslucencyStrength, 1f, 3.2f, tint);
        Vector3 backRoot = GrassLightingEvaluator.EvaluateTranslucency(baseCol, n, viewBacklit, lightDir, lightCol, 1f, 0.05f, 0f, 0f, green.TranslucencyStrength, 1f, 3.2f, tint);
        Vector3 backDry = GrassLightingEvaluator.EvaluateTranslucency(baseCol, n, viewBacklit, lightDir, lightCol, 1f, 0.9f, 0f, 0f, dry.TranslucencyStrength, 1f, 3.2f, tint);
        Vector3 backShadowed = GrassLightingEvaluator.EvaluateTranslucency(baseCol, n, viewBacklit, lightDir, lightCol, 0f, 0.9f, 0f, 0f, green.TranslucencyStrength, 1f, 3.2f, tint);

        Assert.Greater(backTip.magnitude, frontTip.magnitude * 2f, "Realce em contraluz deve superar claramente a luz frontal.");
        Assert.Greater(backTip.magnitude, backRoot.magnitude * 2f, "Pontas finas devem transmitir mais luz do que a base espessa.");
        Assert.Greater(backTip.magnitude, backDry.magnitude * 2f, "Espécie verde deve transmitir mais luz do que espécie seca.");
        Assert.AreEqual(0f, backShadowed.magnitude, 1e-5f, "Folha totalmente em sombra não deve emitir translucência direta.");
    }

    [Test]
    public void Sprint14_EnhancedAO_ModulatedByHeightAndClumpDensity_PreventsDoubleDarkeningAtRoot()
    {
        // 1. Modulação por altura (base mais ocluída que topo)
        float aoMidLow = GrassLightingEvaluator.EvaluateEnhancedAO(0.18f, 0f, 0.25f, 0f, 0f, 0.75f, 1f, 0.8f);
        float aoTip = GrassLightingEvaluator.EvaluateEnhancedAO(0.95f, 0f, 0.25f, 0f, 0f, 0.75f, 1f, 0.8f);
        Assert.Less(aoMidLow, aoTip, "Parte inferior do tufo deve ter maior oclusão ambiente que o topo.");
        Assert.AreEqual(1f, aoTip, 1e-3f, "Topo da folha deve convergir para AO = 1.0.");

        // 2. Modulação por densidade do tufo (tufo denso mais ocluído que tufo esparso)
        float aoDense = GrassLightingEvaluator.EvaluateEnhancedAO(0.20f, 0f, 0.25f, 0f, 0f, 0.90f, 1f, 0.8f);
        float aoSparse = GrassLightingEvaluator.EvaluateEnhancedAO(0.20f, 0f, 0.25f, 0f, 0f, 0.10f, 0.2f, 0.8f);
        Assert.Less(aoDense, aoSparse, "Tufo denso deve apresentar maior oclusão ambiente que tufo esparso.");

        // 3. Anti-escurecimento duplicado na raiz: com rootBlendStrength alto, AO na raiz (h=0) relaxa para não criar faixa preta
        float aoRootNoBlend = GrassLightingEvaluator.EvaluateEnhancedAO(0.0f, 0.0f, 0.25f, 0f, 0f, 0.85f, 1f, 0.9f);
        float aoRootStrongBlend = GrassLightingEvaluator.EvaluateEnhancedAO(0.0f, 0.95f, 0.25f, 0f, 0f, 0.85f, 1f, 0.9f);
        Assert.Greater(aoRootStrongBlend, aoRootNoBlend + 0.15f,
            "Quando rootBlendStrength já mistura a raiz ao solo, o AO deve relaxar na raiz para evitar escurecimento duplicado.");

        // 4. Convergência suave à distância (LOD / horizonte)
        float aoFar = GrassLightingEvaluator.EvaluateEnhancedAO(0.15f, 0f, 0.25f, 1.0f, 0f, 0.85f, 1f, 0.9f);
        Assert.AreEqual(1f, aoFar, 1e-4f, "À distância (farMask=1), AO deve relaxar completamente para 1.0.");
    }

    [Test]
    public void Sprint14_AnisotropicSpecular_DistinguishesGlossyGreenFromMatteDry_AndSyncsShaderBuffers()
    {
        var green = GrassSpeciesAppearance.CreateDefault(GrassAppearancePreset.GreenMeadow);
        var dry = GrassSpeciesAppearance.CreateDefault(GrassAppearancePreset.DryVegetation);

        Vector3 baseCol = new Vector3(0.25f, 0.50f, 0.15f);
        Vector3 normal = Vector3.forward;
        Vector3 tangent = Vector3.up;
        Vector3 lightDir = new Vector3(0f, 0.45f, 0.89f).normalized;
        Vector3 viewDir = new Vector3(0f, -0.45f, 0.89f).normalized; // H próximo de +Z (perpendicular a tangent -> sinTH ~ 1!)

        Vector3 specGreen = GrassLightingEvaluator.EvaluateAnisotropicSpecular(baseCol, normal, tangent, viewDir, lightDir, Vector3.one, 1f, 1f, 0f, 0f, green.Roughness, green.AnisotropicSpecStrength, 1f, 0.15f);
        Vector3 specDry = GrassLightingEvaluator.EvaluateAnisotropicSpecular(baseCol, normal, tangent, viewDir, lightDir, Vector3.one, 1f, 1f, 0f, 0f, dry.Roughness, dry.AnisotropicSpecStrength, 1f, 0.15f);
        Assert.Greater(specGreen.magnitude, specDry.magnitude * 2f, "Folha verde cerosa deve produzir brilho anisotrópico bem superior à folha seca fosca.");

        // Robustez matemática em contraluz exato (L == -V -> H = 0): nunca deve produzir NaN/Infinity e deve atenuar para 0
        Vector3 exactBacklitSpec = GrassLightingEvaluator.EvaluateAnisotropicSpecular(baseCol, normal, tangent, -Vector3.forward, Vector3.forward, Vector3.one, 1f, 1f, 0f, 0f, green.Roughness, green.AnisotropicSpecStrength, 1f, 0.15f);
        Assert.IsFalse(float.IsNaN(exactBacklitSpec.x) || float.IsInfinity(exactBacklitSpec.x), "Vetor H nulo em contraluz exato não pode gerar NaN/Infinity.");
        Assert.AreEqual(0f, exactBacklitSpec.magnitude, 1e-5f, "Quando L == -V, especular anisotrópico deve atenuar suavemente para 0.");

        // Valida sincronização de _GrassLightingParams no GrassGenerationController sem erro
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetEnhancedLightingEnabled(true);
            Assert.IsTrue(ctrl.EnableEnhancedLighting);
            ctrl.SetEnhancedLightingEnabled(false);
            Assert.IsFalse(ctrl.EnableEnhancedLighting);
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }

    [Test]
    public void Sprint15_MaturityDistribution_DeterministicFromSeedAndRoot_RespectsConfiguredProportions()
    {
        var app = GrassSpeciesAppearance.CreateDefault(GrassAppearancePreset.GreenMeadow);
        app.YoungProportion = 0.25f;
        app.AdultProportion = 0.45f;
        app.MatureProportion = 0.20f;
        app.DryProportion = 0.10f;
        Vector4 cdf = app.GetNormalizedMaturityThresholds();
        Assert.AreEqual(0.25f, cdf.x, 1e-4f);
        Assert.AreEqual(0.70f, cdf.y, 1e-4f);
        Assert.AreEqual(0.90f, cdf.z, 1e-4f);
        Assert.AreEqual(1.00f, cdf.w, 1e-4f);

        // 1. Determinismo absoluto: mesma seed + mesma identidade (clumpRandom01, bladeRandom01) -> sempre mesmo estágio
        for (int i = 0; i < 200; i++)
        {
            float cr = (i * 0.6180339f) % 1f;
            float br = (i * 0.3819660f) % 1f;
            var s1 = GrassMaturityEvaluator.EvaluateStage(1337, cr, br, cdf);
            var s2 = GrassMaturityEvaluator.EvaluateStage(1337, cr, br, cdf);
            Assert.AreEqual(s1, s2, "Estágio de maturidade deve ser 100% determinístico para a mesma seed e raiz.");
        }

        // 2. Distribuição estatística sobre 4.000 folhas converge para as proporções configuradas (±3%)
        int[] counts = new int[4];
        const int total = 4000;
        for (int i = 0; i < total; i++)
        {
            float cr = ((i * 73856093u) & 0xFFFFu) / 65535f;
            float br = ((i * 19349663u) & 0xFFFFu) / 65535f;
            var st = GrassMaturityEvaluator.EvaluateStage(2027, cr, br, cdf);
            counts[(int)st]++;
        }
        Assert.AreEqual(0.25, counts[0] / (double)total, 0.03, "Proporção de folhas jovens deve convergir para 25%.");
        Assert.AreEqual(0.45, counts[1] / (double)total, 0.03, "Proporção de folhas adultas deve convergir para 45%.");
        Assert.AreEqual(0.20, counts[2] / (double)total, 0.03, "Proporção de folhas maduras deve convergir para 20%.");
        Assert.AreEqual(0.10, counts[3] / (double)total, 0.03, "Proporção de folhas secas deve convergir para 10%.");
    }

    [Test]
    public void Sprint15_MaturityProfilesAndBladeShape_FixedRoot_VFoldAndLongitudinalWidth()
    {
        var young = GrassMaturityEvaluator.EvaluateProfile(GrassMaturityStage.Young);
        var adult = GrassMaturityEvaluator.EvaluateProfile(GrassMaturityStage.Adult);
        var mature = GrassMaturityEvaluator.EvaluateProfile(GrassMaturityStage.Mature);
        var dry = GrassMaturityEvaluator.EvaluateProfile(GrassMaturityStage.Dry);

        // Relação coerente entre maturidade e altura, largura, curvatura, peso da ponta, rigidez e óptica
        Assert.Less(young.HeightScale, adult.HeightScale);
        Assert.Greater(mature.HeightScale, adult.HeightScale);
        Assert.Less(young.CurvatureScale, adult.CurvatureScale);
        Assert.Less(adult.CurvatureScale, mature.CurvatureScale);
        Assert.Less(mature.CurvatureScale, dry.CurvatureScale);
        Assert.Less(young.TipWeightScale, mature.TipWeightScale);
        Assert.Greater(young.StiffnessDelta, dry.StiffnessDelta);
        Assert.Greater(young.TranslucencyScale, dry.TranslucencyScale);
        Assert.Less(young.RoughnessDelta, dry.RoughnessDelta);

        // Dobra transversal em V: estritamente 0 na raiz (h=0) e na ponta (h=1), positiva nas bordas intermediárias
        Assert.AreEqual(0f, GrassMaturityEvaluator.EvaluateVFoldDisplacement(-1f, 0f, 0.08f, 1f), 1e-6f, "Raiz deve permanecer estritamente fixa (V-fold = 0 em h=0).");
        Assert.AreEqual(0f, GrassMaturityEvaluator.EvaluateVFoldDisplacement(1f, 1f, 0.08f, 1f), 1e-5f, "Ponta deve fechar suavemente (V-fold = 0 em h=1).");
        Assert.AreEqual(0f, GrassMaturityEvaluator.EvaluateVFoldDisplacement(0f, 0.5f, 0.08f, 1f), 1e-6f, "Nervura central (across=0) não desloca.");
        Assert.Greater(GrassMaturityEvaluator.EvaluateVFoldDisplacement(1f, 0.5f, 0.08f, 1f), 0.005f, "Bordas intermediárias devem apresentar dobra em V positiva.");

        // Variação longitudinal de largura: raiz fixa em 1.0, leve alargamento em h=0.35 e afinamento na ponta
        Assert.AreEqual(1f, GrassMaturityEvaluator.EvaluateLongitudinalWidthFactor(0f, 1f), 1e-5f, "Raiz (h=0) deve preservar largura nominal.");
        Assert.Greater(GrassMaturityEvaluator.EvaluateLongitudinalWidthFactor(0.35f, 1f), 1.05f, "Região média-baixa deve apresentar leve alargamento orgânico.");
        Assert.Less(GrassMaturityEvaluator.EvaluateLongitudinalWidthFactor(1f, 1f), 0.85f, "Ponta deve afinar suavemente.");
    }

    [Test]
    public void Sprint15_ControllerSync_MaturityAndBladeShape_InvarianceAcrossReloadAndLod()
    {
        CreateTestTerrain(Vector3.zero, new Vector3(64f, 8f, 64f), out var terrainGo, out var terrain, out var td, out var l0, out var l1);
        try
        {
            GrassGenerationController ctrl = terrainGo.AddComponent<GrassGenerationController>();
            ctrl.InjectDefaultTestData();
            ctrl.SetMaturityAndBladeShapeEnabled(true);
            Assert.IsTrue(ctrl.EnableMaturityAndBladeShape);
            ctrl.SetMaturityAndBladeShapeEnabled(false);
            Assert.IsFalse(ctrl.EnableMaturityAndBladeShape);

            // Verifica invariância de identidade de maturidade para os mesmos tufos em dois LODs / após recarga
            var proc = new TerrainDataProcessor();
            Assert.IsTrue(proc.TryInitialize(terrain));
            var layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            var species = new List<BladeType> { new BladeType("MatSp", new Vector2(0.06f, 0.7f), 5f, null) };
            var settings = new GrassDistributionSettings
            {
                ChunkSize = 32, GrassDensity = 2, TargetBladesPerSquareMeter = 6f,
                DistributionMode = GrassDistributionMode.Clumps, DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters, MinimumAcceptableNoise = 0f, Seed = 4242
            };
            var samplerA = new GrassDistributionSampler(proc, layers, species, settings);
            var samplerB = new GrassDistributionSampler(proc, layers, species, settings);
            var listA = new List<GrassBladeSample>();
            var listB = new List<GrassBladeSample>();
            samplerA.SampleChunkProgressive(0, 0, 32, 0f, 1f, listA, out _, out _);
            samplerB.SampleChunkProgressive(0, 0, 32, 0f, 0.5f, listB, out _, out _); // subconjunto LOD 50%
            Assert.Greater(listB.Count, 50);
            var mapA = new Dictionary<(int cx, int cz, int att), GrassBladeSample>(listA.Count);
            for (int i = 0; i < listA.Count; i++)
                mapA[(listA[i].SourceCellX, listA[i].SourceCellZ, listA[i].SourceAttemptIndex)] = listA[i];

            Vector4 cdf = species[0].Appearance.GetNormalizedMaturityThresholds();
            for (int i = 0; i < listB.Count; i++)
            {
                var key = (listB[i].SourceCellX, listB[i].SourceCellZ, listB[i].SourceAttemptIndex);
                Assert.IsTrue(mapA.TryGetValue(key, out GrassBladeSample sampleA), $"Raiz {key} do LOD 50% deve existir no LOD 100%.");
                var stA = GrassMaturityEvaluator.EvaluateStage(4242, sampleA.BladeRandom01, 0.37f, cdf);
                var stB = GrassMaturityEvaluator.EvaluateStage(4242, listB[i].BladeRandom01, 0.37f, cdf);
                Assert.AreEqual(stA, stB, "Mesma raiz deve manter exatamente a mesma maturidade entre LOD 100% e LOD 50% (subconjunto aninhado).");
            }
        }
        finally
        {
            CleanupTestTerrain(terrainGo, td, l0, l1);
        }
    }
}
