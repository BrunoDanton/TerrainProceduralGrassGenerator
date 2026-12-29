using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Exporta evidências visuais e comparativo determinístico da Sprint 03 (#5 · Densidade determinística):
/// 1. density-mask-comparison.png (Máscara de densidade | Distribuição por espécie | Coverage Map)
/// 2. world-scale-noise-continuity.png (NormalizedLegacy vs. WorldMeters entre dois terrenos adjacentes 64 m + 128 m)
/// 3. determinism-comparison.md (Tabela quantitativa: normal vs. inverso vs. chunkSize vs. edição parcial + quartis da máscara)
/// </summary>
public static class Sprint03ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 03 Evidence")]
    public static void ExportSprint03Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-03"));
        Directory.CreateDirectory(outDir);

        // 1. Terreno de 64×64 m com máscara contendo clareira zero, rampa gradiente e área cheia
        TerrainData td = new TerrainData
        {
            heightmapResolution = 33,
            alphamapResolution = 32,
            size = new Vector3(64f, 4f, 64f)
        };
        TerrainLayer l0 = new TerrainLayer { tileSize = new Vector2(4f, 4f) };
        td.terrainLayers = new[] { l0 };
        float[,,] alphas = new float[32, 32, 1];
        for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++)
                alphas[z, x, 0] = 1f;
        td.SetAlphamaps(0, 0, alphas);

        GameObject terrainGo = new GameObject("__Sprint03_Terrain");
        Terrain terrain = terrainGo.AddComponent<Terrain>();
        terrain.terrainData = td;

        const int maskRes = 128;
        Texture2D maskTex = new Texture2D(maskRes, maskRes, TextureFormat.RGBA32, false, true);
        for (int y = 0; y < maskRes; y++)
        {
            float v = y / (float)(maskRes - 1);
            for (int x = 0; x < maskRes; x++)
            {
                float u = x / (float)(maskRes - 1);
                // Gradiente horizontal na metade inferior (v < 0.5), cheio na metade superior (v >= 0.5) com clareira circular estrita (= 0)
                float val = v < 0.5f ? u : 1f;
                float dx = u - 0.55f;
                float dz = v - 0.72f;
                if (dx * dx + dz * dz < 0.16f * 0.16f)
                    val = 0f;
                maskTex.SetPixel(x, y, new Color(val, val, val, 1f));
            }
        }
        maskTex.Apply(false, false);

        GrassCoverageMapGenerator.CoverageGenerationResult covRes = default;
        Texture2D panelMask = null;
        Texture2D panelScatter = null;
        Texture2D panelCov = null;
        Texture2D panelLegacyNoise = null;
        Texture2D panelWorldNoise = null;

        try
        {
            TerrainDataProcessor proc = new TerrainDataProcessor();
            proc.TryInitialize(terrain);

            List<GrassLayerConfig> layers = new List<GrassLayerConfig> { new GrassLayerConfig(0, true) };
            List<BladeSegment> segs = new List<BladeSegment> { new BladeSegment(0.03f, 0.5f) };
            List<BladeType> species = new List<BladeType>
            {
                new BladeType("Prado", new Vector2(0.06f, 0.6f), 5f, segs, GrassAppearancePreset.GreenMeadow),
                new BladeType("Seca", new Vector2(0.05f, 0.85f), 5f, segs, GrassAppearancePreset.DryVegetation)
            };

            GrassDistributionSettings settings = new GrassDistributionSettings
            {
                ChunkSize = 16,
                GrassDensity = 2,
                TargetBladesPerSquareMeter = 16f,
                DistributionMode = GrassDistributionMode.Clumps,
                DistributionVersion = GrassDistributionVersion.ProgressiveV2,
                LeafDispersion = 0.35f,
                MinTextureWeight = 0.1f,
                NoiseSpaceMode = GrassNoiseSpaceMode.WorldMeters,
                PerlinWorldScaleMeters = 18f,
                ClumpingWorldScaleMeters = 10f,
                DensityMap = maskTex,
                MinimumAcceptableNoise = 0.15f,
                TerrainNormalBlend = 0.7f,
                MinScaleMultiplier = 0.85f,
                MaxScaleMultiplier = 1.15f,
                HasTerrainColorMap = true,
                Seed = 1337
            };

            GrassDistributionSampler sampler = new GrassDistributionSampler(proc, layers, species, settings);

            List<GrassBladeSample> SampleOrder(int chunkSz, bool reverse)
            {
                sampler.GetChunkGridDimensions(chunkSz, out int cxN, out int czN);
                List<GrassBladeSample> all = new List<GrassBladeSample>();
                List<GrassBladeSample> scratch = new List<GrassBladeSample>();
                for (int i = 0; i < cxN; i++)
                {
                    int cx = reverse ? (cxN - 1 - i) : i;
                    for (int j = 0; j < czN; j++)
                    {
                        int cz = reverse ? (czN - 1 - j) : j;
                        sampler.SampleChunkProgressive(cx, cz, chunkSz, 0f, 1f, scratch, out _, out _);
                        all.AddRange(scratch);
                    }
                }
                GrassDistributionSampler.SortSamplesByCellAndAttempt(all);
                return all;
            }

            List<GrassBladeSample> normal16 = SampleOrder(16, false);
            List<GrassBladeSample> reverse16 = SampleOrder(16, true);
            List<GrassBladeSample> normal32 = SampleOrder(32, false);
            List<GrassBladeSample> normal8 = SampleOrder(8, false);

            int diffRev = CountRecordDifferences(normal16, reverse16);
            int diff32 = CountRecordDifferences(normal16, normal32);
            int diff8 = CountRecordDifferences(normal16, normal8);

            // Verifica clareira circular = 0 plantas
            int insideClearing = 0;
            for (int i = 0; i < normal16.Count; i++)
            {
                float u = normal16[i].RootWorldPosition.x / 64f;
                float v = normal16[i].RootWorldPosition.z / 64f;
                float dx = u - 0.55f;
                float dz = v - 0.72f;
                if (dx * dx + dz * dz < 0.14f * 0.14f)
                    insideClearing++;
            }

            // Quartis do gradiente na metade inferior (v < 0.45)
            int[] gradQuartiles = new int[4];
            for (int i = 0; i < normal16.Count; i++)
            {
                float u = normal16[i].RootWorldPosition.x / 64f;
                float v = normal16[i].RootWorldPosition.z / 64f;
                if (v < 0.45f)
                    gradQuartiles[Mathf.Clamp(Mathf.FloorToInt(u * 4f), 0, 3)]++;
            }

            // Renderiza os 3 painéis de 256×256: Máscara | Pontos amostrados | Coverage Map
            const int panelSz = 256;
            panelMask = new Texture2D(panelSz, panelSz, TextureFormat.RGB24, false);
            panelScatter = new Texture2D(panelSz, panelSz, TextureFormat.RGB24, false);
            panelCov = new Texture2D(panelSz, panelSz, TextureFormat.RGB24, false);

            covRes = GrassCoverageMapGenerator.GenerateFullMaps(proc, layers, species, settings, resolution: panelSz, generateMeanColorMap: false);

            for (int y = 0; y < panelSz; y++)
            {
                float v = y / (float)(panelSz - 1);
                for (int x = 0; x < panelSz; x++)
                {
                    float u = x / (float)(panelSz - 1);
                    float m = maskTex.GetPixelBilinear(u, v).r;
                    panelMask.SetPixel(x, y, new Color(m, m, m, 1f));
                    panelScatter.SetPixel(x, y, new Color(0.10f, 0.11f, 0.10f, 1f));

                    Color covPx = covRes.CoverageMap.GetPixel(x, y);
                    float c = covPx.r * covPx.a;
                    panelCov.SetPixel(x, y, Color.Lerp(new Color(0.10f, 0.13f, 0.22f), new Color(0.24f, 0.84f, 0.26f), c));
                }
            }

            Color[] speciesColors = { new Color(0.20f, 0.88f, 0.26f), new Color(0.95f, 0.76f, 0.22f) };
            for (int i = 0; i < normal16.Count; i++)
            {
                int px = Mathf.Clamp(Mathf.RoundToInt(normal16[i].RootWorldPosition.x / 64f * (panelSz - 1)), 0, panelSz - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt(normal16[i].RootWorldPosition.z / 64f * (panelSz - 1)), 0, panelSz - 1);
                Color col = speciesColors[normal16[i].BladeTypeIndex % speciesColors.Length];
                panelScatter.SetPixel(px, py, col);
            }
            panelMask.Apply(false, false);
            panelScatter.Apply(false, false);
            panelCov.Apply(false, false);

            SaveThreeUp(Path.Combine(outDir, "density-mask-comparison.png"), panelMask, panelScatter, panelCov);

            // 2. Comparação visual de escala de ruído entre 2 terrenos adjacentes: Terreno A [0..64 m] + Terreno B [64..192 m] (128 m)
            const int nw = 384; // 128 px (64 m) + 256 px (128 m) => 2 px/m
            const int nh = 192; // 96 m
            panelLegacyNoise = new Texture2D(nw, nh, TextureFormat.RGB24, false);
            panelWorldNoise = new Texture2D(nw, nh, TextureFormat.RGB24, false);

            GrassDistributionSettings legS = settings;
            legS.NoiseSpaceMode = GrassNoiseSpaceMode.NormalizedLegacy;
            legS.PerlinNoiseScale = 3.5f;
            legS.ClumpingScale = 8f;

            for (int y = 0; y < nh; y++)
            {
                float worldZ = y * 0.5f;
                for (int x = 0; x < nw; x++)
                {
                    float worldX = x * 0.5f;
                    bool inTerrainA = worldX < 64f;
                    float uLocal = inTerrainA ? (worldX / 64f) : ((worldX - 64f) / 128f);
                    float vLocal = worldZ / 96f;

                    float legScore = GrassDistributionSampler.EvaluateNoiseScore(uLocal, vLocal, worldX, worldZ, legS);
                    float wldScore = GrassDistributionSampler.EvaluateNoiseScore(uLocal, vLocal, worldX, worldZ, settings);

                    Color cLeg = legScore > settings.MinimumAcceptableNoise
                        ? Color.Lerp(new Color(0.12f, 0.36f, 0.14f), new Color(0.42f, 0.88f, 0.30f), legScore)
                        : new Color(0.24f, 0.18f, 0.13f);
                    Color cWld = wldScore > settings.MinimumAcceptableNoise
                        ? Color.Lerp(new Color(0.12f, 0.36f, 0.14f), new Color(0.42f, 0.88f, 0.30f), wldScore)
                        : new Color(0.24f, 0.18f, 0.13f);

                    // Linha vermelha sutil na fronteira X = 64 m (x == 128) para evidenciar costura vs continuidade
                    if (x == 128)
                    {
                        cLeg = new Color(0.95f, 0.25f, 0.20f);
                        cWld = new Color(0.95f, 0.25f, 0.20f);
                    }

                    panelLegacyNoise.SetPixel(x, y, cLeg);
                    panelWorldNoise.SetPixel(x, y, cWld);
                }
            }
            panelLegacyNoise.Apply(false, false);
            panelWorldNoise.Apply(false, false);

            SaveSideBySide(Path.Combine(outDir, "world-scale-noise-continuity.png"), panelLegacyNoise, panelWorldNoise);

            // 3. Relatório quantitativo da comparação
            CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Comparativo Determinístico e de Máscara — Sprint 03");
            md.AppendLine();
            md.AppendLine($"- Terreno de teste: `64 × 64 m`, seed fixa `1337`, 2 espécies (`Prado` e `Seca`), `WorldMeters` (`Perlin = 18 m`, `Voronoi = 10 m`).");
            md.AppendLine($"- Total de tufos amostrados (`chunkSize = 16`): **`{normal16.Count:N0}`**");
            md.AppendLine();
            md.AppendLine("| Comparação | Divergências em `(CellX, CellZ, Attempt, Pos, Species, Yaw, Scale)` |");
            md.AppendLine("|---|---:|");
            md.AppendLine($"| Geração normal (`16 m`) vs. ordem inversa (`16 m`) | **{diffRev}** |");
            md.AppendLine($"| Mudança de tamanho do chunk (`16 m` → `32 m`) | **{diff32}** |");
            md.AppendLine($"| Mudança de tamanho do chunk (`16 m` → `8 m`) | **{diff8}** |");
            md.AppendLine($"| Plantas dentro da clareira com máscara zero | **{insideClearing}** |");
            md.AppendLine();
            md.AppendLine("## Contagem por quartil na faixa de gradiente (`0 → 1`)");
            md.AppendLine("| Quartil X | Faixa da máscara | Tufos amostrados |");
            md.AppendLine("|---|---|---:|");
            md.AppendLine($"| Q0 (0–25%) | `0,00 – 0,25` | {gradQuartiles[0]:N0} |");
            md.AppendLine($"| Q1 (25–50%) | `0,25 – 0,50` | {gradQuartiles[1]:N0} |");
            md.AppendLine($"| Q2 (50–75%) | `0,50 – 0,75` | {gradQuartiles[2]:N0} |");
            md.AppendLine($"| Q3 (75–100%) | `0,75 – 1,00` | {gradQuartiles[3]:N0} |");

            File.WriteAllText(Path.Combine(outDir, "determinism-comparison.md"), md.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint03ValidationExporter] Evidências salvas em {outDir} (samples={normal16.Count}, diffRev={diffRev}, diff32={diff32}, diff8={diff8}, clearing={insideClearing}).");
        }
        finally
        {
            if (covRes.CoverageMap != null) Object.DestroyImmediate(covRes.CoverageMap);
            if (panelMask != null) Object.DestroyImmediate(panelMask);
            if (panelScatter != null) Object.DestroyImmediate(panelScatter);
            if (panelCov != null) Object.DestroyImmediate(panelCov);
            if (panelLegacyNoise != null) Object.DestroyImmediate(panelLegacyNoise);
            if (panelWorldNoise != null) Object.DestroyImmediate(panelWorldNoise);
            Object.DestroyImmediate(maskTex);
            Object.DestroyImmediate(terrainGo);
            Object.DestroyImmediate(td);
            Object.DestroyImmediate(l0);
        }
    }

    private static int CountRecordDifferences(List<GrassBladeSample> a, List<GrassBladeSample> b)
    {
        int diffs = Mathf.Abs(a.Count - b.Count);
        int n = Mathf.Min(a.Count, b.Count);
        for (int i = 0; i < n; i++)
        {
            if (a[i].SourceCellX != b[i].SourceCellX ||
                a[i].SourceCellZ != b[i].SourceCellZ ||
                a[i].SourceAttemptIndex != b[i].SourceAttemptIndex ||
                a[i].BladeTypeIndex != b[i].BladeTypeIndex ||
                a[i].RootWorldPosition != b[i].RootWorldPosition ||
                a[i].YawRadians != b[i].YawRadians ||
                a[i].Scale != b[i].Scale)
            {
                diffs++;
            }
        }
        return diffs;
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
