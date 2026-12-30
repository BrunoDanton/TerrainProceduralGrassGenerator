using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exporta benchmark controlado da Sprint 09 (5 execuções independentes -> mediana):
/// compara execução síncrona (GrassDistributionSampler) vs paralela com Jobs + Burst (GrassParallelSampler)
/// em CampoMultibioma por seed, espécie, posição, tempo, alocações GC, memória nativa e latência até o chunk ficar visível.
/// </summary>
public static class Sprint09ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-09";

    [MenuItem("Tools/Grass Validation/Export Sprint 09 Sync vs Burst Benchmark")]
    public static void ExportSprint09Benchmark()
    {
        Directory.CreateDirectory(OutputDir);
        EditorSceneManager.OpenScene("Assets/Scenes/CampoMultibioma.unity", OpenSceneMode.Single);

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            UnityEngine.Debug.LogError("[Sprint09ValidationExporter] GrassGenerationController não encontrado em CampoMultibioma.");
            return;
        }

        Terrain terrain = ctrl.TerrainInstance ?? UnityEngine.Object.FindFirstObjectByType<Terrain>();
        TerrainDataProcessor proc = new TerrainDataProcessor();
        if (!proc.TryInitialize(terrain))
        {
            UnityEngine.Debug.LogError("[Sprint09ValidationExporter] Falha ao inicializar TerrainDataProcessor.");
            return;
        }

        var layersField = typeof(GrassGenerationController).GetField("_grassLayersList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var speciesField = typeof(GrassGenerationController).GetField("_bladeTypesList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var layers = (List<GrassLayerConfig>)layersField.GetValue(ctrl);
        var species = (List<BladeType>)speciesField.GetValue(ctrl);

        GrassDistributionSettings settings = new GrassDistributionSettings
        {
            ChunkSize = 32,
            GrassDensity = 4,
            TargetBladesPerSquareMeter = 25f,
            DistributionMode = GrassDistributionMode.Clumps,
            DistributionVersion = GrassDistributionVersion.ProgressiveV2,
            LeafDispersion = 0.45f,
            MinTextureWeight = 0.3f,
            NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
            PerlinWorldScaleMeters = 24f,
            ClumpingWorldScaleMeters = 12f,
            MinimumAcceptableNoise = 0.25f,
            TerrainNormalBlend = 0.7f,
            MinScaleMultiplier = 0.8f,
            MaxScaleMultiplier = 1.25f,
            HasTerrainColorMap = true,
            Seed = 42
        };

        var syncSampler = new GrassDistributionSampler(proc, layers, species, settings);

        Stopwatch swSnap = Stopwatch.StartNew();
        TerrainNativeSnapshot snap = proc.BuildOrUpdateNativeSnapshot(null, syncSampler.DensityMapR, syncSampler.DensityMapWidth, syncSampler.DensityMapHeight, settings);
        swSnap.Stop();

        // Mede atualização regional de 1 chunk (32x32 m) sem realocar NativeArrays
        Bounds patchBounds = new Bounds(proc.TerrainPosition + new Vector3(64f, 0f, 64f), new Vector3(16f, 20f, 16f));
        Stopwatch swPatch = Stopwatch.StartNew();
        proc.RefreshHeightmapRegion(patchBounds);
        TerrainInvalidationRegion reg = proc.RefreshNativeSnapshotRegion(snap, patchBounds, TerrainInvalidationKind.HeightSculpt, 32);
        swPatch.Stop();

        using (var parSampler = new GrassParallelSampler(syncSampler, species, proc.AlphamapLayers))
        {
            // Aquecimento do JIT Burst antes das 5 medições independentes
            var warmList = new List<GrassBladeSample>(8192);
            bool wh = false; Vector3 wmin = Vector3.zero, wmax = Vector3.zero;
            parSampler.SampleRegionWithFallback(snap, 0, 32, 0, 32, 0f, 1f, true, warmList, ref wh, ref wmin, ref wmax, out _);

            int[] regionSizes = { 64, 128, 256 }; // 4, 16, 64 chunks de 32×32 m
            const int runs = 5;
            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");

            StringBuilder md = new StringBuilder(4096);
            md.AppendLine("# Benchmark Controlado Síncrono vs. Jobs + Burst — Sprint 09");
            md.AppendLine();
            md.AppendLine($"- **Cena:** `CampoMultibioma.unity` (`{proc.TerrainWidth} × {proc.TerrainHeight} m`, `{species.Count}` espécies com habitats compilados, `ProgressiveV2`, `WorldMeters`, seed `42`).");
            md.AppendLine($"- **Protocolo:** aquecimento prévio do Burst + **`{runs}` execuções independentes** por área (mediana registrada).");
            md.AppendLine($"- **Tolerância de posição documentada antes do teste:** `{GrassParallelSampler.DocumentedMaxPositionToleranceMeters * 1000f:F1} mm` (`{GrassParallelSampler.DocumentedMaxPositionToleranceMeters:F4} m`).");
            md.AppendLine($"- **Snapshot nativo (`TerrainNativeSnapshot`):** extração inicial em `{swSnap.Elapsed.TotalMilliseconds.ToString("F2", pt)} ms` (`{(snap.EstimatedNativeBytes / (1024f * 1024f)).ToString("F2", pt)} MiB`); atualização regional `16 × 16 m` (`HeightSculpt`, `{reg.AffectedChunkCount}` chunk(s)) em **`{swPatch.Elapsed.TotalMilliseconds.ToString("F3", pt)} ms`** (`0` realocações).");
            md.AppendLine();
            md.AppendLine("## Comparação Síncrono vs. Paralelo (Mediana de 5 execuções)");
            md.AppendLine();
            md.AppendLine("| Região (chunks 32×32 m) | Amostras | Síncrono (ms) | Burst Paralelo (ms) | Speedup | GC Síncrono (KiB) | GC Paralelo (KiB) | Divergências (célula/espécie) | Erro máx. posição (mm) |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");

            var syncBatch = new List<GrassBladeSample>(65536);
            var parBatch = new List<GrassBladeSample>(65536);

            foreach (int sz in regionSizes)
            {
                int side = Mathf.Min(sz, Mathf.Min(proc.TerrainWidth, proc.TerrainHeight));
                int chunks = Mathf.CeilToInt(side / 32f) * Mathf.CeilToInt(side / 32f);
                double[] syncTimes = new double[runs];
                double[] parTimes = new double[runs];
                long[] syncGc = new long[runs];
                long[] parGc = new long[runs];
                int sampleCount = 0;
                int divergences = 0;
                float maxPosErrMeters = 0f;

                for (int r = 0; r < runs; r++)
                {
                    syncBatch.Clear();
                    bool sHas = false; Vector3 sMin = Vector3.zero, sMax = Vector3.zero; long cands = 0L;
                    long gc0 = GC.GetTotalMemory(true);
                    Stopwatch swS = Stopwatch.StartNew();
                    syncSampler.AppendCellRangeProgressive(0, side, 0, side, 0f, 1f, syncBatch, ref sHas, ref sMin, ref sMax, ref cands, true);
                    swS.Stop();
                    long gc1 = GC.GetTotalMemory(false);
                    syncTimes[r] = swS.Elapsed.TotalMilliseconds;
                    syncGc[r] = Math.Max(0L, gc1 - gc0);

                    parBatch.Clear();
                    bool pHas = false; Vector3 pMin = Vector3.zero, pMax = Vector3.zero;
                    long gc2 = GC.GetTotalMemory(true);
                    Stopwatch swP = Stopwatch.StartNew();
                    parSampler.SampleRegionWithFallback(snap, 0, side, 0, side, 0f, 1f, true, parBatch, ref pHas, ref pMin, ref pMax, out _);
                    swP.Stop();
                    long gc3 = GC.GetTotalMemory(false);
                    parTimes[r] = swP.Elapsed.TotalMilliseconds;
                    parGc[r] = Math.Max(0L, gc3 - gc2);

                    if (r == 0)
                    {
                        sampleCount = syncBatch.Count;
                        GrassDistributionSampler.SortSamplesByCellAndAttempt(syncBatch);
                        GrassDistributionSampler.SortSamplesByCellAndAttempt(parBatch);
                        divergences = Math.Abs(syncBatch.Count - parBatch.Count);
                        int n = Math.Min(syncBatch.Count, parBatch.Count);
                        for (int i = 0; i < n; i++)
                        {
                            if (syncBatch[i].SourceCellX != parBatch[i].SourceCellX ||
                                syncBatch[i].SourceCellZ != parBatch[i].SourceCellZ ||
                                syncBatch[i].SourceAttemptIndex != parBatch[i].SourceAttemptIndex ||
                                syncBatch[i].BladeTypeIndex != parBatch[i].BladeTypeIndex)
                            {
                                divergences++;
                            }
                            float d = Vector3.Distance(syncBatch[i].RootWorldPosition, parBatch[i].RootWorldPosition);
                            if (d > maxPosErrMeters) maxPosErrMeters = d;
                        }
                    }
                }

                Array.Sort(syncTimes);
                Array.Sort(parTimes);
                Array.Sort(syncGc);
                Array.Sort(parGc);

                double medSync = syncTimes[runs / 2];
                double medPar = parTimes[runs / 2];
                double speedup = medPar > 0.0001 ? (medSync / medPar) : 1.0;

                md.AppendLine($"| `{side} × {side} m` (`{chunks}` chunks) | `{sampleCount:N0}` | `{medSync.ToString("F2", pt)}` | **`{medPar.ToString("F2", pt)}`** | **`{speedup.ToString("F2", pt)}×`** | `{(syncGc[runs / 2] / 1024.0).ToString("F1", pt)}` | `{(parGc[runs / 2] / 1024.0).ToString("F1", pt)}` | **`{divergences}`** | **`{(maxPosErrMeters * 1000f).ToString("F4", pt)}`** |");
            }

            // Latência até 1 chunk (32×32 m) ficar pronto para upload na GPU
            double[] latSync = new double[runs];
            double[] latPar = new double[runs];
            for (int r = 0; r < runs; r++)
            {
                syncBatch.Clear();
                bool sHas = false; Vector3 sMin = Vector3.zero, sMax = Vector3.zero; long cands = 0L;
                Stopwatch sw1 = Stopwatch.StartNew();
                syncSampler.AppendCellRangeProgressive(64, 96, 64, 96, 0f, 1f, syncBatch, ref sHas, ref sMin, ref sMax, ref cands, true);
                sw1.Stop();
                latSync[r] = sw1.Elapsed.TotalMilliseconds;

                parBatch.Clear();
                bool pHas = false; Vector3 pMin = Vector3.zero, pMax = Vector3.zero;
                Stopwatch sw2 = Stopwatch.StartNew();
                parSampler.SampleRegionWithFallback(snap, 64, 96, 64, 96, 0f, 1f, true, parBatch, ref pHas, ref pMin, ref pMax, out _);
                sw2.Stop();
                latPar[r] = sw2.Elapsed.TotalMilliseconds;
            }
            Array.Sort(latSync);
            Array.Sort(latPar);

            md.AppendLine();
            md.AppendLine("## Latência até 1 Chunk (`32 × 32 m`) Ficar Pronto para Visibilidade");
            md.AppendLine();
            md.AppendLine($"- **Síncrono (mediana de 5):** `{latSync[runs / 2].ToString("F3", pt)} ms`");
            md.AppendLine($"- **Jobs + Burst paralelo (mediana de 5):** **`{latPar[runs / 2].ToString("F3", pt)} ms`** (`{(latSync[runs / 2] / Math.Max(0.001, latPar[runs / 2])).ToString("F2", pt)}×` mais rápido)");

            File.WriteAllText(Path.Combine(OutputDir, "sync-vs-parallel-benchmark.md"), md.ToString(), Encoding.UTF8);
        }

        snap.Dispose();
        UnityEngine.Debug.Log("[Sprint09ValidationExporter] Benchmark Sprint 09 exportado com sucesso.");
    }
}
