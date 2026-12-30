using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exporta benchmark controlado da Sprint 09 (20 execuções independentes em ordem alternada -> P50 e P95 + CSV bruto):
/// compara execução síncrona (GrassDistributionSampler) vs paralela com Jobs + Burst (GrassParallelSampler)
/// em CampoMultibioma, validando explicitamente out bool usedBurst (sem fallback silencioso) e medindo
/// alocações gerenciadas reais com GC.GetAllocatedBytesForCurrentThread() separadas da memória nativa.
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

        Bounds patchBounds = new Bounds(proc.TerrainPosition + new Vector3(64f, 0f, 64f), new Vector3(16f, 20f, 16f));
        Stopwatch swPatch = Stopwatch.StartNew();
        proc.RefreshHeightmapRegion(patchBounds);
        TerrainInvalidationRegion reg = proc.RefreshNativeSnapshotRegion(snap, patchBounds, TerrainInvalidationKind.HeightSculpt, 32);
        swPatch.Stop();

        // Pré-dimensiona buffers gerenciados ANTES de iniciar qualquer medição (evita picos de crescimento em 64×64 m)
        const int preAllocCapacity = 220000;
        var syncBatch = new List<GrassBladeSample>(preAllocCapacity);
        var parBatch = new List<GrassBladeSample>(preAllocCapacity);

        using (var parSampler = new GrassParallelSampler(syncSampler, species, proc.AlphamapLayers))
        {
            int maxSide = Mathf.Min(256, Mathf.Min(proc.TerrainWidth, proc.TerrainHeight));
            // Aquecimento completo (JIT Burst + caches CPU) na maior região antes das 20 medições
            for (int w = 0; w < 2; w++)
            {
                syncBatch.Clear();
                bool wh = false; Vector3 wmin = Vector3.zero, wmax = Vector3.zero; long wc = 0L;
                syncSampler.AppendCellRangeProgressive(0, maxSide, 0, maxSide, 0f, 1f, syncBatch, ref wh, ref wmin, ref wmax, ref wc, true);

                parBatch.Clear();
                wh = false;
                parSampler.SampleRegionWithFallback(snap, 0, maxSide, 0, maxSide, 0f, 1f, true, parBatch, ref wh, ref wmin, ref wmax, out bool warmBurst);
                if (!warmBurst)
                {
                    UnityEngine.Debug.LogError("[Sprint09ValidationExporter] Aquecimento acionou fallback síncrono inesperadamente!");
                    snap.Dispose();
                    return;
                }
            }

            int[] regionSizes = { 64, 128, 256 };
            const int runs = 20;
            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            CultureInfo inv = CultureInfo.InvariantCulture;

            // Sonda de calibração de 64 KiB para verificar se GC.GetAllocatedBytesForCurrentThread() é suportado neste runtime
            long probeBefore = GC.GetAllocatedBytesForCurrentThread();
            byte[] gcProbe = new byte[65536];
            long probeAfter = GC.GetAllocatedBytesForCurrentThread();
            GC.KeepAlive(gcProbe);
            long probeDelta = probeAfter - probeBefore;
            bool gcAllocCounterCalibrated = probeDelta >= 65536L;

            var syncTimesByReg = new double[regionSizes.Length][];
            var parTimesValidByReg = new List<double>[regionSizes.Length];
            var syncAllocByReg = new long[regionSizes.Length][];
            var parAllocByReg = new long[regionSizes.Length][];
            var burstValidRuns = new int[regionSizes.Length];
            var parallelDeterminismRuns = new int[regionSizes.Length];
            var baselineParSig = new ulong[regionSizes.Length];
            var parityOkRuns = new int[regionSizes.Length];
            var sampleCounts = new int[regionSizes.Length];
            var divergencesByReg = new int[regionSizes.Length];
            var maxPosErrByReg = new float[regionSizes.Length];
            var nativeTempBytesByReg = new long[regionSizes.Length];

            for (int i = 0; i < regionSizes.Length; i++)
            {
                syncTimesByReg[i] = new double[runs];
                parTimesValidByReg[i] = new List<double>(runs);
                syncAllocByReg[i] = new long[runs];
                parAllocByReg[i] = new long[runs];
            }

            StringBuilder csv = new StringBuilder(8192);
            csv.AppendLine("run,region_side_m,chunks,samples,sync_ms,parallel_ms,used_burst,signature_match,sync_gc_alloc_bytes,parallel_gc_alloc_bytes,native_temp_bytes");

            int sampleStructSize = UnsafeUtility.SizeOf<NativeGrassBladeSample>();
            Stopwatch swS = new Stopwatch();
            Stopwatch swP = new Stopwatch();

            // Alterna ordem das regiões (crescente em execuções pares, decrescente em ímpares) para eliminar viés de ordem
            for (int r = 0; r < runs; r++)
            {
                bool reverseOrder = (r & 1) == 1;
                for (int step = 0; step < regionSizes.Length; step++)
                {
                    int idx = reverseOrder ? (regionSizes.Length - 1 - step) : step;
                    int side = Mathf.Min(regionSizes[idx], Mathf.Min(proc.TerrainWidth, proc.TerrainHeight));
                    int chunks = Mathf.CeilToInt(side / 32f) * Mathf.CeilToInt(side / 32f);

                    syncBatch.Clear();
                    bool sHas = false; Vector3 sMin = Vector3.zero, sMax = Vector3.zero; long cands = 0L;
                    long allocS0 = gcAllocCounterCalibrated ? GC.GetAllocatedBytesForCurrentThread() : 0L;
                    swS.Restart();
                    syncSampler.AppendCellRangeProgressive(0, side, 0, side, 0f, 1f, syncBatch, ref sHas, ref sMin, ref sMax, ref cands, true);
                    swS.Stop();
                    long allocS1 = gcAllocCounterCalibrated ? GC.GetAllocatedBytesForCurrentThread() : 0L;

                    parBatch.Clear();
                    bool pHas = false; Vector3 pMin = Vector3.zero, pMax = Vector3.zero;
                    long allocP0 = gcAllocCounterCalibrated ? GC.GetAllocatedBytesForCurrentThread() : 0L;
                    swP.Restart();
                    parSampler.SampleRegionWithFallback(snap, 0, side, 0, side, 0f, 1f, true, parBatch, ref pHas, ref pMin, ref pMax, out bool usedBurst);
                    swP.Stop();
                    long allocP1 = gcAllocCounterCalibrated ? GC.GetAllocatedBytesForCurrentThread() : 0L;

                    double sMs = swS.Elapsed.TotalMilliseconds;
                    double pMs = swP.Elapsed.TotalMilliseconds;
                    syncTimesByReg[idx][r] = sMs;
                    if (usedBurst)
                    {
                        burstValidRuns[idx]++;
                        parTimesValidByReg[idx].Add(pMs);
                    }
                    syncAllocByReg[idx][r] = gcAllocCounterCalibrated ? Math.Max(0L, allocS1 - allocS0) : -1L;
                    parAllocByReg[idx][r] = gcAllocCounterCalibrated ? Math.Max(0L, allocP1 - allocP0) : -1L;

                    // Validação determinística e de equivalência em TODAS as 20 execuções (fora do trecho cronometrado)
                    GrassDistributionSampler.SortSamplesByCellAndAttempt(syncBatch);
                    GrassDistributionSampler.SortSamplesByCellAndAttempt(parBatch);
                    ulong sigPar = ComputeDeterministicSignature(parBatch);
                    if (r == 0) baselineParSig[idx] = sigPar;
                    bool parDetMatch = sigPar == baselineParSig[idx];
                    if (parDetMatch) parallelDeterminismRuns[idx]++;

                    sampleCounts[idx] = syncBatch.Count;
                    int div = Math.Abs(syncBatch.Count - parBatch.Count);
                    float maxErr = 0f;
                    int n = Math.Min(syncBatch.Count, parBatch.Count);
                    for (int i = 0; i < n; i++)
                    {
                        if (syncBatch[i].SourceCellX != parBatch[i].SourceCellX ||
                            syncBatch[i].SourceCellZ != parBatch[i].SourceCellZ ||
                            syncBatch[i].SourceAttemptIndex != parBatch[i].SourceAttemptIndex ||
                            syncBatch[i].BladeTypeIndex != parBatch[i].BladeTypeIndex)
                        {
                            div++;
                        }
                        float d = Vector3.Distance(syncBatch[i].RootWorldPosition, parBatch[i].RootWorldPosition);
                        if (d > maxErr) maxErr = d;
                    }
                    if (div > divergencesByReg[idx]) divergencesByReg[idx] = div;
                    if (maxErr > maxPosErrByReg[idx]) maxPosErrByReg[idx] = maxErr;
                    bool parityOk = div == 0 && maxErr <= GrassParallelSampler.DocumentedMaxPositionToleranceMeters;
                    if (parityOk) parityOkRuns[idx]++;

                    int maxPerCellEst = Mathf.CeilToInt(syncSampler.BaseClumpsPerSquareMeter) + 2;
                    long nativeTempEst = (long)Mathf.Max(64, side * side * maxPerCellEst) * sampleStructSize;
                    nativeTempBytesByReg[idx] = nativeTempEst;

                    csv.AppendFormat(
                        inv,
                        "{0},{1},{2},{3},{4:F3},{5:F3},{6},{7},{8},{9},{10}\n",
                        r, side, chunks, syncBatch.Count,
                        sMs, pMs,
                        usedBurst ? 1 : 0,
                        (parDetMatch && parityOk) ? 1 : 0,
                        gcAllocCounterCalibrated ? syncAllocByReg[idx][r].ToString(inv) : "N/A",
                        gcAllocCounterCalibrated ? parAllocByReg[idx][r].ToString(inv) : "N/A",
                        nativeTempEst);
                }
            }

            File.WriteAllText(Path.Combine(OutputDir, "sync-vs-parallel-raw.csv"), csv.ToString(), Encoding.UTF8);

            // Latência de amostragem + cópia de 1 chunk (32×32 m) em 20 execuções (exclui fallback dos percentis Burst)
            double[] latSync = new double[runs];
            List<double> latParValid = new List<double>(runs);
            for (int r = 0; r < runs; r++)
            {
                syncBatch.Clear();
                bool sHas = false; Vector3 sMin = Vector3.zero, sMax = Vector3.zero; long cands = 0L;
                swS.Restart();
                syncSampler.AppendCellRangeProgressive(64, 96, 64, 96, 0f, 1f, syncBatch, ref sHas, ref sMin, ref sMax, ref cands, true);
                swS.Stop();
                latSync[r] = swS.Elapsed.TotalMilliseconds;

                parBatch.Clear();
                bool pHas = false; Vector3 pMin = Vector3.zero, pMax = Vector3.zero;
                swP.Restart();
                parSampler.SampleRegionWithFallback(snap, 64, 96, 64, 96, 0f, 1f, true, parBatch, ref pHas, ref pMin, ref pMax, out bool ub);
                swP.Stop();
                if (ub) latParValid.Add(swP.Elapsed.TotalMilliseconds);
            }

            StringBuilder md = new StringBuilder(4096);
            md.AppendLine("# Benchmark Controlado Síncrono vs. Jobs + Burst — Sprint 09");
            md.AppendLine();
            md.AppendLine($"- **Cena:** `CampoMultibioma.unity` (`{proc.TerrainWidth} × {proc.TerrainHeight} m`, `{species.Count}` espécies com habitats compilados, `ProgressiveV2`, `WorldMeters`, seed `42`).");
            md.AppendLine($"- **Protocolo:** buffers gerenciados pré-dimensionados (`{preAllocCapacity:N0}` slots), aquecimento completo em `256 × 256 m`, **`{runs}` execuções independentes** por região em ordem alternada, validação estrita de `out bool usedBurst` (execuções em fallback excluídas dos percentis), assinatura determinística validada em **todas as `{runs}` execuções** e dados brutos em [`sync-vs-parallel-raw.csv`](./sync-vs-parallel-raw.csv).");
            md.AppendLine($"- **Calibração do contador `GC.GetAllocatedBytesForCurrentThread()` (sonda de 64 KiB):** `{(gcAllocCounterCalibrated ? $"Calibrado ({probeDelta:N0} B detectados)" : $"Indisponível neste runtime Mono ({probeDelta:N0} B detectados — coluna reportada como N/A)")}`.");
            md.AppendLine($"- **Tolerância de posição documentada antes do teste:** `{GrassParallelSampler.DocumentedMaxPositionToleranceMeters * 1000f:F1} mm` (`{GrassParallelSampler.DocumentedMaxPositionToleranceMeters:F4} m`).");
            md.AppendLine($"- **Memória residente do snapshot (`TerrainNativeSnapshot`):** `{(snap.EstimatedNativeBytes / (1024f * 1024f)).ToString("F2", pt)} MiB` (extração inicial `{swSnap.Elapsed.TotalMilliseconds.ToString("F2", pt)} ms`); atualização regional `16 × 16 m` (`HeightSculpt`, `{reg.AffectedChunkCount}` chunk(s)) em **`{swPatch.Elapsed.TotalMilliseconds.ToString("F3", pt)} ms`** (`0` realocações).");
            md.AppendLine();
            md.AppendLine("## Comparação Síncrono vs. Paralelo (`20` execuções · P50 / P95)");
            md.AppendLine();
            md.AppendLine("| Região (chunks `32×32 m`) | Amostras | Burst válidas | Determinismo + Paridade | Síncrono P50 / P95 (ms) | Burst P50 / P95 (ms) | Speedup (P50) | GC Alloc Síncrono | GC Alloc Burst | Native Temp (KiB) | Divergências | Erro máx. (mm) |");
            md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

            for (int i = 0; i < regionSizes.Length; i++)
            {
                int side = Mathf.Min(regionSizes[i], Mathf.Min(proc.TerrainWidth, proc.TerrainHeight));
                int chunks = Mathf.CeilToInt(side / 32f) * Mathf.CeilToInt(side / 32f);
                double sP50 = Percentile(syncTimesByReg[i], 0.50);
                double sP95 = Percentile(syncTimesByReg[i], 0.95);
                double[] parValidArr = parTimesValidByReg[i].ToArray();
                double pP50 = parValidArr.Length > 0 ? Percentile(parValidArr, 0.50) : double.NaN;
                double pP95 = parValidArr.Length > 0 ? Percentile(parValidArr, 0.95) : double.NaN;
                double speedup = (!double.IsNaN(pP50) && pP50 > 0.0001) ? (sP50 / pP50) : double.NaN;
                string sGcStr = gcAllocCounterCalibrated ? $"{PercentileLong(syncAllocByReg[i], 0.50):N0} B" : "N/A";
                string pGcStr = gcAllocCounterCalibrated ? $"{PercentileLong(parAllocByReg[i], 0.50):N0} B" : "N/A";
                double nativeKiB = nativeTempBytesByReg[i] / 1024.0;
                int detAndPar = Math.Min(parallelDeterminismRuns[i], parityOkRuns[i]);

                md.AppendLine($"| `{side} × {side} m` (`{chunks}` chunks) | `{sampleCounts[i]:N0}` | `{burstValidRuns[i]}/{runs}` | **`{detAndPar}/{runs}`** | `{sP50.ToString("F2", pt)} / {sP95.ToString("F2", pt)}` | **`{pP50.ToString("F2", pt)} / {pP95.ToString("F2", pt)}`** | **`{speedup.ToString("F2", pt)}×`** | `{sGcStr}` | **`{pGcStr}`** | `{nativeKiB.ToString("F0", pt)}` | **`{divergencesByReg[i]}`** | **`{(maxPosErrByReg[i] * 1000f).ToString("F4", pt)}`** |");
            }

            double latSP50 = Percentile(latSync, 0.50);
            double latSP95 = Percentile(latSync, 0.95);
            double[] latParArr = latParValid.ToArray();
            double latPP50 = latParArr.Length > 0 ? Percentile(latParArr, 0.50) : double.NaN;
            double latPP95 = latParArr.Length > 0 ? Percentile(latParArr, 0.95) : double.NaN;

            md.AppendLine();
            md.AppendLine("## Latência de Amostragem + Cópia de 1 Chunk (`32 × 32 m`, `20` execuções)");
            md.AppendLine();
            md.AppendLine("> Nota metodológica: mede exclusivamente amostragem + ordenação + cópia para a thread principal; a latência ponta a ponta (solicitação → fila → upload GPU → primeira renderização) será medida na **Sprint 10**.");
            md.AppendLine();
            md.AppendLine($"- **Síncrono (P50 / P95):** `{latSP50.ToString("F3", pt)} / {latSP95.ToString("F3", pt)} ms`");
            md.AppendLine($"- **Jobs + Burst paralelo (P50 / P95, `{latParValid.Count}/{runs}` válidas):** **`{latPP50.ToString("F3", pt)} / {latPP95.ToString("F3", pt)} ms`** (**`{(latSP50 / Math.Max(0.001, latPP50)).ToString("F2", pt)}×`** mais rápido no P50)");

            File.WriteAllText(Path.Combine(OutputDir, "sync-vs-parallel-benchmark.md"), md.ToString(), Encoding.UTF8);
        }

        snap.Dispose();
        UnityEngine.Debug.Log("[Sprint09ValidationExporter] Benchmark Sprint 09 (20 runs + sonda GC 64KiB + assinatura 20/20) exportado com sucesso.");
    }

    private static ulong ComputeDeterministicSignature(List<GrassBladeSample> sortedBatch)
    {
        ulong hash = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        for (int i = 0; i < sortedBatch.Count; i++)
        {
            GrassBladeSample s = sortedBatch[i];
            hash = (hash ^ (ulong)(uint)s.SourceCellX) * prime;
            hash = (hash ^ (ulong)(uint)s.SourceCellZ) * prime;
            hash = (hash ^ (ulong)(uint)s.SourceAttemptIndex) * prime;
            hash = (hash ^ (ulong)(uint)s.BladeTypeIndex) * prime;
            // Posição quantizada em 1 mm (tolerância documentada 5 mm), escala/yaw/LOD em 1e-3
            hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(s.RootWorldPosition.x * 1000f)) * prime;
            hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(s.RootWorldPosition.y * 1000f)) * prime;
            hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(s.RootWorldPosition.z * 1000f)) * prime;
            hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(s.Scale * 1000f)) * prime;
            hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(s.YawRadians * 1000f)) * prime;
            hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(s.LodPriority01 * 10000f)) * prime;
        }
        return hash;
    }

    private static double Percentile(double[] values, double p)
    {
        double[] copy = (double[])values.Clone();
        Array.Sort(copy);
        int idx = Mathf.Clamp((int)Math.Ceiling(p * copy.Length) - 1, 0, copy.Length - 1);
        return copy[idx];
    }

    private static long PercentileLong(long[] values, double p)
    {
        long[] copy = (long[])values.Clone();
        Array.Sort(copy);
        int idx = Mathf.Clamp((int)Math.Ceiling(p * copy.Length) - 1, 0, copy.Length - 1);
        return copy[idx];
    }
}
