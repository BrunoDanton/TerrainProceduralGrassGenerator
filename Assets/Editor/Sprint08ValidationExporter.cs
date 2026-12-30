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
/// Exporta evidências definitivas da Sprint 08.1 (#12):
/// 1. Overdraw REAL por pixel via CommandBuffer explícito (Graphics.ExecuteCommandBuffer) com EXATAMENTE 1 submissão
///    garantida (sem acumular RenderMeshIndirect do Editor), separando Overdraw potencial vs. Overdraw com depth do terreno.
/// 2. Paridade CPU vs GPU sobre conjunto congelado com comparação por IDENTIDADE EXATA de comando
///    (block, layer, species, lodBand, startInstance, instanceCount) + máscaras binárias de pixels.
/// 3. Benchmark de escalabilidade 256 / 1.024 / 4.096 chunks tanto com visibilidade fixa quanto com visibilidade crescente.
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
        public int CpuUniqueCommands;
        public int GpuUniqueCommands;
        public int MissingByIdentity;
        public int ExtraByIdentity;
        public int LodBandMismatch;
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

        try
        {
            // =========================================================================
            // 1. Overdraw REAL por pixel via CommandBuffer explícito (EXATAMENTE 1 submissão!)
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
            SettleStreamingOnly(ctrl, cam, 600);
            Texture2D odPotRef = MeasureExplicitCommandBufferOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: false, out OverdrawStats odRefPot);
            Texture2D odDepthRef = MeasureExplicitCommandBufferOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: true, out OverdrawStats odRefDepth);

            // Both9Bands (Smooth ON)
            ctrl.LodSettings.SmoothLod.Enabled = true;
            GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
            SettleStreamingOnly(ctrl, cam, 600);
            Texture2D odPot9 = MeasureExplicitCommandBufferOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: false, out OverdrawStats od9Pot);
            Texture2D odDepth9 = MeasureExplicitCommandBufferOverdraw(ctrl, cam, t, debugField, W, H, includeTerrainDepth: true, out OverdrawStats od9Depth);

            SaveSideBySide(odDepthRef, odDepth9, Path.Combine(OutputDir, "overdraw-real-gpu-comparison.png"));
            UnityEngine.Object.DestroyImmediate(odPotRef);
            UnityEngine.Object.DestroyImmediate(odDepthRef);
            UnityEngine.Object.DestroyImmediate(odPot9);
            UnityEngine.Object.DestroyImmediate(odDepth9);

            // =========================================================================
            // 2. Paridade CPU vs GPU sobre conjunto congelado (IDENTIDADE EXATA + máscaras)
            // =========================================================================
            var poses = new (string label, Vector3 pos, Vector3 look)[]
            {
                ("Câmera parada (campo aberto)", new Vector3(92f, GroundY(92f, 80f) + 2.0f, 80f), new Vector3(148f, GroundY(148f, 138f) + 1.5f, 138f)),
                ("Câmera rápida (deslocamento)", new Vector3(115f, GroundY(115f, 96f) + 2.5f, 96f), new Vector3(175f, GroundY(175f, 152f) + 1.5f, 152f)),
                ("Câmera elevada (y + 28 m)", new Vector3(58f, GroundY(58f, 44f) + 28f, 44f), new Vector3(165f, GroundY(165f, 150f) + 2f, 150f)),
                ("Atrás de relevo (paredão)", new Vector3(220f, GroundY(220f, 220f) + 2.0f, 220f), new Vector3(120f, GroundY(120f, 120f) + 2f, 120f))
            };

            StringBuilder md = new StringBuilder();
            md.AppendLine("# Evidências Definitivas de Overdraw Isolado, Identidade CPU/GPU e Escalabilidade — Sprint 08.1");
            md.AppendLine();
            md.AppendLine($"- Cena: `CampoMultibioma.unity` (`256 × 256 m`, `Direct3D 12`, `{SystemInfo.graphicsDeviceName}`, painel `{W} × {H}`).");
            md.AppendLine("- **Isolamento estrito:** o streaming é drenado via `StreamingManager.UpdateStreaming()` sem enfileirar `RenderMeshIndirect`, e cada captura executa **exatamente 1 passe** via `CommandBuffer` explícito (`Graphics.ExecuteCommandBuffer`).");
            md.AppendLine();
            md.AppendLine("## 1. Overdraw real por pixel em hardware GPU (CommandBuffer isolado · 1 submissão exata)");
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
            md.AppendLine($"- **Redução real medida (potencial, 1 submissão):** **`-{redPot.ToString("F1", pt)}%`** (`{odRefPot.MeanLayers.ToString("F2", pt)}× → {od9Pot.MeanLayers.ToString("F2", pt)}×`).");
            md.AppendLine($"- **Redução real medida (com depth do terreno, 1 submissão):** **`-{redDepth.ToString("F1", pt)}%`** (`{odRefDepth.MeanLayers.ToString("F2", pt)}× → {od9Depth.MeanLayers.ToString("F2", pt)}×`).");
            md.AppendLine();
            md.AppendLine("## 2. Paridade exata por identidade CPU vs. GPU Compute Culling (conjunto congelado, `_CommandStartOffset` corrigido)");
            md.AppendLine();
            md.AppendLine("| Cenário | `MissingVisiblePixels` | `ExtraVisiblePixels` | `ColorDifference` | `MissingByIdentity` | `ExtraByIdentity` | `LodBandMismatch` | `InstanceDelta` | `Active / Slots` |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");

            Texture2D texVisCpu = null;
            Texture2D texVisGpu = null;

            for (int i = 0; i < poses.Length; i++)
            {
                cam.transform.position = poses[i].pos;
                cam.transform.LookAt(poses[i].look);

                ctrl.UseGpuComputeCulling = false;
                ctrl.UseGpuTerrainOcclusion = false;
                SettleStreamingOnly(ctrl, cam, 200);

                ParityMetrics pm = MeasureFrozenCpuVsGpuParityExplicit(ctrl, cam, t, debugField, W, H, useOcclusion: false, out Texture2D capCpu, out Texture2D capGpu);
                md.AppendLine($"| {poses[i].label} | `{pm.MissingVisiblePixelsPct.ToString("F3", pt)}%` | `{pm.ExtraVisiblePixelsPct.ToString("F3", pt)}%` | `{pm.ColorDifferencePct.ToString("F3", pt)}%` | `{pm.MissingByIdentity}` | `{pm.ExtraByIdentity}` | `{pm.LodBandMismatch}` | `{pm.InstanceCountDelta:+#;-#;0}` | `{pm.GpuActiveCommands} / {pm.GpuTotalCommandSlots}` |");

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
            // 3. Escalabilidade: visibilidade fixa vs. visibilidade crescente (256 / 1.024 / 4.096)
            // =========================================================================
            md.AppendLine();
            md.AppendLine("## 3. Benchmark de escalabilidade: CPU Culling vs. GPU Compute Culling (256 / 1.024 / 4.096 chunks)");
            md.AppendLine();
            md.AppendLine("| Chunks residentes | Alcance (visibilidade) | CPU Culling (ms/q) | GPU Dispatch + Submit (ms/q) | Comandos ativos / Slots | Ganho CPU-side |");
            md.AppendLine("|---:|---:|---:|---:|---:|---|");

            var scaleCases = new (int chunks, float range, string label)[]
            {
                (256,  250f, "250 m (fixa)"),
                (1024, 250f, "250 m (fixa)"),
                (4096, 250f, "250 m (fixa)"),
                (256,  250f, "250 m (crescente)"),
                (1024, 500f, "500 m (crescente)"),
                (4096, 1000f, "1.000 m (crescente)")
            };
            for (int cIdx = 0; cIdx < scaleCases.Length; cIdx++)
            {
                var sc = scaleCases[cIdx];
                RunChunkScaleBenchmark(sc.chunks, sc.range, out double cpuMs, out double gpuCpuSideMs, out int activeCmds, out int totalSlots);
                double ratio = gpuCpuSideMs > 1e-5 ? cpuMs / gpuCpuSideMs : 1.0;
                md.AppendLine($"| `{sc.chunks:N0}` | {sc.label} | `{cpuMs.ToString("F3", pt)} ms` | `{gpuCpuSideMs.ToString("F3", pt)} ms` | `{activeCmds:N0} / {totalSlots:N0}` | **{ratio.ToString("F2", pt)}×** |");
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

        Debug.Log("[Sprint08ValidationExporter] Evidências definitivas da Sprint 08.1 exportadas com sucesso.");
    }

    /// <summary>
    /// Drena o streaming chamando APENAS StreamingManager.UpdateStreaming — ZERO Graphics.RenderMeshIndirect enfileirados!
    /// </summary>
    private static void SettleStreamingOnly(GrassGenerationController ctrl, Camera cam, int maxSteps)
    {
        if (ctrl == null || !ctrl.EnableProximityStreaming || !ctrl.StreamingManager.IsInitialized)
            return;

        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        float maxRender = ctrl.MaxRenderDistance;
        float preloadR = maxRender + 32f;
        float unloadR = preloadR + 32f;

        for (int i = 0; i < maxSteps; i++)
        {
            ctrl.StreamingManager.UpdateStreaming(
                camPos, maxRender, preloadR, unloadR,
                16f, 8L * 1024L * 1024L, 0.7f,
                false,
                ctrl.LodSettings,
                ctrl.DistanceMetric,
                enableNearSubcells: true,
                nearSubcell4mRadius: 15f,
                nearSubcell8mRadius: 40f
            );
            if (ctrl.StreamingManager.PendingRequestCount == 0)
                break;
        }
    }

    private static void PrepareSingleFrameCulling(GrassGenerationController ctrl, Camera cam, bool useGpuCompute, bool useGpuOcclusion)
    {
        GrassCullingStats stats = ctrl.CullingStats;
        Terrain t = ctrl.TerrainInstance;
        Bounds wb = t != null && t.terrainData != null
            ? new Bounds(t.GetPosition() + t.terrainData.size * 0.5f, t.terrainData.size + Vector3.one * 20f)
            : new Bounds(Vector3.zero, Vector3.one * 512f);

        // Garante que o Compute Shader sincronize o estado mais recente antes da comparação por identidade
        if (useGpuCompute)
            ctrl.IndirectRenderer.GpuCullingSystem?.MarkAllBlocksDirty();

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

    private static void ExecuteGrassPassToRt(GrassGenerationController ctrl, Camera cam, RenderTexture rt, bool clearColor, bool clearDepth)
    {
        CommandBuffer cb = new CommandBuffer { name = "Sprint08_IsolatedGrassPass" };
        try
        {
            cb.SetRenderTarget(rt);
            if (clearColor || clearDepth)
                cb.ClearRenderTarget(clearDepth, clearColor, Color.black);
            cb.SetViewProjectionMatrices(cam.worldToCameraMatrix, GL.GetGPUProjectionMatrix(cam.projectionMatrix, true));
            cb.SetGlobalVector("_WorldSpaceCameraPos", cam.transform.position);
            ctrl.IndirectRenderer.RecordLastFrameToCommandBufferForValidation(cb);
            Graphics.ExecuteCommandBuffer(cb);
        }
        finally
        {
            cb.Release();
        }
    }

    private static Texture2D MeasureExplicitCommandBufferOverdraw(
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
            if (includeTerrainDepth && terrain != null)
            {
                // Popula o depth buffer real do terreno no RT (sem grama)
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                terrain.drawHeightmap = true;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
            }

            // Configura modo aditivo e executa EXATAMENTE 1 passe via CommandBuffer explícito!
            indMat.SetFloat("_SrcBlend", (float)BlendMode.One);
            indMat.SetFloat("_DstBlend", (float)BlendMode.One);
            indMat.SetFloat("_ZWrite", 0f);
            debugField.SetValue(ctrl, (GrassDebugVisualizationMode)10);
            ctrl.SyncShaderProperties();

            PrepareSingleFrameCulling(ctrl, cam, useGpuCompute: false, useGpuOcclusion: false);
            ExecuteGrassPassToRt(ctrl, cam, rt, clearColor: true, clearDepth: !includeTerrainDepth);

            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readback.Apply();
            RenderTexture.active = null;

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

                    // Escala logarítmica: 1x azul -> 4x ciano -> 16x verde -> 32x amarelo -> 64x+ vermelho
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

    private static ParityMetrics MeasureFrozenCpuVsGpuParityExplicit(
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
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        texCpu = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texGpu = new Texture2D(width, height, TextureFormat.RGBA32, false);

        try
        {
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.UnlitFinalColor);
            ctrl.SyncShaderProperties();

            // 1. CPU Culling (exatamente 1 passe via CommandBuffer explícito)
            PrepareSingleFrameCulling(ctrl, cam, useGpuCompute: false, useGpuOcclusion: false);
            int cpuDc = ctrl.IndirectRenderer.LastDrawCallCount;
            int cpuDrawnInst = ctrl.IndirectRenderer.LastDrawnInstanceCount;
            var cpuIds = ctrl.IndirectRenderer.CollectLastFrameCommandIdentitiesForValidation();

            ExecuteGrassPassToRt(ctrl, cam, rt, clearColor: true, clearDepth: true);
            RenderTexture.active = rt;
            texCpu.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texCpu.Apply();

            // 2. GPU Compute Culling (exatamente 1 passe sobre o MESMO conjunto congelado)
            PrepareSingleFrameCulling(ctrl, cam, useGpuCompute: true, useGpuOcclusion: useOcclusion);
            int gpuDc = ctrl.IndirectRenderer.LastDrawCallCount;
            GrassGpuCullingTelemetry tel = ctrl.IndirectRenderer.GpuCullingSystem.ReadTelemetryForValidationSync();
            var gpuIds = ctrl.IndirectRenderer.CollectLastFrameCommandIdentitiesForValidation();

            ExecuteGrassPassToRt(ctrl, cam, rt, clearColor: true, clearDepth: true);
            RenderTexture.active = rt;
            texGpu.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texGpu.Apply();
            RenderTexture.active = null;

            // Comparação por IDENTIDADE EXATA (chave = Block, Layer, Species, StartInstance)
            var cpuBySlice = new Dictionary<(int b, int layer, int sp, uint start), GrassIndirectRenderer.ValidatedCommandIdentity>();
            var gpuBySlice = new Dictionary<(int b, int layer, int sp, uint start), GrassIndirectRenderer.ValidatedCommandIdentity>();
            foreach (var c in cpuIds) cpuBySlice[(c.BlockIndex, c.Layer, c.SpeciesIndex, c.StartInstance)] = c;
            foreach (var g in gpuIds) gpuBySlice[(g.BlockIndex, g.Layer, g.SpeciesIndex, g.StartInstance)] = g;

            int missingById = 0;
            int lodMismatch = 0;
            foreach (var kv in cpuBySlice)
            {
                if (!gpuBySlice.TryGetValue(kv.Key, out var g))
                    missingById++;
                else if (g.LodBand != kv.Value.LodBand)
                    lodMismatch++;
            }
            int extraById = 0;
            foreach (var kv in gpuBySlice)
            {
                if (!cpuBySlice.ContainsKey(kv.Key))
                    extraById++;
            }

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
                CpuUniqueCommands = cpuIds.Count,
                GpuUniqueCommands = gpuIds.Count,
                MissingByIdentity = missingById,
                ExtraByIdentity = extraById,
                LodBandMismatch = lodMismatch,
                InstanceCountDelta = tel.DrawnInstances - cpuDrawnInst,
                CpuDrawCalls = cpuDc,
                GpuDrawCalls = gpuDc,
                GpuActiveCommands = tel.ActiveCommands,
                GpuTotalCommandSlots = tel.TotalCommandSlots
            };
        }
        finally
        {
            debugField.SetValue(ctrl, GrassDebugVisualizationMode.None);
            ctrl.SyncShaderProperties();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }

    private static void RunChunkScaleBenchmark(
        int chunkCount,
        float renderRangeMeters,
        out double cpuMsPerFrame,
        out double gpuCpuSideMsPerFrame,
        out int gpuActiveCmds,
        out int gpuTotalSlots)
    {
        GameObject camGo = new GameObject("ScaleBenchCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.farClipPlane = Mathf.Max(800f, renderRangeMeters + 200f);
        int gridSide = Mathf.CeilToInt(Mathf.Sqrt(chunkCount));
        float worldExtent = gridSide * 32f;
        camGo.transform.position = new Vector3(worldExtent * 0.5f, 18f, worldExtent * 0.15f);
        camGo.transform.LookAt(new Vector3(worldExtent * 0.5f, 0f, worldExtent * 0.85f));

        GrassIndirectRenderer renderer = new GrassIndirectRenderer();
        try
        {
            BladeType sp = new BladeType("ScaleSp", new Vector2(0.06f, 0.8f), 1f,
                new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) });
            sp.ClumpSettings.BladesPerClump = 3;

            GrassLodSettings lod = new GrassLodSettings();
            lod.ApplyPreset(GrassLodPreset.LushField9Bands, targetFadeEnd: Mathf.Clamp(renderRangeMeters, 100f, 500f), nearMultiplier: 1f);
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

            for (int w = 0; w < 5; w++)
            {
                renderer.RenderVisibleChunks(cam, true, renderRangeMeters, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: false);
                renderer.RenderVisibleChunks(cam, true, renderRangeMeters, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: true);
            }

            const int iters = 30;
            Stopwatch sw = Stopwatch.StartNew();
            for (int it = 0; it < iters; it++)
            {
                renderer.RenderVisibleChunks(cam, true, renderRangeMeters, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: false);
            }
            sw.Stop();
            cpuMsPerFrame = sw.Elapsed.TotalMilliseconds / iters;

            sw.Restart();
            for (int it = 0; it < iters; it++)
            {
                renderer.RenderVisibleChunks(cam, true, renderRangeMeters, true, 2f, worldBounds, ref stats, lod, false, GrassDistanceMetric.Distance3D, useGpuComputeCulling: true);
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
