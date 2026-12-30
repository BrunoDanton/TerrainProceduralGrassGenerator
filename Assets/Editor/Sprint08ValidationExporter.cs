using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

/// <summary>
/// Exporta evidências rigorosas da Sprint 08 / 08.1 (#12):
/// 1. Overdraw REAL por pixel em hardware GPU com EXATAMENTE 1 submissão por captura (drena fila antes!),
///    separando: (a) Overdraw potencial da geometria e (b) Overdraw considerando a profundidade do terreno.
/// 2. Paridade CPU vs GPU Compute Culling sobre conjunto CONGELADO de chunks residentes, separando os 6 indicadores:
///    MissingVisiblePixels, ExtraVisiblePixels, ColorDifference, MissingVisibleChunks, InstanceCountMismatch e ActiveCommands.
/// 3. Benchmark de escalabilidade CPU vs GPU Culling em 256, 1.024 e 4.096 chunks residentes.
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

    private struct ParityMetrics
    {
        public float MissingVisiblePixelsPct;
        public float ExtraVisiblePixelsPct;
        public float ColorDifferencePct;
        public int CpuVisibleSlices;
        public int GpuVisibleSlices;
        public int MissingVisibleChunks;
        public int CpuDrawnInstances;
        public int GpuDrawnInstances;
        public int InstanceCountDelta;
        public int CpuDrawCalls;
        public int GpuDrawCalls;
        public int GpuActiveCommands;
        public int GpuTotalCommandSlots;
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
        RenderTexture flushRt = new RenderTexture(4, 4, 16, RenderTextureFormat.ARGB32);

        try
        {
            // =========================================================================
            // 1. Overdraw REAL por pixel (1 submissão exata): Potencial vs Depth do Terreno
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
            SettleAndFlushEditorQueue(ctrl, cam, flushRt, 600);
            Texture2D odPotRef = MeasureSingleSubmissionOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: false, out OverdrawStats odRefPot);
            Texture2D odDepthRef = MeasureSingleSubmissionOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: true, out OverdrawStats odRefDepth);

            // Both9Bands (Smooth ON)
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleAndFlushEditorQueue(ctrl, cam, flushRt, 600);
            Texture2D odPot9 = MeasureSingleSubmissionOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: false, out OverdrawStats od9Pot);
            Texture2D odDepth9 = MeasureSingleSubmissionOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: true, out OverdrawStats od9Depth);

            SaveSideBySide(odDepthRef, odDepth9, Path.Combine(OutputDir, "overdraw-real-gpu-comparison.png"));
            UnityEngine.Object.DestroyImmediate(odPotRef);
            UnityEngine.Object.DestroyImmediate(odDepthRef);
            UnityEngine.Object.DestroyImmediate(odPot9);
            UnityEngine.Object.DestroyImmediate(odDepth9);

            // =========================================================================
            // 2. Paridade CPU vs GPU sobre conjunto CONGELADO (6 indicadores separados)
            // =========================================================================
            var poses = new (string label, Vector3 pos, Vector3 look)[]
            {
                ("Câmera parada (campo aberto)", new Vector3(92f, GroundY(92f, 80f) + 2.0f, 80f), new Vector3(148f, GroundY(148f, 138f) + 1.5f, 138f)),
                ("Câmera rápida (deslocamento)", new Vector3(115f, GroundY(115f, 96f) + 2.5f, 96f), new Vector3(175f, GroundY(175f, 152f) + 1.5f, 152f)),
                ("Câmera elevada (y + 28 m)", new Vector3(58f, GroundY(58f, 44f) + 28f, 44f), new Vector3(165f, GroundY(165f, 150f) + 2f, 150f)),
                ("Atrás de relevo (paredão)", new Vector3(220f, GroundY(220f, 220f) + 2.0f, 220f), new Vector3(120f, GroundY(120f, 120f) + 2f, 120f))
            };

            StringBuilder md = new StringBuilder();
            md.AppendLine("# Evidências Auditadas de Overdraw Real, Paridade CPU/GPU e Escalabilidade — Sprint 08.1");
            md.AppendLine();
            md.AppendLine($"- Cena: `CampoMultibioma.unity` (`256 × 256 m`, `Direct3D 12`, `{SystemInfo.graphicsDeviceName}`, painel `{W} × {H}`).");
            md.AppendLine("- **Garantia metodológica:** a fila de `Graphics.RenderMeshIndirect` do Editor é drenada antes de cada captura, assegurando **exatamente 1 submissão** por imagem.");
            md.AppendLine();
            md.AppendLine("## 1. Overdraw real por pixel em hardware GPU (1 submissão exata, `Blend One One`, `ZWrite Off`, `ZTest LEqual` em `ARGBFloat`)");
            md.AppendLine();
            md.AppendLine("| Regime | Modo de Profundidade | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. | Pixels > 4× | Pixels > 8× |");
            md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");
            md.AppendLine($"| `ReferenceNoLod` | Potencial (sem terreno) | `{odRefPot.VegetatedPixels:N0}` | `{odRefPot.MeanLayers.ToString("F2", pt)}×` | `{odRefPot.P50Layers.ToString("F0", pt)}×` | `{odRefPot.P95Layers.ToString("F0", pt)}×` | `{odRefPot.MaxLayers.ToString("F0", pt)}×` | `{odRefPot.PctOver4x.ToString("F1", pt)}%` | `{odRefPot.PctOver8x.ToString("F1", pt)}%` |");
            md.AppendLine($"| `Both9Bands` (Smooth ON) | Potencial (sem terreno) | `{od9Pot.VegetatedPixels:N0}` | **`{od9Pot.MeanLayers.ToString("F2", pt)}×`** | **`{od9Pot.P50Layers.ToString("F0", pt)}×`** | **`{od9Pot.P95Layers.ToString("F0", pt)}×`** | **`{od9Pot.MaxLayers.ToString("F0", pt)}×`** | **`{od9Pot.PctOver4x.ToString("F1", pt)}%`** | **`{od9Pot.PctOver8x.ToString("F1", pt)}%`** |");
            md.AppendLine($"| `ReferenceNoLod` | **Com depth do terreno** | `{odRefDepth.VegetatedPixels:N0}` | `{odRefDepth.MeanLayers.ToString("F2", pt)}×` | `{odRefDepth.P50Layers.ToString("F0", pt)}×` | `{odRefDepth.P95Layers.ToString("F0", pt)}×` | `{odRefDepth.MaxLayers.ToString("F0", pt)}×` | `{odRefDepth.PctOver4x.ToString("F1", pt)}%` | `{odRefDepth.PctOver8x.ToString("F1", pt)}%` |");
            md.AppendLine($"| **`Both9Bands` (Smooth ON)** | **Com depth do terreno** | `{od9Depth.VegetatedPixels:N0}` | **`{od9Depth.MeanLayers.ToString("F2", pt)}×`** | **`{od9Depth.P50Layers.ToString("F0", pt)}×`** | **`{od9Depth.P95Layers.ToString("F0", pt)}×`** | **`{od9Depth.MaxLayers.ToString("F0", pt)}×`** | **`{od9Depth.PctOver4x.ToString("F1", pt)}%`** | **`{od9Depth.PctOver8x.ToString("F1", pt)}%`** |");

            float redPot = odRefPot.MeanLayers > 0.001f ? (1f - od9Pot.MeanLayers / odRefPot.MeanLayers) * 100f : 0f;
            float redDepth = odRefDepth.MeanLayers > 0.001f ? (1f - od9Depth.MeanLayers / odRefDepth.MeanLayers) * 100f : 0f;
            md.AppendLine();
            md.AppendLine($"- **Redução real medida (potencial):** **`-{redPot.ToString("F1", pt)}%`** (`{odRefPot.MeanLayers.ToString("F2", pt)}× → {od9Pot.MeanLayers.ToString("F2", pt)}×`).");
            md.AppendLine($"- **Redução real medida (com depth do terreno):** **`-{redDepth.ToString("F1", pt)}%`** (`{odRefDepth.MeanLayers.ToString("F2", pt)}× → {od9Depth.MeanLayers.ToString("F2", pt)}×`).");
            md.AppendLine();
            md.AppendLine("## 2. Paridade CPU vs. GPU Compute Culling (conjunto congelado, 1 submissão, 6 indicadores)");
            md.AppendLine();
            md.AppendLine("| Cenário | `MissingVisiblePixels` | `ExtraVisiblePixels` | `ColorDifference` | `MissingVisibleChunks` | `InstanceCountMismatch` | `Active / Slots` GPU | DC CPU / GPU |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");

            Texture2D texVisCpu = null;
            Texture2D texVisGpu = null;

            for (int i = 0; i < poses.Length; i++)
            {
                cam.transform.position = poses[i].pos;
                cam.transform.LookAt(poses[i].look);

                // Estabiliza e congela o conjunto residente nesta pose antes de comparar CPU vs GPU
                ctrl.UseGpuComputeCulling = false;
                ctrl.UseGpuTerrainOcclusion = false;
                SettleAndFlushEditorQueue(ctrl, cam, flushRt, 200);

                ParityMetrics pm = MeasureFrozenCpuVsGpuParity(ctrl, cam, t, debugField, W, H, useOcclusion: false, out Texture2D capCpu, out Texture2D capGpu);
                md.AppendLine($"| {poses[i].label} | `{pm.MissingVisiblePixelsPct.ToString("F3", pt)}%` | `{pm.ExtraVisiblePixelsPct.ToString("F3", pt)}%` | `{pm.ColorDifferencePct.ToString("F3", pt)}%` | `{pm.MissingVisibleChunks}` | `{pm.InstanceCountDelta:+#;-#;0}` | `{pm.GpuActiveCommands} / {pm.GpuTotalCommandSlots}` | `{pm.CpuDrawCalls} / {pm.GpuDrawCalls}` |");

                if (i == 2)
                {
                    texVisCpu = capCpu;
                    texVisGpu = capGpu;
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(capCpu);
                    UnityEngine.Object.DestroyImmediate(capGpu);
                }
            }

            if (texVisCpu != null && texVisGpu != null)
            {
                SaveSideBySide(texVisCpu, texVisGpu, Path.Combine(OutputDir, "cpu-vs-gpu-culling-elevated.png"));
                UnityEngine.Object.DestroyImmediate(texVisCpu);
                UnityEngine.Object.DestroyImmediate(texVisGpu);
            }

            // =========================================================================
            // 3. Benchmark de escalabilidade: 256, 1.024 e 4.096 chunks residentes
            // =========================================================================
            md.AppendLine();
            md.AppendLine("## 3. Benchmark de escalabilidade: CPU Culling vs. GPU Compute Culling (256 / 1.024 / 4.096 chunks)");
            md.AppendLine();
            md.AppendLine("| Chunks residentes | Tempo CPU Culling (ms/quadro) | Tempo GPU Compute Dispatch + Submit (ms/quadro) | Comandos ativos / Slots GPU | Vencedor CPU-side |");
            md.AppendLine("|---:|---:|---:|---:|---|");

            int[] chunkCounts = { 256, 1024, 4096 };
            for (int cIdx = 0; cIdx < chunkCounts.Length; cIdx++)
            {
                RunChunkScaleBenchmark(chunkCounts[cIdx], out double cpuMs, out double gpuCpuSideMs, out int activeCmds, out int totalSlots);
                string winner = gpuCpuSideMs < cpuMs ? "GPU Compute" : "CPU Culling";
                md.AppendLine($"| `{chunkCounts[cIdx]:N0}` | `{cpuMs.ToString("F3", pt)} ms` | `{gpuCpuSideMs.ToString("F3", pt)} ms` | `{activeCmds:N0} / {totalSlots:N0}` | **{winner}** |");
            }

            File.WriteAllText(Path.Combine(OutputDir, "gpu-culling-and-overdraw-metrics.md"), md.ToString(), Encoding.UTF8);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(flushRt);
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

        Debug.Log("[Sprint08ValidationExporter] Evidências auditadas da Sprint 08.1 exportadas com sucesso.");
    }

    private static void SettleAndFlushEditorQueue(GrassGenerationController ctrl, Camera cam, RenderTexture flushRt, int maxSteps)
    {
        MethodInfo updateMethod = typeof(GrassGenerationController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
        for (int i = 0; i < maxSteps; i++)
        {
            updateMethod?.Invoke(ctrl, null);
            if (ctrl.CullingStats.PendingLoadChunks == 0)
                break;
        }
        // Drena TODAS as submissões RenderMeshIndirect acumuladas durante o settle antes de medir!
        cam.targetTexture = flushRt;
        cam.Render();
        cam.targetTexture = null;
    }

    private static void SubmitSingleFrameOnly(GrassGenerationController ctrl, Camera cam, bool useGpuCompute, bool useGpuOcclusion)
    {
        GrassCullingStats stats = ctrl.CullingStats;
        Terrain t = ctrl.TerrainInstance;
        Bounds wb = t != null && t.terrainData != null
            ? new Bounds(t.GetPosition() + t.terrainData.size * 0.5f, t.terrainData.size + Vector3.one * 20f)
            : new Bounds(Vector3.zero, Vector3.one * 512f);

        ctrl.IndirectRenderer.RenderVisibleChunks(
            cam,
            ctrl.ShouldUseDistanceCulling,
            ctrl.MaxRenderDistance,
            ctrl.ShouldUseFrustumCulling,
            ctrl.FrustumPadding,
            wb,
            ref stats,
            lodSettings: ctrl.LodSettings,
            useDynamicDensityPrefixLod: !ctrl.EnableProximityStreaming,
            distanceMetric: ctrl.DistanceMetric,
            useGpuComputeCulling: useGpuCompute,
            useGpuTerrainOcclusion: useGpuOcclusion,
            occlusionTerrain: t
        );
    }

    private static Texture2D MeasureSingleSubmissionOverdraw(
        GrassGenerationController ctrl,
        Camera cam,
        Terrain terrain,
        FieldInfo debugField,
        int width,
        int height,
        bool includeTerrainDepth,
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
            cam.targetTexture = rt;

            if (includeTerrainDepth && terrain != null)
            {
                // Passo A: popula o depth buffer com o terreno real (sem grama ainda)
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                terrain.drawHeightmap = true;
                cam.Render(); // Drena qualquer resíduo e grava depth do terreno

                // Limpa apenas a cor para preto mantendo o depth buffer do terreno intacto!
                RenderTexture prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                GL.Clear(clearDepth: false, clearColor: true, backgroundColor: Color.black);
                RenderTexture.active = prevActive;

                cam.clearFlags = CameraClearFlags.Nothing;
                terrain.drawHeightmap = false;
            }
            else
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                if (terrain != null) terrain.drawHeightmap = false;
            }

            // Passo B: configura modo aditivo e submete EXATAMENTE 1 chamada de RenderVisibleChunks!
            indMat.SetFloat("_SrcBlend", (float)BlendMode.One);
            indMat.SetFloat("_DstBlend", (float)BlendMode.One);
            indMat.SetFloat("_ZWrite", 0f);
            debugField.SetValue(ctrl, (GrassDebugVisualizationMode)10);
            ctrl.SyncShaderProperties();

            SubmitSingleFrameOnly(ctrl, cam, useGpuCompute: false, useGpuOcclusion: false);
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

                    // Escala logarítmica limpa: 1x azul -> 4x ciano -> 16x verde -> 32x amarelo -> 64x+ vermelho
                    float norm = Mathf.Clamp01(Mathf.Log(Mathf.Max(1f, c), 2f) / 6.0f);
                    Color col;
                    if (norm < 0.33f)
                        col = Color.Lerp(new Color(0.05f, 0.25f, 0.70f), new Color(0.08f, 0.80f, 0.65f), norm / 0.33f);
                    else if (norm < 0.66f)
                        col = Color.Lerp(new Color(0.08f, 0.80f, 0.65f), new Color(0.98f, 0.88f, 0.12f), (norm - 0.33f) / 0.33f);
                    else
                        col = Color.Lerp(new Color(0.98f, 0.88f, 0.12f), new Color(0.98f, 0.14f, 0.25f), (norm - 0.66f) / 0.34f);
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
            cam.targetTexture = null;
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

    private static ParityMetrics MeasureFrozenCpuVsGpuParity(
        GrassGenerationController ctrl,
        Camera cam,
        Terrain terrain,
        FieldInfo debugField,
        int width,
        int height,
        bool useOcclusion,
        out Texture2D texCpu,
        out Texture2D texGpu)
    {
        CameraClearFlags origClear = cam.clearFlags;
        Color origBg = cam.backgroundColor;
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        texCpu = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texGpu = new Texture2D(width, height, TextureFormat.RGBA32, false);

        try
        {
            // Renderiza apenas a vegetação (UnlitFinalColor) sobre fundo preto para máscara binária exata
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SyncShaderProperties();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            if (terrain != null) terrain.drawHeightmap = false;

            // 1. CPU Culling (exatamente 1 submissão sobre o conjunto congelado)
            SubmitSingleFrameOnly(ctrl, cam, useGpuCompute: false, useGpuOcclusion: false);
            int cpuDc = ctrl.IndirectRenderer.LastDrawCallCount;
            int cpuDrawnInst = ctrl.IndirectRenderer.LastDrawnInstanceCount;
            int cpuVisibleSlices = ctrl.IndirectRenderer.LastSubmittedCommandCount;

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            texCpu.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texCpu.Apply();

            // 2. GPU Compute Culling (exatamente 1 submissão sobre o MESMO conjunto congelado)
            SubmitSingleFrameOnly(ctrl, cam, useGpuCompute: true, useGpuOcclusion: useOcclusion);
            int gpuDc = ctrl.IndirectRenderer.LastDrawCallCount;
            GrassGpuCullingTelemetry tel = ctrl.IndirectRenderer.GpuCullingSystem.ReadTelemetryForValidationSync();

            cam.Render();
            RenderTexture.active = rt;
            texGpu.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texGpu.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            Color32[] a = texCpu.GetPixels32();
            Color32[] b = texGpu.GetPixels32();
            int cpuVegPx = 0;
            int missingPx = 0;
            int extraPx = 0;
            double colorDiffSum = 0d;

            for (int i = 0; i < a.Length; i++)
            {
                bool hasCpu = a[i].r + a[i].g + a[i].b > 8;
                bool hasGpu = b[i].r + b[i].g + b[i].b > 8;
                if (hasCpu)
                {
                    cpuVegPx++;
                    if (!hasGpu) missingPx++;
                }
                else if (hasGpu)
                {
                    extraPx++;
                }
                colorDiffSum += (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b)) / (3.0 * 255.0);
            }

            float denom = Mathf.Max(1, cpuVegPx);
            return new ParityMetrics
            {
                MissingVisiblePixelsPct = missingPx / denom * 100f,
                ExtraVisiblePixelsPct = extraPx / denom * 100f,
                ColorDifferencePct = (float)(colorDiffSum / a.Length * 100.0),
                CpuVisibleSlices = cpuVisibleSlices,
                GpuVisibleSlices = tel.VisibleSlices,
                MissingVisibleChunks = Mathf.Max(0, cpuVisibleSlices - tel.VisibleSlices),
                CpuDrawnInstances = cpuDrawnInst,
                GpuDrawnInstances = tel.DrawnInstances,
                InstanceCountDelta = tel.DrawnInstances - cpuDrawnInst,
                CpuDrawCalls = cpuDc,
                GpuDrawCalls = gpuDc,
                GpuActiveCommands = tel.ActiveCommands,
                GpuTotalCommandSlots = tel.TotalCommandSlots
            };
        }
        finally
        {
            if (terrain != null) terrain.drawHeightmap = true;
            cam.clearFlags = origClear;
            cam.backgroundColor = origBg;
            cam.targetTexture = null;
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.None);
            ctrl.SyncShaderProperties();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }

    private static void RunChunkScaleBenchmark(
        int chunkCount,
        out double cpuMsPerFrame,
        out double gpuCpuSideMsPerFrame,
        out int gpuActiveCmds,
        out int gpuTotalSlots)
    {
        GameObject camGo = new GameObject("ScaleBenchCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.farClipPlane = 800f;
        int gridSide = Mathf.CeilToInt(Mathf.Sqrt(chunkCount));
        float worldExtent = gridSide * 32f;
        camGo.transform.position = new Vector3(worldExtent * 0.5f, 18f, worldExtent * 0.25f);
        camGo.transform.LookAt(new Vector3(worldExtent * 0.5f, 0f, worldExtent * 0.75f));

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            BladeType sp = new BladeType("ScaleSp", new Vector2(0.06f, 0.8f), 1f,
                new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) });
            sp.ClumpSettings.BladesPerClump = 3;

            GrassLodSettings lod = new GrassLodSettings();
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: 250f, nearMultiplier: 1f);
            lod.SmoothLod.Enabled = true;

            renderer.Initialize(
                new[] { sp }, null, 128L * 1024L * 1024L, 65536,
                GrassInstanceFormat.Compact16Bytes, distributionMode: GrassDistributionMode.Clumps, lodSettings: lod);

            List<GrassBladeSample> tinyChunk = new List<GrassBladeSample>(4);
            for (int k = 0; k < 4; k++)
            {
                tinyChunk.Add(new GrassBladeSample
                {
                    RootWorldPosition = new Vector3(k * 2f, 0f, k * 2f),
                    TerrainNormal = Vector3.up,
                    YawRadians = k * 0.5f,
                    Scale = 1f,
                    BladeRandom01 = (k + 0.5f) / 4f,
                    BladeTypeIndex = 0,
                    BaseColor = Color.white
                });
            }

            for (int i = 0; i < chunkCount; i++)
            {
                int gx = i % gridSide;
                int gz = i / gridSide;
                Bounds b = new Bounds(new Vector3(gx * 32f + 16f, 0.5f, gz * 32f + 16f), new Vector3(32f, 2f, 32f));
                renderer.TryAllocateAndUploadChunk(tinyChunk, b, Vector3.zero, 0.7f, false, out _, residentLodBand: 0);
            }

            Bounds worldBounds = new Bounds(new Vector3(worldExtent * 0.5f, 5f, worldExtent * 0.5f), new Vector3(worldExtent, 30f, worldExtent));
            GrassCullingStats stats = default;

            // Aquecimento
            for (int w = 0; w < 5; w++)
            {
                renderer.RenderVisibleChunks(cam, true, 250f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: false);
                renderer.RenderVisibleChunks(cam, true, 250f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: true);
            }

            const int iters = 30;
            Stopwatch sw = Stopwatch.StartNew();
            for (int it = 0; it < iters; it++)
            {
                renderer.RenderVisibleChunks(cam, true, 250f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: false);
            }
            sw.Stop();
            cpuMsPerFrame = sw.Elapsed.TotalMilliseconds / iters;

            sw.Restart();
            for (int it = 0; it < iters; it++)
            {
                renderer.RenderVisibleChunks(cam, true, 250f, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: true);
            }
            sw.Stop();
            gpuCpuSideMsPerFrame = sw.Elapsed.TotalMilliseconds / iters;

            GrassGpuCullingTelemetry tel = renderer.GpuCullingSystem.ReadTelemetryForValidationSync();
            gpuActiveCmds = tel.ActiveCommands;
            gpuTotalSlots = tel.TotalCommandSlots;
        }
        finally
        {
            renderer.Dispose();
            UnityEngine.Object.DestroyImmediate(camGo);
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
        UnityEngine.Object.DestroyImmediate(outTex);
    }
}
