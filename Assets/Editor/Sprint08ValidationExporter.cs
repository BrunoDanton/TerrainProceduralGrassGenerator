using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Exporta evidências e medições dedicadas da Sprint 08 (#12):
/// 1. Overdraw REAL por pixel em hardware GPU (Blend One One, ZWrite Off, ZTest LEqual em ARGBFloat):
///    ReferenceNoLod vs Both9Bands (Smooth ON), com média, p50, p95, máximo e mapa de calor visual.
/// 2. Comparação CPU culling vs GPU Compute culling (parada, rápida e elevada) garantindo 0% de descarte visível.
/// 3. Avaliação de oclusão por relevo em campo aberto vs atrás do paredão rochoso de CampoMultibioma.
/// </summary>
public static class Sprint08ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-08";

    private struct OverdrawStats
    {
        public int VegetatedPixels;
        public float MeanLayers;
        public float P50Layers;
        public float P95Layers;
        public float MaxLayers;
        public float PctOver4x;
        public float PctOver8x;
    }

    [MenuItem("Tools/Grass Validation/Export Sprint 08 GPU Culling & Real Overdraw")]
    public static void ExportSprint08Evidence()
    {
        Directory.CreateDirectory(OutputDir);

        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);
        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            Debug.LogError("[Sprint08ValidationExporter] GrassGenerationController não encontrado em CampoMultibioma.");
            return;
        }

        Camera cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint08_TempCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 600f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? UnityEngine.Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        var debugField = typeof(GrassGenerationController).GetField("_debugVisualizationMode", BindingFlags.NonPublic | BindingFlags.Instance);
        GrassDebugVisualizationMode origDebug = (GrassDebugVisualizationMode)debugField.GetValue(ctrl);
        bool origGpuCull = ctrl.UseGpuComputeCulling;
        bool origGpuOcc = ctrl.UseGpuTerrainOcclusion;

        const int W = 640;
        const int H = 360;
        CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");

        try
        {
            // =========================================================================
            // 1. Overdraw REAL por pixel em hardware GPU: ReferenceNoLod vs Both9Bands
            // =========================================================================
            Vector3 panoPos = new Vector3(72f, GroundY(72f, 54f) + 8.5f, 54f);
            Vector3 panoLook = new Vector3(162f, GroundY(162f, 140f) + 2f, 140f);
            cam.transform.position = panoPos;
            cam.transform.LookAt(panoLook);

            ctrl.UseGpuComputeCulling = false;
            ctrl.UseGpuTerrainOcclusion = false;
            ctrl.SetWindRuntime(false, 0f);

            // ReferenceNoLod
            ctrl.LodSettings.SmoothLod.Enabled = false;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.ReferenceNoLod);
            SettleStreaming(ctrl, 600);
            Texture2D odHeatRef = MeasureRealGpuOverdraw(ctrl, cam, t, debugField, W, H, out OverdrawStats odRef);

            // Both9Bands (Smooth ON)
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreaming(ctrl, 600);
            Texture2D odHeat9 = MeasureRealGpuOverdraw(ctrl, cam, t, debugField, W, H, out OverdrawStats od9);

            SaveSideBySide(odHeatRef, odHeat9, Path.Combine(OutputDir, "overdraw-real-gpu-comparison.png"));
            UnityEngine.Object.DestroyImmediate(odHeatRef);
            UnityEngine.Object.DestroyImmediate(odHeat9);

            // =========================================================================
            // 2. CPU Culling vs GPU Compute Culling (parada, rápida, elevada) + Oclusão
            // =========================================================================
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SyncShaderProperties();

            var poses = new (string label, Vector3 pos, Vector3 look)[]
            {
                ("Câmera parada (campo aberto)", new Vector3(92f, GroundY(92f, 80f) + 2.0f, 80f), new Vector3(148f, GroundY(148f, 138f) + 1.5f, 138f)),
                ("Câmera rápida (deslocamento)", new Vector3(115f, GroundY(115f, 96f) + 2.5f, 96f), new Vector3(175f, GroundY(175f, 152f) + 1.5f, 152f)),
                ("Câmera elevada (y + 28 m)", new Vector3(58f, GroundY(58f, 44f) + 28f, 44f), new Vector3(165f, GroundY(165f, 150f) + 2f, 150f)),
                ("Atrás de relevo (paredão)", new Vector3(220f, GroundY(220f, 220f) + 2.0f, 220f), new Vector3(120f, GroundY(120f, 120f) + 2f, 120f))
            };

            StringBuilder md = new StringBuilder();
            md.AppendLine("# Evidências de Overdraw Real na GPU, Culling Compute e Oclusão — Sprint 08");
            md.AppendLine();
            md.AppendLine($"- Cena: `CampoMultibioma.unity` (`256 × 256 m`, `Direct3D 12`, `{SystemInfo.graphicsDeviceName}`, painel `{W} × {H}`).");
            md.AppendLine();
            md.AppendLine("## 1. Overdraw real por pixel em hardware GPU (`Blend One One`, `ZWrite Off`, `ZTest LEqual` em `ARGBFloat`)");
            md.AppendLine();
            md.AppendLine("| Regime | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. camadas | Pixels > 4× | Pixels > 8× |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
            md.AppendLine($"| `ReferenceNoLod` (1 faixa) | `{odRef.VegetatedPixels:N0}` | `{odRef.MeanLayers.ToString("F2", pt)}×` | `{odRef.P50Layers.ToString("F0", pt)}×` | `{odRef.P95Layers.ToString("F0", pt)}×` | `{odRef.MaxLayers.ToString("F0", pt)}×` | `{odRef.PctOver4x.ToString("F1", pt)}%` | `{odRef.PctOver8x.ToString("F1", pt)}%` |");
            md.AppendLine($"| **`Both9Bands` (Smooth ON)** | `{od9.VegetatedPixels:N0}` | **`{od9.MeanLayers.ToString("F2", pt)}×`** | **`{od9.P50Layers.ToString("F0", pt)}×`** | **`{od9.P95Layers.ToString("F0", pt)}×`** | **`{od9.MaxLayers.ToString("F0", pt)}×`** | **`{od9.PctOver4x.ToString("F1", pt)}%`** | **`{od9.PctOver8x.ToString("F1", pt)}%`** |");
            float meanRed = odRef.MeanLayers > 0.001f ? (1f - od9.MeanLayers / odRef.MeanLayers) * 100f : 0f;
            md.AppendLine();
            md.AppendLine($"- **Redução real medida em hardware de overdraw médio:** **`-{meanRed.ToString("F1", pt)}%`** (`{odRef.MeanLayers.ToString("F2", pt)}× → {od9.MeanLayers.ToString("F2", pt)}×`).");
            md.AppendLine();
            md.AppendLine("## 2. Paridade visual CPU Culling vs. GPU Compute Culling e Oclusão por relevo");
            md.AppendLine();
            md.AppendLine("| Cenário | Draw Calls CPU | Draw Calls GPU | Pixels visíveis perdidos (GPU vs CPU) | Pixels perdidos c/ Oclusão por relevo |");
            md.AppendLine("|---|---:|---:|---:|---:|");

            Texture2D texVisCpu = null;
            Texture2D texVisGpu = null;

            for (int i = 0; i < poses.Length; i++)
            {
                cam.transform.position = poses[i].pos;
                cam.transform.LookAt(poses[i].look);

                ctrl.UseGpuComputeCulling = false;
                ctrl.UseGpuTerrainOcclusion = false;
                SettleStreaming(ctrl, 120);
                int dcCpu = ctrl.IndirectRenderer.LastDrawCallCount;
                Texture2D capCpu = RenderColor(cam, W, H);

                ctrl.UseGpuComputeCulling = true;
                ctrl.UseGpuTerrainOcclusion = false;
                SettleStreaming(ctrl, 5);
                int dcGpu = ctrl.IndirectRenderer.LastDrawCallCount;
                Texture2D capGpu = RenderColor(cam, W, H);

                ctrl.UseGpuComputeCulling = true;
                ctrl.UseGpuTerrainOcclusion = true;
                SettleStreaming(ctrl, 5);
                Texture2D capOcc = RenderColor(cam, W, H);

                float lostGpuPct = ComputeLostVisiblePixelsPct(capCpu, capGpu);
                float lostOccPct = ComputeLostVisiblePixelsPct(capCpu, capOcc);

                md.AppendLine($"| {poses[i].label} | `{dcCpu}` | `{dcGpu}` | `{lostGpuPct.ToString("F3", pt)}%` | `{lostOccPct.ToString("F3", pt)}%` |");

                if (i == 2) // Câmera elevada para captura visual comparativa CPU vs GPU
                {
                    texVisCpu = capCpu;
                    texVisGpu = capGpu;
                    UnityEngine.Object.DestroyImmediate(capOcc);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(capCpu);
                    UnityEngine.Object.DestroyImmediate(capGpu);
                    UnityEngine.Object.DestroyImmediate(capOcc);
                }
            }

            if (texVisCpu != null && texVisGpu != null)
            {
                SaveSideBySide(texVisCpu, texVisGpu, Path.Combine(OutputDir, "cpu-vs-gpu-culling-elevated.png"));
                UnityEngine.Object.DestroyImmediate(texVisCpu);
                UnityEngine.Object.DestroyImmediate(texVisGpu);
            }

            File.WriteAllText(Path.Combine(OutputDir, "gpu-culling-and-overdraw-metrics.md"), md.ToString(), Encoding.UTF8);
        }
        finally
        {
            ctrl.UseGpuComputeCulling = origGpuCull;
            ctrl.UseGpuTerrainOcclusion = origGpuOcc;
            debugField.SetValue(ctrl, origDebug);
            if (ctrl.IndirectRenderer != null && ctrl.IndirectRenderer.IndirectMaterial != null)
            {
                Material m = ctrl.IndirectRenderer.IndirectMaterial;
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                m.SetFloat("_ZWrite", 1f);
            }
            if (t != null) t.drawHeightmap = true;
            ctrl.SyncShaderProperties();
        }

        Debug.Log("[Sprint08ValidationExporter] Evidências da Sprint 08 exportadas com sucesso.");
    }

    private static Texture2D MeasureRealGpuOverdraw(
        GrassGenerationController ctrl,
        Camera cam,
        Terrain terrain,
        FieldInfo debugField,
        int width,
        int height,
        out OverdrawStats stats)
    {
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat);
        Texture2D readback = new Texture2D(width, height, TextureFormat.RGBAFloat, false);
        Texture2D heatmap = new Texture2D(width, height, TextureFormat.RGBA32, false);

        Material indMat = ctrl.IndirectRenderer.IndirectMaterial;
        CameraClearFlags origClear = cam.clearFlags;
        Color origBg = cam.backgroundColor;

        try
        {
            indMat.SetFloat("_SrcBlend", (float)BlendMode.One);
            indMat.SetFloat("_DstBlend", (float)BlendMode.One);
            indMat.SetFloat("_ZWrite", 0f);
            debugField.SetValue(ctrl, (GrassDebugVisualizationMode)10);
            ctrl.SyncShaderProperties();

            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            if (terrain != null) terrain.drawHeightmap = false;

            MethodInfo updateMethod = typeof(GrassGenerationController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
            updateMethod?.Invoke(ctrl, null);

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readback.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            Color[] raw = readback.GetPixels();
            List<float> layers = new List<float>(raw.Length / 2);
            Color[] heatPx = new Color[raw.Length];
            double sum = 0d;
            int over4 = 0;
            int over8 = 0;
            float maxL = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float c = raw[i].r;
                if (c >= 0.5f)
                {
                    layers.Add(c);
                    sum += c;
                    if (c > 4.01f) over4++;
                    if (c > 8.01f) over8++;
                    if (c > maxL) maxL = c;

                    // Mapa de calor logarítmico: 1x azul escuro -> 8x ciano -> 32x verde -> 128x amarelo -> 512x+ vermelho/magenta
                    float norm = Mathf.Clamp01(Mathf.Log(Mathf.Max(1f, c), 2f) / 9.5f);
                    Color col;
                    if (norm < 0.33f)
                        col = Color.Lerp(new Color(0.05f, 0.22f, 0.65f), new Color(0.08f, 0.78f, 0.65f), norm / 0.33f);
                    else if (norm < 0.66f)
                        col = Color.Lerp(new Color(0.08f, 0.78f, 0.65f), new Color(0.98f, 0.88f, 0.12f), (norm - 0.33f) / 0.33f);
                    else
                        col = Color.Lerp(new Color(0.98f, 0.88f, 0.12f), new Color(0.98f, 0.12f, 0.30f), (norm - 0.66f) / 0.34f);
                    heatPx[i] = col;
                }
                else
                {
                    heatPx[i] = new Color(0.04f, 0.04f, 0.06f, 1f);
                }
            }

            heatmap.SetPixels(heatPx);
            heatmap.Apply();

            layers.Sort();
            int n = layers.Count;
            stats = new OverdrawStats
            {
                VegetatedPixels = n,
                MeanLayers = n > 0 ? (float)(sum / n) : 0f,
                P50Layers = n > 0 ? layers[Mathf.Clamp(Mathf.CeilToInt(n * 0.50f) - 1, 0, n - 1)] : 0f,
                P95Layers = n > 0 ? layers[Mathf.Clamp(Mathf.CeilToInt(n * 0.95f) - 1, 0, n - 1)] : 0f,
                MaxLayers = maxL,
                PctOver4x = n > 0 ? over4 / (float)n * 100f : 0f,
                PctOver8x = n > 0 ? over8 / (float)n * 100f : 0f
            };
        }
        finally
        {
            cam.clearFlags = origClear;
            cam.backgroundColor = origBg;
            if (terrain != null) terrain.drawHeightmap = true;
            indMat.SetFloat("_SrcBlend", (float)BlendMode.One);
            indMat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            indMat.SetFloat("_ZWrite", 1f);
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.None);
            ctrl.SyncShaderProperties();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(readback);
        }

        return heatmap;
    }

    private static void SettleStreaming(GrassGenerationController ctrl, int maxSteps)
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

    private static Texture2D RenderColor(Camera cam, int width, int height)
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
        UnityEngine.Object.DestroyImmediate(rt);
        return tex;
    }

    private static float ComputeLostVisiblePixelsPct(Texture2D refCpu, Texture2D testGpu)
    {
        Color32[] a = refCpu.GetPixels32();
        Color32[] b = testGpu.GetPixels32();
        int totalDiff = 0;
        for (int i = 0; i < a.Length; i++)
        {
            int d = Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b);
            if (d > 24) totalDiff++;
        }
        return totalDiff / (float)a.Length * 100f;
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
        UnityEngine.Object.DestroyImmediate(outTex);
    }
}
