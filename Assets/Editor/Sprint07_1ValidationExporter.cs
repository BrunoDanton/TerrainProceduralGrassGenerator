using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exporta evidências visuais e métricas da Sprint 07.1 (LOD contínuo e transição individual por raiz):
/// - Comparação em câmera elevada: LOD discreto (Smooth OFF) vs LOD contínuo por raiz (Smooth ON)
/// - Diagnóstico visual: DebugMode.LodBand (chunks) vs DebugMode.LodTransitionHeatmap (por raiz)
/// - Comparação de três enquadramentos de câmera (baixa/lenta, intermediária/rápida e elevada)
/// </summary>
public static class Sprint07_1ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-07-1";

    [MenuItem("Tools/Grass Validation/Export Sprint 07.1 Smooth LOD Visuals")]
    public static void ExportSprint07_1Visuals()
    {
        Directory.CreateDirectory(OutputDir);

        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            Debug.LogError("[Sprint07_1ValidationExporter] GrassGenerationController não encontrado em CampoMultibioma.");
            return;
        }

        Camera cam = Camera.main ?? Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint07_1_TempCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 600f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        // Enquadramento elevado para evidenciar fronteiras de chunks vs transição orgânica por raiz
        Vector3 elevatedPos = new Vector3(58f, GroundY(58f, 44f) + 28f, 44f);
        Vector3 elevatedLook = new Vector3(165f, GroundY(165f, 150f) + 2f, 150f);

        Vector3 lowPos = new Vector3(92f, GroundY(92f, 80f) + 1.8f, 80f);
        Vector3 lowLook = new Vector3(148f, GroundY(148f, 138f) + 1.2f, 138f);

        Vector3 midPos = new Vector3(72f, GroundY(72f, 54f) + 8.5f, 54f);
        Vector3 midLook = new Vector3(162f, GroundY(162f, 140f) + 2f, 140f);

        const int panelW = 640;
        const int panelH = 360;

        var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", BindingFlags.NonPublic | BindingFlags.Instance);
        GrassDebugVisualizationMode origDebug = (GrassDebugVisualizationMode)debugField.GetValue(ctrl);

        try
        {
            // 1. Câmera elevada: Smooth OFF (discreto) vs Smooth ON (contínuo por raiz)
            cam.transform.position = elevatedPos;
            cam.transform.LookAt(elevatedLook);
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.None);

            ctrl.LodSettings.SmoothLod.Enabled = false;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreaming(ctrl, cam, 400);
            Texture2D texDiscrete = RenderCamera(cam, panelW, panelH);
            long trisOff = ctrl.LastGenerationMetrics.EstimatedDrawnTriangles;
            int dcOff = ctrl.IndirectRenderer != null ? ctrl.IndirectRenderer.LastDrawCallCount : 0;
            float memOff = ctrl.LastGenerationMetrics.TotalOwnGeometryAndBuffersMiB;

            // Diagnóstico de faixas por chunk (LodBand)
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.LodBand);
            ctrl.SyncShaderProperties();
            Texture2D texLodBands = RenderCamera(cam, panelW, panelH);

            // Smooth ON (contínuo por raiz)
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.None);
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreaming(ctrl, cam, 400);
            Texture2D texSmooth = RenderCamera(cam, panelW, panelH);
            long trisOn = ctrl.LastGenerationMetrics.EstimatedDrawnTriangles;
            int dcOn = ctrl.IndirectRenderer != null ? ctrl.IndirectRenderer.LastDrawCallCount : 0;
            float memOn = ctrl.LastGenerationMetrics.TotalOwnGeometryAndBuffersMiB;

            // Diagnóstico de calor de transição por raiz (LodTransitionHeatmap)
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.LodTransitionHeatmap);
            ctrl.SyncShaderProperties();
            Texture2D texHeatmap = RenderCamera(cam, panelW, panelH);

            // 2. Três modos de câmera com Smooth ON (baixa/lenta, intermediária/rápida e elevada)
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.None);
            ctrl.SyncShaderProperties();

            cam.transform.position = lowPos;
            cam.transform.LookAt(lowLook);
            SettleStreaming(ctrl, cam, 120);
            Texture2D texLow = RenderCamera(cam, panelW, panelH);

            cam.transform.position = midPos;
            cam.transform.LookAt(midLook);
            SettleStreaming(ctrl, cam, 120);
            Texture2D texMid = RenderCamera(cam, panelW, panelH);

            // Salva comparativos lado a lado
            SaveSideBySide(texDiscrete, texSmooth, Path.Combine(OutputDir, "smooth-lod-vs-discrete-elevated.png"));
            SaveSideBySide(texLodBands, texHeatmap, Path.Combine(OutputDir, "smooth-lod-heatmap-elevated.png"));
            SaveThreePanel(texLow, texMid, texSmooth, Path.Combine(OutputDir, "smooth-lod-camera-modes.png"));

            StringBuilder md = new StringBuilder();
            md.AppendLine("# Métricas Visuais — Sprint 07.1 (Smooth LOD por Raiz)");
            md.AppendLine();
            md.AppendLine("- Cena: `CampoMultibioma.unity` (`256 × 256 m`, 4 espécies, `Both9Bands`, alcance `205 m`).");
            md.AppendLine("- Câmera elevada em `(58, 34, 44)` olhando para `(165, 8, 150)`.");
            md.AppendLine();
            md.AppendLine("| Modo | Triângulos desenhados | Draw Calls | Memória própria (MiB) |");
            md.AppendLine("|---|---:|---:|---:|");
            md.AppendLine($"| `Both9Bands` — Smooth LOD OFF (discreto) | `{trisOff:N0}` | {dcOff} | `{memOff:F2}` |");
            md.AppendLine($"| `Both9Bands` — Smooth LOD ON (por raiz) | `{trisOn:N0}` | {dcOn} | `{memOn:F2}` |");
            File.WriteAllText(Path.Combine(OutputDir, "smooth-lod-visual-metrics.md"), md.ToString(), Encoding.UTF8);

            Object.DestroyImmediate(texDiscrete);
            Object.DestroyImmediate(texLodBands);
            Object.DestroyImmediate(texSmooth);
            Object.DestroyImmediate(texHeatmap);
            Object.DestroyImmediate(texLow);
            Object.DestroyImmediate(texMid);
        }
        finally
        {
            debugField.SetValue(ctrl, origDebug);
            ctrl.SyncShaderProperties();
        }

        Debug.Log("[Sprint07_1ValidationExporter] Capturas e métricas da Sprint 07.1 exportadas com sucesso.");
    }

    private static void SettleStreaming(GrassGenerationController ctrl, Camera cam, int maxSteps)
    {
        MethodInfo updateMethod = typeof(GrassGenerationController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
        for (int i = 0; i < maxSteps; i++)
        {
            updateMethod?.Invoke(ctrl, null);
            if (ctrl.CullingStats.PendingLoadChunks == 0)
                break;
        }
        updateMethod?.Invoke(ctrl, null);
    }

    private static Texture2D RenderCamera(Camera cam, int width, int height)
    {
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        return tex;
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

    private static void SaveThreePanel(Texture2D p1, Texture2D p2, Texture2D p3, string path)
    {
        int w = p1.width;
        int h = p1.height;
        int gap = 4;
        Texture2D outTex = new Texture2D(w * 3 + gap * 2, h, TextureFormat.RGBA32, false);
        Color[] bg = new Color[outTex.width * outTex.height];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color(0.12f, 0.12f, 0.12f, 1f);
        outTex.SetPixels(bg);
        outTex.SetPixels(0, 0, w, h, p1.GetPixels());
        outTex.SetPixels(w + gap, 0, w, h, p2.GetPixels());
        outTex.SetPixels((w + gap) * 2, 0, w, h, p3.GetPixels());
        outTex.Apply();
        File.WriteAllBytes(path, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
    }
}
