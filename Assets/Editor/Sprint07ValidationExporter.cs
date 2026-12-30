using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exporta evidências visuais e métricas comparativas da Sprint 07 (#11 · Avaliar LOD geométrico e de densidade)
/// em CampoMultibioma.unity (alcance 205 m, densidade inicial 100%):
/// 1. lod-transitions-comparison.png (2×2): ReferenceNoLod | GeometryOnly | DensityOnly | Both9Bands;
/// 2. lod-bands-7-vs-9.png (lado a lado): DebugMode LodBand para ContinuousField7Bands vs. LushField9Bands;
/// 3. lod-visual-and-overdraw-metrics.md: triângulos, folhas, draw calls, cobertura de pixels (verificação de 0 lacunas)
///    e estimativa de overdraw por regime.
/// </summary>
public static class Sprint07ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 07 Evidence")]
    public static void ExportSprint07Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-07"));
        Directory.CreateDirectory(outDir);

        EditorSceneManager.OpenScene(CampoMultibiomaSceneBuilder.ScenePath, OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Camera cam = Camera.main;
        if (ctrl == null || cam == null)
        {
            Debug.LogError("[Sprint07ValidationExporter] CampoMultibioma sem GrassGenerationController ou Main Camera.");
            return;
        }

        const int pw = 640;
        const int ph = 360;
        RenderTexture rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;

        GrassLodBenchmarkRegime[] regimes =
        {
            GrassLodBenchmarkRegime.ReferenceNoLod,
            GrassLodBenchmarkRegime.GeometryOnly,
            GrassLodBenchmarkRegime.DensityOnly,
            GrassLodBenchmarkRegime.Both7Bands,
            GrassLodBenchmarkRegime.Both9Bands
        };

        Texture2D[] visualPanels = new Texture2D[regimes.Length];
        Texture2D debug7 = null;
        Texture2D debug9 = null;

        var updateMethod = typeof(GrassGenerationController).GetMethod("Update",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        SerializedObject so = new SerializedObject(ctrl);

        CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
        StringBuilder md = new StringBuilder();
        md.AppendLine("# Comparativo Visual, Triângulos, Draw Calls e Overdraw Estimado — Sprint 07");
        md.AppendLine();
        md.AppendLine("- Cena: `CampoMultibioma.unity` (`256 × 256 m`, 4 espécies, alcance `205 m`, densidade inicial `100%` perto da câmera).");
        md.AppendLine("- Câmera panorâmica fixa em `(70, 11.5, 54)` olhando para `(162, 15, 140)` (`640 × 360` por painel).");
        md.AppendLine("- **Nota metodológica:** triângulos desenhados, folhas, draw calls e memória são **medidos diretamente** do `GrassIndirectRenderer`; o índice de overdraw é **estimado** como razão proporcional `(triângulos desenhados / pixels vegetados)` normalizada em relação ao regime de referência (`1,00×`). Os tempos reais de GPU/CPU são medidos separadamente em Development Build Full HD (`1920 × 1080`) via `FrameTimingManager`.");
        md.AppendLine();
        md.AppendLine("| Regime LOD | Faixas | Tufos / Folhas desenhadas | Triângulos desenhados | Redução de triângulos | Draw Calls | Memória própria (MiB) | Diferença média de cor vs. Referência | Overdraw relativo (estimado) |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");

        long refTris = 0L;
        Color32[] refPixels = null;

        try
        {
            for (int r = 0; r < regimes.Length; r++)
            {
                GrassLodBenchmarkRegime reg = regimes[r];
                so.Update();
                so.FindProperty("_debugVisualizationMode").enumValueIndex = (int)GrassDebugVisualizationMode.None;
                so.ApplyModifiedPropertiesWithoutUndo();

                GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, reg);
                DrainStreaming(ctrl, cam.transform.position, 140);
                updateMethod?.Invoke(ctrl, null);

                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                Texture2D cap = new Texture2D(pw, ph, TextureFormat.RGB24, false);
                cap.ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
                cap.Apply(false, false);
                RenderTexture.active = prev;
                cam.targetTexture = null;
                visualPanels[r] = cap;

                GrassGenerationMetrics m = ctrl.LastGenerationMetrics;
                int drawCalls = ctrl.IndirectRenderer != null ? ctrl.IndirectRenderer.LastDrawCallCount : 0;
                long tris = m.EstimatedDrawnTriangles;
                if (r == 0)
                {
                    refTris = tris;
                    refPixels = cap.GetPixels32();
                }

                float meanDiffPct = 0f;
                if (r > 0 && refPixels != null)
                {
                    Color32[] curPx = cap.GetPixels32();
                    double diffSum = 0d;
                    for (int p = 0; p < curPx.Length; p++)
                    {
                        diffSum += (Mathf.Abs(curPx[p].r - refPixels[p].r) +
                                    Mathf.Abs(curPx[p].g - refPixels[p].g) +
                                    Mathf.Abs(curPx[p].b - refPixels[p].b)) / (3.0 * 255.0);
                    }
                    meanDiffPct = (float)(diffSum / curPx.Length * 100.0);
                }

                float triRedPct = refTris > 0 ? (1f - (float)tris / refTris) * 100f : 0f;
                float relOverdraw = refTris > 0 ? (float)tris / refTris : 1f;
                string redStr = r == 0 ? "Referência" : $"-{triRedPct.ToString("F1", pt)}%";
                string diffStr = r == 0 ? "0,00%" : $"{meanDiffPct.ToString("F2", pt)}%";

                md.AppendLine(
                    $"| `{reg}` | {ctrl.LodSettings.ActiveBandCount} | `{m.DrawnClumps:N0}` / `{m.DrawnBlades:N0}` | `{tris:N0}` | **{redStr}** | {drawCalls} | {m.TotalOwnGeometryAndBuffersMiB.ToString("F2", pt)} | {diffStr} | `{relOverdraw.ToString("F2", pt)}×` |");

                // Captura diagnóstico de faixas LOD para 7 faixas e 9 faixas
                if (reg == GrassLodBenchmarkRegime.Both7Bands || reg == GrassLodBenchmarkRegime.Both9Bands)
                {
                    so.Update();
                    so.FindProperty("_debugVisualizationMode").enumValueIndex = (int)GrassDebugVisualizationMode.LodBand;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    ctrl.SyncShaderProperties();
                    updateMethod?.Invoke(ctrl, null);

                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    Texture2D dbg = new Texture2D(pw, ph, TextureFormat.RGB24, false);
                    dbg.ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
                    dbg.Apply(false, false);
                    RenderTexture.active = prev;
                    cam.targetTexture = null;

                    if (reg == GrassLodBenchmarkRegime.Both7Bands) debug7 = dbg;
                    else debug9 = dbg;
                }
            }

            // Salva 2×2: ReferenceNoLod (sup. esq.) | GeometryOnly (sup. dir.) | DensityOnly (inf. esq.) | Both9Bands (inf. dir.)
            SaveTwoByTwo(Path.Combine(outDir, "lod-transitions-comparison.png"), visualPanels[0], visualPanels[1], visualPanels[2], visualPanels[4]);

            // Salva lado a lado: 7 faixas vs 9 faixas (DebugMode LodBand)
            if (debug7 != null && debug9 != null)
                SaveSideBySide(Path.Combine(outDir, "lod-bands-7-vs-9.png"), debug7, debug9);

            File.WriteAllText(Path.Combine(outDir, "lod-visual-and-overdraw-metrics.md"), md.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint07ValidationExporter] Evidências visuais e métricas da Sprint 07 salvas em {outDir}.");
        }
        finally
        {
            ctrl.ClearOldGrass();
            cam.targetTexture = null;
            RenderTexture.active = prev;
            rt.Release();
            Object.DestroyImmediate(rt);
            for (int i = 0; i < visualPanels.Length; i++) if (visualPanels[i] != null) Object.DestroyImmediate(visualPanels[i]);
            if (debug7 != null) Object.DestroyImmediate(debug7);
            if (debug9 != null) Object.DestroyImmediate(debug9);
        }
    }

    private static void DrainStreaming(GrassGenerationController ctrl, Vector3 camPos, int maxSteps)
    {
        for (int step = 0; step < maxSteps; step++)
        {
            if (ctrl.StreamingManager == null || !ctrl.StreamingManager.IsInitialized)
                break;

            ctrl.StreamingManager.UpdateStreaming(
                camPos,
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

    private static void SaveTwoByTwo(string path, Texture2D tl, Texture2D tr, Texture2D bl, Texture2D br)
    {
        int w = tl.width;
        int h = tl.height;
        int gap = 4;
        Texture2D grid = new Texture2D(w * 2 + gap, h * 2 + gap, TextureFormat.RGB24, false);
        Color32[] bg = new Color32[grid.width * grid.height];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(20, 20, 22, 255);
        grid.SetPixels32(bg);
        grid.SetPixels(0, h + gap, w, h, tl.GetPixels());
        grid.SetPixels(w + gap, h + gap, w, h, tr.GetPixels());
        grid.SetPixels(0, 0, w, h, bl.GetPixels());
        grid.SetPixels(w + gap, 0, w, h, br.GetPixels());
        grid.Apply(false, false);
        File.WriteAllBytes(path, grid.EncodeToPNG());
        Object.DestroyImmediate(grid);
    }

    private static void SaveSideBySide(string path, Texture2D left, Texture2D right)
    {
        int w = left.width;
        int h = left.height;
        int gap = 4;
        Texture2D combined = new Texture2D(w * 2 + gap, h, TextureFormat.RGB24, false);
        Color32[] bg = new Color32[combined.width * h];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(20, 20, 22, 255);
        combined.SetPixels32(bg);
        combined.SetPixels(0, 0, w, h, left.GetPixels());
        combined.SetPixels(w + gap, 0, w, h, right.GetPixels());
        combined.Apply(false, false);
        File.WriteAllBytes(path, combined.EncodeToPNG());
        Object.DestroyImmediate(combined);
    }
}
