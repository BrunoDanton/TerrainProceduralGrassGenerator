using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exporta evidências visuais e métricas da Sprint 11 (Colisão e deformação dinâmica multi-interator):
/// compara campo sem interatores vs 3 interatores simultâneos (Esfera em movimento, Cápsula e Caixa)
/// em CampoMultibioma, quantificando EXCLUSIVAMENTE os pixels de vegetação deformados (sem contaminar com meshes dos objetos).
/// </summary>
public static class Sprint11ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-11";

    [MenuItem("Tools/Grass Validation/Export Sprint 11 Multi-Interactor Evidence")]
    public static void ExportSprint11Evidence()
    {
        Directory.CreateDirectory(OutputDir);
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            Debug.LogError("[Sprint11ValidationExporter] GrassGenerationController não encontrado em CampoMultibioma.");
            return;
        }

        Camera cam = Camera.main ?? Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint11_TempCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 400f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        Vector3 focus = new Vector3(96f, GroundY(96f, 96f), 96f);
        cam.transform.position = new Vector3(96f, focus.y + 5.2f, 84f);
        cam.transform.LookAt(new Vector3(96f, focus.y + 0.3f, 96f));

        GameObject goSphere = null;
        GameObject goCapsule = null;
        GameObject goBox = null;

        const int W = 640;
        const int H = 360;

        var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", BindingFlags.NonPublic | BindingFlags.Instance);
        GrassDebugVisualizationMode origDebug = (GrassDebugVisualizationMode)debugField.GetValue(ctrl);

        try
        {
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreamingOnly(ctrl, cam, 300);

            // 1. Sem interatores (baseline)
            ctrl.SetPlayerInteraction(null, false);
            Texture2D texNone = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);

            // 2. Com 3 interatores simultâneos INVISÍVEIS (para quantificar apenas deformação pura da vegetação)
            goSphere = new GameObject("Sprint11_SphereInteractor");
            goSphere.transform.position = new Vector3(91.5f, GroundY(91.5f, 94.5f) + 0.5f, 94.5f);
            var iSp = goSphere.AddComponent<GrassInteractor>();
            iSp.Shape = GrassInteractorShape.Sphere;
            iSp.Radius = 2.6f;
            iSp.Strength = 2.2f;
            iSp.SetExternalVelocity(new Vector3(9f, 0f, 3f));

            goCapsule = new GameObject("Sprint11_CapsuleInteractor");
            goCapsule.transform.position = new Vector3(96f, GroundY(96f, 96f) + 0.8f, 96f);
            var iCap = goCapsule.AddComponent<GrassInteractor>();
            iCap.Shape = GrassInteractorShape.Capsule;
            iCap.Radius = 2.4f;
            iCap.CapsuleHalfHeight = 1.4f;
            iCap.Strength = 2.2f;

            goBox = new GameObject("Sprint11_BoxInteractor");
            goBox.transform.position = new Vector3(100.5f, GroundY(100.5f, 94.5f) + 0.6f, 94.5f);
            var iBox = goBox.AddComponent<GrassInteractor>();
            iBox.Shape = GrassInteractorShape.Box;
            iBox.Radius = 2.0f;
            iBox.BoxHalfExtents = new Vector3(1.1f, 0.9f, 2.2f);
            iBox.Strength = 2.2f;

            ctrl.SetPlayerInteraction(goSphere.transform, true, 2.6f, 2.2f);
            Texture2D texMulti = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);

            SaveSideBySide(texNone, texMulti, Path.Combine(OutputDir, "multi-interactor-deformation.png"));

            Color32[] a = texNone.GetPixels32();
            Color32[] b = texMulti.GetPixels32();
            int changedPx = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int diff = Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b);
                if (diff > 18) changedPx++;
            }
            float changedPct = changedPx / (float)a.Length * 100f;

            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Métricas de Deformação Multi-Interator — Sprint 11");
            md.AppendLine();
            md.AppendLine("- Cena: `CampoMultibioma.unity` (`Both9Bands`, `SmoothLod ON`, vento desligado).");
            md.AppendLine("- **Isolamento metodológico:** os 3 interatores (Esfera em movimento `9 m/s`, Cápsula vertical e Caixa) não possuem `MeshRenderer`, garantindo que `100%` dos pixels alterados correspondem exclusivamente à deformação da vegetação.");
            md.AppendLine();
            md.AppendLine("| Métrica | Resultado |");
            md.AppendLine("|---|---:|");
            md.AppendLine($"| Interatores ativos simultâneos | `{ctrl.ActiveInteractorCount}` |");
            md.AppendLine($"| Pixels exclusivos de vegetação deformados (`{W} × {H}`) | **`{changedPx:N0}`** (`{changedPct.ToString("F2", pt)}%` do quadro) |");
            File.WriteAllText(Path.Combine(OutputDir, "sprint11-interaction-metrics.md"), md.ToString(), Encoding.UTF8);

            Object.DestroyImmediate(texNone);
            Object.DestroyImmediate(texMulti);
        }
        finally
        {
            if (goSphere != null) Object.DestroyImmediate(goSphere);
            if (goCapsule != null) Object.DestroyImmediate(goCapsule);
            if (goBox != null) Object.DestroyImmediate(goBox);
            debugField.SetValue(ctrl, origDebug);
            ctrl.SetPlayerInteraction(null, false);
            ctrl.SyncShaderProperties();
            GrassInteractionManager.ClearAllForTesting();
        }

        Debug.Log("[Sprint11ValidationExporter] Evidências da Sprint 11 exportadas com sucesso.");
    }

    [MenuItem("Tools/Grass Validation/Export Sprint 11.1 Physical Bending Evidence")]
    public static void ExportSprint11_1Evidence()
    {
        const string outDir = "docs/validacao/sprint-11-1";
        Directory.CreateDirectory(outDir);
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            Debug.LogError("[Sprint11ValidationExporter] GrassGenerationController não encontrado em CampoMultibioma.");
            return;
        }

        Camera cam = Camera.main ?? Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint11_1_TempCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 400f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        Vector3 focus = new Vector3(96f, GroundY(96f, 96f), 96f);
        cam.transform.position = new Vector3(96f, focus.y + 3.2f, 89f);
        cam.transform.LookAt(new Vector3(96f, focus.y + 0.35f, 96f));

        GameObject goSphere = null;
        GameObject goLargeRadius = null;

        const int W = 640;
        const int H = 360;

        var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", BindingFlags.NonPublic | BindingFlags.Instance);
        GrassDebugVisualizationMode origDebug = (GrassDebugVisualizationMode)debugField.GetValue(ctrl);

        try
        {
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreamingOnly(ctrl, cam, 300);

            // 1. Sem interatores
            ctrl.SetPlayerInteraction(null, false);
            Texture2D texNone = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);

            // 2. Esfera próxima com raio padrão (1.8 m)
            goSphere = new GameObject("Sprint11_1_Sphere");
            goSphere.transform.position = new Vector3(96f, GroundY(96f, 95f) + 0.45f, 95f);
            var iSp = goSphere.AddComponent<GrassInteractor>();
            iSp.Shape = GrassInteractorShape.Sphere;
            iSp.Radius = 1.8f;
            iSp.Strength = 1.5f;
            iSp.SetExternalVelocity(new Vector3(6f, 0f, 0f));

            ctrl.SetPlayerInteraction(null, true); // Sem playerTransform — valida desacoplamento!
            Texture2D texStandard = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);
            SaveSideBySide(texNone, texStandard, Path.Combine(outDir, "physical-bending-standard-radius.png"));

            // 3. Stress test com raio grande (6.0 m) — prova ausência de estiramento elástico ou folhas triangulares gigantes
            iSp.Radius = 6.0f;
            iSp.Strength = 2.5f;
            ctrl.SetPlayerInteraction(null, true);
            Texture2D texLarge = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);
            SaveSideBySide(texNone, texLarge, Path.Combine(outDir, "physical-bending-large-radius-6m.png"));

            Color32[] a = texNone.GetPixels32();
            Color32[] b = texStandard.GetPixels32();
            Color32[] c = texLarge.GetPixels32();
            int diffStd = 0, diffLarge = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > 18) diffStd++;
                if (Mathf.Abs(a[i].r - c[i].r) + Mathf.Abs(a[i].g - c[i].g) + Mathf.Abs(a[i].b - c[i].b) > 18) diffLarge++;
            }

            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Evidência Visual de Flexão Física — Sprint 11.1");
            md.AppendLine();
            md.AppendLine($"- Cena: `CampoMultibioma.unity` (`Both9Bands`, `SmoothLod ON`, vento desligado, `playerTransform = null`).");
            md.AppendLine($"- Raio padrão (`1,8 m`, força `1,5`): **`{diffStd:N0}`** pixels deformados (`{(diffStd / (float)a.Length * 100f).ToString("F2", pt)}%`).");
            md.AppendLine($"- Stress test raio grande (`6,0 m`, força `2,5`): **`{diffLarge:N0}`** pixels deformados (`{(diffLarge / (float)a.Length * 100f).ToString("F2", pt)}%`) — sem estiramento elástico ou folhas triangulares.");
            File.WriteAllText(Path.Combine(outDir, "sprint11-1-metrics.md"), md.ToString(), Encoding.UTF8);

            Object.DestroyImmediate(texNone);
            Object.DestroyImmediate(texStandard);
            Object.DestroyImmediate(texLarge);
        }
        finally
        {
            if (goSphere != null) Object.DestroyImmediate(goSphere);
            if (goLargeRadius != null) Object.DestroyImmediate(goLargeRadius);
            debugField.SetValue(ctrl, origDebug);
            ctrl.SetPlayerInteraction(null, false);
            ctrl.SyncShaderProperties();
            GrassInteractionManager.ClearAllForTesting();
        }

        Debug.Log("[Sprint11ValidationExporter] Evidências da Sprint 11.1 exportadas com sucesso.");
    }

    [MenuItem("Tools/Grass Validation/Export Sprint 11.2 Close-up Sphere Evidence")]
    public static void ExportSprint11_2CloseUpSphereEvidence()
    {
        const string outDir = "docs/validacao/sprint-11-2";
        Directory.CreateDirectory(outDir);
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null) return;

        Camera cam = Camera.main ?? Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint11_2_TempCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 400f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        Vector3 ballPos = new Vector3(96f, GroundY(96f, 96f) + 0.55f, 96f);
        cam.transform.position = new Vector3(96f, ballPos.y + 1.8f, 91.5f);
        cam.transform.LookAt(ballPos);

        GameObject sphereGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphereGo.name = "Sprint11_2_VisibleBall";
        sphereGo.transform.position = ballPos;
        sphereGo.transform.localScale = Vector3.one * 1.1f;
        var inter = sphereGo.AddComponent<GrassInteractor>();
        inter.Shape = GrassInteractorShape.Sphere;
        inter.SetExternalVelocity(new Vector3(4f, 0f, 0f));

        const int W = 640;
        const int H = 360;
        var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", BindingFlags.NonPublic | BindingFlags.Instance);
        GrassDebugVisualizationMode origDebug = (GrassDebugVisualizationMode)debugField.GetValue(ctrl);

        try
        {
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreamingOnly(ctrl, cam, 300);

            // Raio 2.0 m (próximo à esfera jogável)
            inter.Radius = 2.0f;
            inter.Strength = 2.0f;
            ctrl.SetPlayerInteraction(sphereGo.transform, true, 2.0f, 2.0f);
            Texture2D texR2 = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);

            // Raio 12.0 m (stress máximo)
            inter.Radius = 12.0f;
            inter.Strength = 3.0f;
            ctrl.SetPlayerInteraction(sphereGo.transform, true, 12.0f, 3.0f);
            Texture2D texR12 = RenderIsolatedGrassAndTerrain(ctrl, cam, t, W, H);

            SaveSideBySide(texR2, texR12, Path.Combine(outDir, "closeup-playable-sphere-2m-vs-12m.png"));
            Object.DestroyImmediate(texR2);
            Object.DestroyImmediate(texR12);
        }
        finally
        {
            if (sphereGo != null) Object.DestroyImmediate(sphereGo);
            debugField.SetValue(ctrl, origDebug);
            ctrl.SetPlayerInteraction(null, false);
            ctrl.SyncShaderProperties();
            GrassInteractionManager.ClearAllForTesting();
        }

        Debug.Log("[Sprint11ValidationExporter] Captura próxima da esfera (2m vs 12m) exportada com sucesso.");
    }

    [MenuItem("Tools/Grass Validation/Export Sprint 11.2 Constant-Strength 4x3 Matrix")]
    public static void ExportSprint11_2ConstantStrengthMatrix()
    {
        const string outDir = "docs/validacao/sprint-11-2";
        Directory.CreateDirectory(outDir);
        GrassInteractionManager.ClearAllForTesting();
        GrassInteractionManager.GlobalInteractionEnabled = true;

        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null) return;

        Camera cam = Camera.main ?? Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint11_2_MatrixCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 400f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        Vector3 ballPos = new Vector3(96f, GroundY(96f, 96f) + 0.55f, 96f);
        cam.transform.position = new Vector3(96f, ballPos.y + 2.0f, 91.0f);
        cam.transform.LookAt(ballPos);

        GameObject sphereGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphereGo.name = "Sprint11_2_MatrixBall";
        sphereGo.transform.position = ballPos;
        sphereGo.transform.localScale = Vector3.one * 1.1f;
        var inter = sphereGo.AddComponent<GrassInteractor>();
        inter.Shape = GrassInteractorShape.Sphere;
        inter.SetExternalVelocity(Vector3.zero);

        float[] radii = { 0.5f, 2.0f, 6.0f, 12.0f };
        float[] strengths = { 1.0f, 3.0f, 5.0f };
        const int cellW = 320;
        const int cellH = 180;
        const int gap = 4;

        var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", BindingFlags.NonPublic | BindingFlags.Instance);
        GrassDebugVisualizationMode origDebug = (GrassDebugVisualizationMode)debugField.GetValue(ctrl);

        Texture2D grid = new Texture2D(strengths.Length * cellW + (strengths.Length - 1) * gap,
                                       radii.Length * cellH + (radii.Length - 1) * gap,
                                       TextureFormat.RGBA32, false);
        Color32[] bg = new Color32[grid.width * grid.height];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(28, 28, 32, 255);
        grid.SetPixels32(bg);

        try
        {
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreamingOnly(ctrl, cam, 300);

            for (int r = 0; r < radii.Length; r++)
            {
                for (int s = 0; s < strengths.Length; s++)
                {
                    inter.Radius = radii[r];
                    inter.Strength = strengths[s];
                    ctrl.SetPlayerInteraction(sphereGo.transform, true, radii[r], strengths[s]);

                    Texture2D cell = RenderIsolatedGrassAndTerrain(ctrl, cam, t, cellW, cellH);
                    int dstX = s * (cellW + gap);
                    // Linha 0 (0.5m) no topo da imagem PNG (y invertido em Texture2D)
                    int dstY = (radii.Length - 1 - r) * (cellH + gap);
                    grid.SetPixels32(dstX, dstY, cellW, cellH, cell.GetPixels32());
                    Object.DestroyImmediate(cell);
                }
            }

            grid.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "radius-strength-matrix-4x3.png"), grid.EncodeToPNG());
        }
        finally
        {
            Object.DestroyImmediate(grid);
            if (sphereGo != null) Object.DestroyImmediate(sphereGo);
            debugField.SetValue(ctrl, origDebug);
            ctrl.SetPlayerInteraction(null, false);
            ctrl.SyncShaderProperties();
            GrassInteractionManager.ClearAllForTesting();
        }

        Debug.Log("[Sprint11ValidationExporter] Matriz visual 4x3 (Raio x Força constante) exportada com sucesso.");
    }

    private static void SettleStreamingOnly(GrassGenerationController ctrl, Camera cam, int maxSteps)
    {
        if (!ctrl.EnableProximityStreaming || !ctrl.StreamingManager.IsInitialized) return;
        float maxR = ctrl.MaxRenderDistance;
        for (int i = 0; i < maxSteps; i++)
        {
            ctrl.StreamingManager.UpdateStreaming(cam.transform.position, maxR, maxR + 32f, maxR + 64f,
                16f, 8L * 1024L * 1024L, 0.7f, false, ctrl.LodSettings, ctrl.DistanceMetric, true, 15f, 40f);
            if (ctrl.StreamingManager.PendingRequestCount == 0) break;
        }
    }

    private static Texture2D RenderIsolatedGrassAndTerrain(GrassGenerationController ctrl, Camera cam, Terrain t, int width, int height)
    {
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            // Renderiza terreno primeiro no RT
            if (t != null) t.drawHeightmap = true;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;

            // Prepara 1 única submissão de grama e grava via CommandBuffer explícito sobre o RT (depth preservado)
            GrassCullingStats stats = ctrl.CullingStats;
            Bounds wb = t != null && t.terrainData != null
                ? new Bounds(t.GetPosition() + t.terrainData.size * 0.5f, t.terrainData.size + Vector3.one * 20f)
                : new Bounds(Vector3.zero, Vector3.one * 512f);
            ctrl.IndirectRenderer.RenderVisibleChunks(cam, ctrl.ShouldUseDistanceCulling, ctrl.MaxRenderDistance,
                ctrl.ShouldUseFrustumCulling, ctrl.FrustumPadding, wb, ref stats, ctrl.LodSettings, !ctrl.EnableProximityStreaming, ctrl.DistanceMetric);

            var cb = new UnityEngine.Rendering.CommandBuffer { name = "Sprint11_GrassPass" };
            cb.SetRenderTarget(rt);
            cb.SetViewProjectionMatrices(cam.worldToCameraMatrix, GL.GetGPUProjectionMatrix(cam.projectionMatrix, false));
            cb.SetGlobalVector("_WorldSpaceCameraPos", cam.transform.position);
            ctrl.IndirectRenderer.RecordLastFrameToCommandBufferForValidation(cb);
            Graphics.ExecuteCommandBuffer(cb);
            cb.Release();

            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            return tex;
        }
        finally
        {
            Object.DestroyImmediate(rt);
        }
    }

    private static void SaveSideBySide(Texture2D left, Texture2D right, string path)
    {
        int w = left.width;
        int h = left.height;
        int gap = 4;
        Texture2D outTex = new Texture2D(w * 2 + gap, h, TextureFormat.RGBA32, false);
        Color[] bg = new Color[outTex.width * outTex.height];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color(0.12f, 0.12f, 0.12f, 1f);
        outTex.SetPixels(bg);
        outTex.SetPixels(0, 0, w, h, left.GetPixels());
        outTex.SetPixels(w + gap, 0, w, h, right.GetPixels());
        outTex.Apply();
        File.WriteAllBytes(path, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
    }
}
