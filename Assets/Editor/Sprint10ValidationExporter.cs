using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exporta o protocolo oficial da Sprint 10 (1 volta de aquecimento + 5 voltas medidas em CampoMultibioma,
/// esvaziando a fila no mesmo ponto ao fim de cada volta) com a mesma câmera e seed:
/// registra fila máxima, chunks residentes, memória estabilizada, blocos GPU, jobs assíncronos,
/// respostas obsoletas descartadas e latência ponta a ponta P50/P95 (solicitação -> commit GPU).
/// </summary>
public static class Sprint10ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-10";

    [MenuItem("Tools/Grass Validation/Export Sprint 10 Multi-Lap Async Streaming Protocol")]
    public static void ExportSprint10MultiLapProtocol()
    {
        Directory.CreateDirectory(OutputDir);
        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            UnityEngine.Debug.LogError("[Sprint10ValidationExporter] GrassGenerationController não encontrado em CampoMultibioma.");
            return;
        }

        Camera cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            GameObject camGo = new GameObject("Sprint10_LapCam");
            cam = camGo.AddComponent<Camera>();
        }
        cam.farClipPlane = 400f;
        ctrl.SetReferenceCamera(cam);

        Terrain t = ctrl.TerrainInstance ?? UnityEngine.Object.FindFirstObjectByType<Terrain>();
        float GroundY(float x, float z) => t != null ? t.GetPosition().y + t.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        // Gera em modo Indireto + Streaming Assíncrono Jobs/Burst com a seed da cena
        GrassValidationCourse.ApplyLodBenchmarkRegime(ctrl, GrassLodBenchmarkRegime.Both9Bands);
        GrassStreamingManager sm = ctrl.StreamingManager;
        GrassIndirectRenderer ir = ctrl.IndirectRenderer;

        Vector3[] waypoints =
        {
            new Vector3(48f, 0f, 48f),
            new Vector3(192f, 0f, 48f),
            new Vector3(192f, 0f, 192f),
            new Vector3(48f, 0f, 192f),
            new Vector3(48f, 0f, 48f) // retorna exatamente ao mesmo ponto para drenar a fila ao fim da volta
        };

        const int totalLaps = 6; // Volta 0 = aquecimento, Voltas 1..5 = medidas
        const int stepsPerEdge = 24;
        float drawR = ctrl.MaxRenderDistance;
        float preloadR = ctrl.StreamingPreloadRadius;
        float unloadR = ctrl.StreamingUnloadRadius;
        const float maxUploadMiB = 4f;
        long maxUploadBytes = (long)(maxUploadMiB * 1024f * 1024f);
        const float maxBuildMs = 2f;

        CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo inv = CultureInfo.InvariantCulture;

        StringBuilder csv = new StringBuilder(2048);
        csv.AppendLine("lap,is_warmup,steps,drain_steps,queue_peak,resident_chunks,active_subcells,own_mib,gpu_blocks,async_completed,stale_discarded,e2e_p50_ms,e2e_p95_ms,build_p95_ms,peak_temp_native_kib,queue_p95_ms,sampling_p95_ms,upload_p95_ms");

        StringBuilder md = new StringBuilder(4096);
        md.AppendLine("# Protocolo de 1 Volta de Aquecimento + 5 Voltas Medidas — Sprint 10");
        md.AppendLine();
        md.AppendLine($"- **Cena:** `CampoMultibioma.unity` (`Both9Bands`, `Streaming Assíncrono Jobs + Burst = {sm.IsAsyncBurstEnabled}`, `Orçamento = {ctrl.MemoryBudgetMiB:F0} MiB`, `Limite CPU = {maxBuildMs:F1} ms/quadro`, `Upload = {maxUploadMiB:F1} MiB/quadro`).");
        md.AppendLine("- **Percurso fechado determinístico:** `(48, 48) → (192, 48) → (192, 192) → (48, 192) → (48, 48)` (`96` passos de deslocamento + drenagem completa da fila em `(48, 48)` ao final de cada volta).");
        md.AppendLine();
        md.AppendLine("## Resultados por Volta");
        md.AppendLine();
        md.AppendLine("| Volta | Tipo | Fila máx. | Passos p/ drenar | Chunks residentes | Subcélulas | Memória própria (MiB) | Blocos GPU | Jobs Burst | Obsoletos descartados | Latência ponta a ponta P50 / P95 (ms) | Build CPU P95 (ms) |");
        md.AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

        var lapBuildP95List = new List<float>(6);
        var lapMemList = new List<float>(6);
        var lapE2eP95List = new List<float>(6);
        var lapQueuePeakList = new List<int>(6);

        for (int lap = 0; lap < totalLaps; lap++)
        {
            sm.ResetEndToEndLatencyStats();
            int completedBefore = sm.AsyncJobsCompletedTotal;
            int staleBefore = sm.DiscardedStaleJobCount;
            int queuePeak = 0;
            int steps = 0;
            var buildSamples = new List<float>(256);

            for (int e = 0; e < waypoints.Length - 1; e++)
            {
                Vector3 a = waypoints[e];
                Vector3 b = waypoints[e + 1];
                for (int s = 0; s < stepsPerEdge; s++)
                {
                    float tNorm = s / (float)stepsPerEdge;
                    Vector3 p = Vector3.Lerp(a, b, tNorm);
                    p.y = GroundY(p.x, p.z) + 2.2f;
                    cam.transform.position = p;
                    Vector3 dir = (b - a).normalized;
                    if (dir.sqrMagnitude > 1e-4f)
                        cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

                    sm.UpdateStreaming(
                        p, drawR, preloadR, unloadR, maxBuildMs, maxUploadBytes,
                        0.7f, false, ctrl.LodSettings, ctrl.DistanceMetric, true, 15f, 40f,
                        cam.transform.forward, dir * 12f);

                    if (sm.PendingRequestCount > queuePeak) queuePeak = sm.PendingRequestCount;
                    buildSamples.Add(sm.LastFrameBuildMs);
                    steps++;
                }
            }

            // Drena completamente a fila no ponto final (48, 48) ao término da volta
            Vector3 endPt = waypoints[waypoints.Length - 1];
            endPt.y = GroundY(endPt.x, endPt.z) + 2.2f;
            cam.transform.position = endPt;
            int drainSteps = 0;
            while (sm.PendingRequestCount > 0 && drainSteps < 600)
            {
                sm.UpdateStreaming(
                    endPt, drawR, preloadR, unloadR, maxBuildMs, maxUploadBytes,
                    0.7f, false, ctrl.LodSettings, ctrl.DistanceMetric, true, 15f, 40f);
                if (sm.PendingRequestCount > queuePeak) queuePeak = sm.PendingRequestCount;
                buildSamples.Add(sm.LastFrameBuildMs);
                drainSteps++;
            }

            buildSamples.Sort();
            float buildP95 = buildSamples.Count > 0
                ? buildSamples[Mathf.Clamp((int)Math.Ceiling(0.95 * buildSamples.Count) - 1, 0, buildSamples.Count - 1)]
                : 0f;

            sm.GetDetailedLatencyPercentiles(
                out float qP50, out float qP95,
                out float sP50, out float sP95,
                out float uP50, out float uP95,
                out float e2eP50, out float e2eP95);
            float ownMiB = ir.TotalTrackedBudgetBytes / (1024f * 1024f);
            int lapCompleted = sm.AsyncJobsCompletedTotal - completedBefore;
            int lapStale = sm.DiscardedStaleJobCount - staleBefore;
            float tempKiB = sm.PeakTempNativeBytes / 1024f;

            lapBuildP95List.Add(buildP95);
            lapMemList.Add(ownMiB);
            lapE2eP95List.Add(e2eP95);
            lapQueuePeakList.Add(queuePeak);

            csv.AppendFormat(
                inv,
                "{0},{1},{2},{3},{4},{5},{6},{7:F2},{8},{9},{10},{11:F2},{12:F2},{13:F2},{14:F1},{15:F2},{16:F2},{17:F2}\n",
                lap, lap == 0 ? 1 : 0, steps, drainSteps, queuePeak,
                sm.ResidentChunkCount, sm.ActiveNearSubcellCount, ownMiB, ir.BlockCount,
                lapCompleted, lapStale, e2eP50, e2eP95, buildP95, tempKiB, qP95, sP95, uP95);

            string tipo = lap == 0 ? "Aquecimento" : $"Medida #{lap}";
            md.AppendLine($"| `{lap}` | {tipo} | `{queuePeak}` | `{drainSteps}` | `{sm.ResidentChunkCount}` | `{sm.ActiveNearSubcellCount}` | **`{ownMiB.ToString("F2", pt)}`** | `{ir.BlockCount}` | `{lapCompleted}` | `{lapStale}` | **`{e2eP50.ToString("F2", pt)} / {e2eP95.ToString("F2", pt)}`** | `{buildP95.ToString("F2", pt)}` |");
        }

        // Gráfico ASCII de estabilidade por volta (Memória própria + Latência P95)
        md.AppendLine();
        md.AppendLine("## Estabilidade de Memória e Latência por Volta");
        md.AppendLine();
        md.AppendLine("```text");
        md.AppendLine("Volta          Memória própria (MiB)               Latência ponta a ponta P95 (ms)");
        for (int lap = 0; lap < totalLaps; lap++)
        {
            string lbl = lap == 0 ? "0 (Warmup)" : $"{lap} (Medida)";
            int memBars = Mathf.Clamp(Mathf.RoundToInt(lapMemList[lap] * 2f), 1, 24);
            int latBars = Mathf.Clamp(Mathf.RoundToInt(lapE2eP95List[lap] * 0.5f), 1, 24);
            md.AppendLine($"{lbl,-12}  {new string('█', memBars),-24} {lapMemList[lap],5:F2} MiB   {new string('▓', latBars),-24} {lapE2eP95List[lap],6:F2} ms  (fila máx: {lapQueuePeakList[lap]})");
        }
        md.AppendLine("```");

        File.WriteAllText(Path.Combine(OutputDir, "multi-lap-streaming.csv"), csv.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(OutputDir, "multi-lap-report.md"), md.ToString(), Encoding.UTF8);

        sm.Reset();
        UnityEngine.Debug.Log("[Sprint10ValidationExporter] Protocolo de 1+5 voltas da Sprint 10 exportado com sucesso.");
    }
}
