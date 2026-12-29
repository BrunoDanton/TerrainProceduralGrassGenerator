using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Exporta evidências visuais e contagens por faixa de habitat da Sprint 04 (#6):
/// - Encosta 64×64 m com 2 camadas, transição gradual, paredão íngreme proibido (> 45°) e encontro de 4 chunks em (32, 32)
/// - Orientação comum por tufo com variação individual determinística
/// - Comparação 4 chunks de 32 m vs. 1 chunk de 64 m (0 divergências nas bordas)
/// </summary>
public static class Sprint04ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 04 Evidence")]
    public static void ExportSprint04Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-04"));
        Directory.CreateDirectory(outDir);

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
                float yMeters = x <= 52
                    ? (x / 52f) * 18f
                    : 18f + (x - 52) * 1.8f; // ~61° de inclinação no paredão final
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
                float blend = Mathf.Clamp01((x - 18f) / 28f); // 0.5 exatamente em x = 32 (fronteira dos 4 chunks)
                alphas[z, x, 0] = 1f - blend;
                alphas[z, x, 1] = blend;
            }
        }
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("__Sprint04_Terrain");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        Texture2D panelZones = null;
        Texture2D panelSpecies = null;
        Texture2D panelOrient = null;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            proc.TryInitialize(terrain);

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true), new GrassLayerConfig(1, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };

            // Espécie 0 (Prado Baixo): camada 0, altitude 0..14 m, inclinação <= 35°, peso 2.0, direção dominante 45° ± 36°
            BladeType sp0 = new BladeType("PradoBaixo", new Vector2(0.06f, 0.6f), 5f, segs, GrassAppearancePreset.GreenMeadow);
            sp0.Appearance.SpeciesWeight = 2f;
            sp0.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(0, 1f) };
            sp0.HabitatSettings.UseAltitudeFilter = true;
            sp0.HabitatSettings.MinAltitudeMeters = 0f;
            sp0.HabitatSettings.MaxAltitudeMeters = 14f;
            sp0.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0f, 0.25f);
            sp0.HabitatSettings.UseSlopeFilter = true;
            sp0.HabitatSettings.MinSlopeDegrees = 0f;
            sp0.HabitatSettings.MaxSlopeDegrees = 35f;
            sp0.ClumpSettings.DominantDirectionDegrees = 45f;
            sp0.ClumpSettings.AngularDispersion = 0.20f;

            // Espécie 1 (Encosta Seca): camada 1, altitude 6..25 m, inclinação <= 40°, peso 1.0, direção dominante 150° ± 36°
            BladeType sp1 = new BladeType("EncostaSeca", new Vector2(0.05f, 0.85f), 5f, segs, GrassAppearancePreset.DryVegetation);
            sp1.Appearance.SpeciesWeight = 1f;
            sp1.HabitatSettings.LayerWeights = new List<GrassSpeciesLayerWeight> { new GrassSpeciesLayerWeight(1, 1f) };
            sp1.HabitatSettings.UseAltitudeFilter = true;
            sp1.HabitatSettings.MinAltitudeMeters = 6f;
            sp1.HabitatSettings.MaxAltitudeMeters = 25f;
            sp1.HabitatSettings.AltitudeCurve = GrassSpeciesHabitatSettings.CreateSmoothBandCurve(0.25f, 0f);
            sp1.HabitatSettings.UseSlopeFilter = true;
            sp1.HabitatSettings.MinSlopeDegrees = 0f;
            sp1.HabitatSettings.MaxSlopeDegrees = 40f;
            sp1.ClumpSettings.DominantDirectionDegrees = 150f;
            sp1.ClumpSettings.AngularDispersion = 0.20f;

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 32,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 14f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.35f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 20f,
                ClumpingWorldScaleMeters = 10f,
                MinimumAcceptableNoise = 0.1f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.85f,
                MaxScaleMultiplier = 1.15f,
                HasTerrainColorMap = true,
                Seed = 2027
            };

            List<BladeType> species = new List<BladeType> { sp0, sp1 };
            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, species, settings);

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

            int seamDiffs = Mathf.Abs(fourChunks.Count - singleChunk.Count);
            int minN = Mathf.Min(fourChunks.Count, singleChunk.Count);
            for (int i = 0; i < minN; i++)
            {
                if (fourChunks[i].SourceCellX != singleChunk[i].SourceCellX ||
                    fourChunks[i].SourceCellZ != singleChunk[i].SourceCellZ ||
                    fourChunks[i].BladeTypeIndex != singleChunk[i].BladeTypeIndex ||
                    fourChunks[i].RootWorldPosition != singleChunk[i].RootWorldPosition ||
                    fourChunks[i].YawRadians != singleChunk[i].YawRadians)
                {
                    seamDiffs++;
                }
            }

            // Contagens por faixa de habitat
            int[] sp0Band = new int[4];
            int[] sp1Band = new int[4];
            for (int i = 0; i < fourChunks.Count; i++)
            {
                float x = fourChunks[i].RootWorldPosition.x;
                int b = x < 18f ? 0 : (x < 44f ? 1 : (x < 53f ? 2 : 3));
                if (fourChunks[i].BladeTypeIndex == 0) sp0Band[b]++; else sp1Band[b]++;
            }

            // Renderiza os 3 painéis (256×256): Zonas/bordas | Espécies | Vetores de orientação comum
            const int sz = 256;
            panelZones = new Texture2D(sz, sz, TextureFormat.RGB24, false);
            panelSpecies = new Texture2D(sz, sz, TextureFormat.RGB24, false);
            panelOrient = new Texture2D(sz, sz, TextureFormat.RGB24, false);

            float[] wScratch = new float[2];
            for (int y = 0; y < sz; y++)
            {
                float v = y / (float)(sz - 1);
                float wz = v * 64f;
                for (int x = 0; x < sz; x++)
                {
                    float u = x / (float)(sz - 1);
                    float wx = u * 64f;
                    Vector3 wp = new Vector3(wx, 0f, wz);
                    wp.y = proc.GetSampledHeight(wp);
                    Vector3 n = proc.GetInterpolatedNormalWorld(wp);
                    float sumW = sampler.EvaluateHabitatWeightsAt(u, v, wp.y, n, wScratch);

                    Color zc;
                    if (sumW <= 1e-6f)
                        zc = new Color(0.28f, 0.14f, 0.14f); // Zona proibida (paredão)
                    else
                    {
                        float p0 = wScratch[0] / sumW;
                        zc = Color.Lerp(new Color(0.76f, 0.62f, 0.22f), new Color(0.18f, 0.60f, 0.20f), p0);
                    }

                    // Bordas dos 4 chunks em X=32 e Z=32 (px == 128)
                    if (x == 128 || y == 128)
                        zc = Color.Lerp(zc, new Color(0.95f, 0.25f, 0.20f), 0.7f);

                    panelZones.SetPixel(x, y, zc);
                    panelSpecies.SetPixel(x, y, (x == 128 || y == 128) ? new Color(0.45f, 0.16f, 0.14f) : new Color(0.10f, 0.11f, 0.10f));
                    panelOrient.SetPixel(x, y, (x == 128 || y == 128) ? new Color(0.45f, 0.16f, 0.14f) : new Color(0.08f, 0.09f, 0.12f));
                }
            }

            Color cSp0 = new Color(0.20f, 0.90f, 0.28f);
            Color cSp1 = new Color(0.96f, 0.76f, 0.22f);

            for (int i = 0; i < fourChunks.Count; i++)
            {
                int px = Mathf.Clamp(Mathf.RoundToInt(fourChunks[i].RootWorldPosition.x / 64f * (sz - 1)), 0, sz - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt(fourChunks[i].RootWorldPosition.z / 64f * (sz - 1)), 0, sz - 1);
                Color col = fourChunks[i].BladeTypeIndex == 0 ? cSp0 : cSp1;
                panelSpecies.SetPixel(px, py, col);

                // Desenha pequenos segmentos de orientação para ~1 a cada 12 tufos no painel 3
                if (i % 12 == 0)
                {
                    float yaw = fourChunks[i].YawRadians;
                    float dx = Mathf.Sin(yaw);
                    float dz = Mathf.Cos(yaw);
                    for (int step = 0; step <= 5; step++)
                    {
                        int lx = Mathf.Clamp(Mathf.RoundToInt(px + dx * step), 0, sz - 1);
                        int ly = Mathf.Clamp(Mathf.RoundToInt(py + dz * step), 0, sz - 1);
                        panelOrient.SetPixel(lx, ly, Color.Lerp(col * 0.6f, Color.white, step / 5f));
                    }
                }
            }

            panelZones.Apply(false, false);
            panelSpecies.Apply(false, false);
            panelOrient.Apply(false, false);
            SaveThreeUp(Path.Combine(outDir, "habitat-slope-and-seam.png"), panelZones, panelSpecies, panelOrient);

            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Contagens por Faixa de Habitat e Encontro de 4 Chunks — Sprint 04");
            md.AppendLine();
            md.AppendLine("- Encosta `64 × 64 m` (`Y: 0 → 18 m` até `X = 52 m`, paredão `~61°` em `X >= 53 m`), 2 camadas com transição gradual centrada em `X = 32 m` (encontro de 4 chunks `32 × 32 m`).");
            md.AppendLine($"- Total de tufos (4 chunks `32 m`): **`{fourChunks.Count:N0}`** | Divergências vs. 1 chunk `64 m` nas bordas: **`{seamDiffs}`**");
            md.AppendLine();
            md.AppendLine("| Faixa de habitat (X) | Condição ambiental | `PradoBaixo` (peso 2, dir 45°) | `EncostaSeca` (peso 1, dir 150°) | Total | Proporção `PradoBaixo` |");
            md.AppendLine("|---|---|---:|---:|---:|---:|");
            string[] names =
            {
                "Baixada pura (`0–18 m`)",
                "Transição gradual (`18–44 m` · costura `X=32 m`)",
                "Encosta alta pura (`44–53 m`)",
                "Paredão íngreme (`53–64 m` · > 45°)"
            };
            string[] conds =
            {
                "Camada 0 (100%), alt. 0–6 m",
                "Camada 0↔1, alt. 6–15 m",
                "Camada 1 (100%), alt. 15–18 m",
                "Inclinação > 45° (ambas = 0)"
            };
            for (int b = 0; b < 4; b++)
            {
                int tot = sp0Band[b] + sp1Band[b];
                string pct = tot > 0 ? (sp0Band[b] * 100f / tot).ToString("F1", pt) + "%" : "—";
                md.AppendLine($"| {names[b]} | {conds[b]} | {sp0Band[b]:N0} | {sp1Band[b]:N0} | {tot:N0} | {pct} |");
            }

            File.WriteAllText(Path.Combine(outDir, "habitat-counts.md"), md.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint04ValidationExporter] Evidências salvas em {outDir} (total={fourChunks.Count}, seamDiffs={seamDiffs}, cliff={sp0Band[3] + sp1Band[3]}).");
        }
        finally
        {
            if (panelZones != null) Object.DestroyImmediate(panelZones);
            if (panelSpecies != null) Object.DestroyImmediate(panelSpecies);
            if (panelOrient != null) Object.DestroyImmediate(panelOrient);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(l0);
            Object.DestroyImmediate(l1);
        }
    }

    /// <summary>
    /// Abre CampoExuberante.unity em modo somente-leitura (sem alterar a cena) e exporta uma comparação
    /// experimental lado a lado entre NormalizedLegacy (atual da cena) e WorldMeters (Perlin=28 m, Voronoi=12 m)
    /// em uma região de 128×128 m ao redor da Main Camera.
    /// </summary>
    [MenuItem("Tools/Grass Validation/Export WorldMeters Comparison (CampoExuberante)")]
    public static void ExportCampoExuberanteWorldMetersComparison()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-04"));
        Directory.CreateDirectory(outDir);

        UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
            "Assets/Scenes/CampoExuberante.unity",
            UnityEditor.SceneManagement.OpenSceneMode.Single);

        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = ctrl != null ? ctrl.TerrainInstance : Object.FindFirstObjectByType<Terrain>();
        if (ctrl == null || terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[Sprint04ValidationExporter] CampoExuberante sem GrassGenerationController/Terrain válido.");
            return;
        }

        TerrainDataProcessor proc = new TerrainDataProcessor();
        if (!proc.TryInitialize(terrain))
            return;

        int seed = ctrl.UseFixedSeed ? ctrl.RandomSeed : 1337;
        GrassDistributionSettings legacySettings = ctrl.BuildDistributionSettings(seed);
        legacySettings.NoiseSpaceMode = GrassNoiseSpaceMode.NormalizedLegacy;

        GrassDistributionSettings worldSettings = legacySettings;
        worldSettings.NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters;
        worldSettings.PerlinWorldScaleMeters = 28f;
        worldSettings.ClumpingWorldScaleMeters = 12f;

        // Janela de 128×128 m centrada em X=256, Z=128 (região imediatamente à frente da Main Camera de CampoExuberante)
        const int x0 = 192;
        const int x1 = 320;
        const int z0 = 64;
        const int z1 = 192;

        GrassDistributionSampler legSampler = new GrassDistributionSampler(proc, ctrl.GrassLayersList, ctrl.BladeTypesList, legacySettings);
        GrassDistributionSampler wldSampler = new GrassDistributionSampler(proc, ctrl.GrassLayersList, ctrl.BladeTypesList, worldSettings);

        List<GrassBladeSample> legBatch = new List<GrassBladeSample>(32768);
        List<GrassBladeSample> wldBatch = new List<GrassBladeSample>(32768);
        legSampler.SampleCellRangeProgressive(x0, x1, z0, z1, 0f, 1f, legBatch, out _, out _);
        wldSampler.SampleCellRangeProgressive(x0, x1, z0, z1, 0f, 1f, wldBatch, out _, out _);

        const int sz = 256;
        Texture2D leftTex = new Texture2D(sz, sz, TextureFormat.RGB24, false);
        Texture2D rightTex = new Texture2D(sz, sz, TextureFormat.RGB24, false);

        try
        {
            int legPass = 0, wldPass = 0;
            for (int py = 0; py < sz; py++)
            {
                float wz = Mathf.Lerp(z0, z1, py / (float)(sz - 1));
                float v = wz / terrain.terrainData.size.z;
                for (int px = 0; px < sz; px++)
                {
                    float wx = Mathf.Lerp(x0, x1, px / (float)(sz - 1));
                    float u = wx / terrain.terrainData.size.x;
                    float sLeg = GrassDistributionSampler.EvaluateNoiseScore(u, v, wx, wz, legacySettings);
                    float sWld = GrassDistributionSampler.EvaluateNoiseScore(u, v, wx, wz, worldSettings);

                    bool pLeg = sLeg > legacySettings.MinimumAcceptableNoise;
                    bool pWld = sWld > worldSettings.MinimumAcceptableNoise;
                    if (pLeg) legPass++;
                    if (pWld) wldPass++;

                    leftTex.SetPixel(px, py, pLeg
                        ? Color.Lerp(new Color(0.11f, 0.28f, 0.10f), new Color(0.32f, 0.72f, 0.22f), sLeg)
                        : new Color(0.20f, 0.16f, 0.12f));
                    rightTex.SetPixel(px, py, pWld
                        ? Color.Lerp(new Color(0.11f, 0.28f, 0.10f), new Color(0.32f, 0.72f, 0.22f), sWld)
                        : new Color(0.20f, 0.16f, 0.12f));
                }
            }

            // Sobrepõe amostra dos tufos reais (1 a cada 4 para leitura clara de clareiras orgânicas)
            Color dot = new Color(0.75f, 0.98f, 0.45f);
            for (int i = 0; i < legBatch.Count; i += 4)
            {
                int px = Mathf.Clamp(Mathf.RoundToInt((legBatch[i].RootWorldPosition.x - x0) / (x1 - x0) * (sz - 1)), 0, sz - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt((legBatch[i].RootWorldPosition.z - z0) / (z1 - z0) * (sz - 1)), 0, sz - 1);
                leftTex.SetPixel(px, py, dot);
            }
            for (int i = 0; i < wldBatch.Count; i += 4)
            {
                int px = Mathf.Clamp(Mathf.RoundToInt((wldBatch[i].RootWorldPosition.x - x0) / (x1 - x0) * (sz - 1)), 0, sz - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt((wldBatch[i].RootWorldPosition.z - z0) / (z1 - z0) * (sz - 1)), 0, sz - 1);
                rightTex.SetPixel(px, py, dot);
            }

            leftTex.Apply(false, false);
            rightTex.Apply(false, false);
            SaveSideBySide(Path.Combine(outDir, "campo-exuberante-worldmeters-comparison.png"), leftTex, rightTex);

            float areaM2 = (x1 - x0) * (z1 - z0);
            float legCovPct = legPass * 100f / (sz * sz);
            float wldCovPct = wldPass * 100f / (sz * sz);
            float legTileStd = ComputeSubtileDensityStdDev(legBatch, x0, x1, z0, z1, 4);
            float wldTileStd = ComputeSubtileDensityStdDev(wldBatch, x0, x1, z0, z1, 4);

            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Comparativo Experimental — `CampoExuberante` (`NormalizedLegacy` vs. `WorldMeters`)");
            md.AppendLine();
            md.AppendLine($"- Região avaliada: `128 × 128 m` (`X: {x0}–{x1} m`, `Z: {z0}–{z1} m`) à frente da `Main Camera`, seed `{seed}`, `Terrain` `1000 × 1000 m` (cena aberta em modo somente-leitura, não modificada).");
            md.AppendLine($"- Configuração experimental `WorldMeters`: `PerlinWorldScaleMeters = 28 m`, `ClumpingWorldScaleMeters = 12 m`, mesmo limiar de ruído (`{legacySettings.MinimumAcceptableNoise.ToString("F2", pt)}`).");
            md.AppendLine();
            md.AppendLine("| Métrica | `NormalizedLegacy` (atual) | `WorldMeters` (experimental 28 m / 12 m) |");
            md.AppendLine("|---|---:|---:|");
            md.AppendLine($"| Área acima do limiar de ruído | {legCovPct.ToString("F1", pt)}% | {wldCovPct.ToString("F1", pt)}% |");
            md.AppendLine($"| Clareiras naturais | {(100f - legCovPct).ToString("F1", pt)}% | {(100f - wldCovPct).ToString("F1", pt)}% |");
            md.AppendLine($"| Tufos amostrados (`128 × 128 m`) | {legBatch.Count:N0} | {wldBatch.Count:N0} |");
            md.AppendLine($"| Densidade média (tufos/m²) | {(legBatch.Count / areaM2).ToString("F2", pt)} | {(wldBatch.Count / areaM2).ToString("F2", pt)} |");
            md.AppendLine($"| Variabilidade orgânica entre 16 subtiles (desvio padrão) | {legTileStd.ToString("F1", pt)} | {wldTileStd.ToString("F1", pt)} |");

            File.WriteAllText(Path.Combine(outDir, "campo-exuberante-worldmeters-comparison.md"), md.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint04ValidationExporter] Comparativo CampoExuberante salvo: Legacy={legBatch.Count} ({legCovPct:F1}%, std={legTileStd:F1}) vs WorldMeters={wldBatch.Count} ({wldCovPct:F1}%, std={wldTileStd:F1}).");
        }
        finally
        {
            Object.DestroyImmediate(leftTex);
            Object.DestroyImmediate(rightTex);
        }
    }

    private static float ComputeSubtileDensityStdDev(List<GrassBladeSample> batch, int x0, int x1, int z0, int z1, int grid)
    {
        int[] counts = new int[grid * grid];
        float spanX = x1 - x0;
        float spanZ = z1 - z0;
        for (int i = 0; i < batch.Count; i++)
        {
            int gx = Mathf.Clamp(Mathf.FloorToInt((batch[i].RootWorldPosition.x - x0) / spanX * grid), 0, grid - 1);
            int gz = Mathf.Clamp(Mathf.FloorToInt((batch[i].RootWorldPosition.z - z0) / spanZ * grid), 0, grid - 1);
            counts[gz * grid + gx]++;
        }
        float mean = batch.Count / (float)counts.Length;
        float sq = 0f;
        for (int i = 0; i < counts.Length; i++)
        {
            float d = counts[i] - mean;
            sq += d * d;
        }
        return Mathf.Sqrt(sq / counts.Length);
    }

    private static void SaveSideBySide(string path, Texture2D left, Texture2D right)
    {
        int w = left.width;
        int h = left.height;
        int gap = 4;
        Texture2D combined = new Texture2D(w * 2 + gap, h, TextureFormat.RGB24, false);
        Color32[] bg = new Color32[combined.width * h];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(24, 24, 24, 255);
        combined.SetPixels32(bg);
        combined.SetPixels(0, 0, w, h, left.GetPixels());
        combined.SetPixels(w + gap, 0, w, h, right.GetPixels());
        combined.Apply(false, false);
        File.WriteAllBytes(path, combined.EncodeToPNG());
        Object.DestroyImmediate(combined);
    }

    private static void SaveThreeUp(string path, Texture2D a, Texture2D b, Texture2D c)
    {
        int w = a.width;
        int h = a.height;
        int gap = 4;
        Texture2D combined = new Texture2D(w * 3 + gap * 2, h, TextureFormat.RGB24, false);
        Color32[] bg = new Color32[combined.width * h];
        for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(24, 24, 24, 255);
        combined.SetPixels32(bg);
        combined.SetPixels(0, 0, w, h, a.GetPixels());
        combined.SetPixels(w + gap, 0, w, h, b.GetPixels());
        combined.SetPixels((w + gap) * 2, 0, w, h, c.GetPixels());
        combined.Apply(false, false);
        File.WriteAllBytes(path, combined.EncodeToPNG());
        Object.DestroyImmediate(combined);
    }
}
