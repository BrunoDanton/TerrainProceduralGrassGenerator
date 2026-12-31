#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exportador automatizado da Sprint 12 (Rastros temporários e recuperação elástica - #19):
/// gera sequência visual no CampoMultibioma mostrando:
/// 1) Repouso inicial
/// 2) Passagem da esfera (com objeto retirado -> rastro visível)
/// 3) Impactos repetidos (vegetação parcialmente amassada)
/// 4) Recuperação elástica intermediária
/// 5) Retorno completo à posição de repouso
/// Além de mosaico comparativo e métricas quantitativas em docs/validacao/sprint-12/.
/// </summary>
public static class Sprint12ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-12";
    private const string ScenePath = "Assets/Scenes/CampoMultibioma.unity";

    [MenuItem("Tools/Terrain Grass/Validacao/Exportar Sequencia Sprint 12 (Rastros Elasticos)")]
    public static void ExportSprint12Validation()
    {
        Directory.CreateDirectory(OutputDir);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
        if (ctrl == null || terrain == null)
            throw new InvalidOperationException("CampoMultibioma não possui GrassGenerationController/Terrain.");

        // Perfis de recuperação distintos por espécie para evidenciar comportamento diferenciado
        if (ctrl.BladeTypesList != null)
        {
            float[] recTimes = { 3.0f, 8.0f, 5.5f, 12.0f };
            float[] elast = { 0.70f, 0.35f, 0.55f, 0.40f };
            float[] damp = { 0.55f, 0.80f, 0.65f, 0.70f };
            float[] trample = { 0.25f, 0.50f, 0.40f, 0.65f };
            for (int i = 0; i < ctrl.BladeTypesList.Count && i < 4; i++)
            {
                var cs = ctrl.BladeTypesList[i].ClumpSettings;
                cs.TrailRecoveryTimeSeconds = recTimes[i];
                cs.TrailElasticity = elast[i];
                cs.TrailDamping = damp[i];
                cs.TrailTrampleRetention = trample[i];
            }
        }

        GameObject camGo = new GameObject("Sprint12_CaptureCam");
        GameObject ballGo = null;
        RenderTexture rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
        Texture2D t1 = new Texture2D(960, 540, TextureFormat.RGBA32, false);
        Texture2D t2 = new Texture2D(960, 540, TextureFormat.RGBA32, false);
        Texture2D t3 = new Texture2D(960, 540, TextureFormat.RGBA32, false);
        Texture2D t4 = new Texture2D(960, 540, TextureFormat.RGBA32, false);
        Texture2D t5 = new Texture2D(960, 540, TextureFormat.RGBA32, false);

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.fieldOfView = 52f;
            Vector3 focus = new Vector3(180f, 0f, 160f);
            focus.y = terrain.SampleHeight(focus) + terrain.GetPosition().y;
            cam.transform.position = focus + new Vector3(0f, 4.2f, -8.5f);
            cam.transform.LookAt(focus + new Vector3(0f, 0.35f, 0.5f));

            GrassInteractionManager.ClearAllForTesting();
            GrassInteractionManager.GlobalInteractionEnabled = true;

            ctrl.SetReferenceCamera(cam);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.SetInteractionTrailsEnabled(true);
            ctrl.GenerateGrass();
            ctrl.SetPlayerInteraction(null, true, 2.2f, 2.4f);

            // Drena streaming completamente ao redor da câmera
            for (int f = 0; f < 160; f++)
            {
                ctrl.StreamingManager.UpdateStreaming(cam.transform.position, ctrl.MaxRenderDistance, ctrl.StreamingPreloadRadius, ctrl.StreamingUnloadRadius,
                    12f, 8L * 1024L * 1024L, 0.7f, false, ctrl.LodSettings, ctrl.DistanceMetric, ctrl.EnableNearSubcells, ctrl.NearSubcell4mRadius, ctrl.NearSubcell8mRadius);
                if (ctrl.StreamingManager.PendingRequestCount == 0 && f > 10)
                    break;
            }
            ctrl.ClearInteractionTrails();

            void RenderAndSave(Texture2D tex, string fileName)
            {
                GrassCullingStats stats = default;
                ctrl.IndirectRenderer.RenderVisibleChunks(
                    cam, ctrl.ShouldUseDistanceCulling, ctrl.MaxRenderDistance, ctrl.ShouldUseFrustumCulling, ctrl.FrustumPadding,
                    new Bounds(terrain.GetPosition() + terrain.terrainData.size * 0.5f, terrain.terrainData.size + Vector3.one * 16f),
                    ref stats, ctrl.LodSettings, false, ctrl.DistanceMetric, false, false, terrain);
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(OutputDir, fileName), tex.EncodeToPNG());
            }

            float DiffPercent(Texture2D a, Texture2D b)
            {
                Color32[] pa = a.GetPixels32();
                Color32[] pb = b.GetPixels32();
                int ch = 0;
                for (int i = 0; i < pa.Length; i++)
                    if (Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b) > 12)
                        ch++;
                return ch * 100f / pa.Length;
            }

            // 1. Repouso inicial
            ctrl.StepInteractionTrailsForTesting(0.02f);
            RenderAndSave(t1, "01-rest-before.png");

            // 2. Passagem única da esfera (invisível na foto após retirada -> rastro puro)
            ballGo = new GameObject("Sprint12_Ball");
            var inter = ballGo.AddComponent<GrassInteractor>();
            inter.Shape = GrassInteractorShape.Sphere;
            inter.Radius = 2.0f;
            inter.Strength = 2.6f;
            inter.SetExternalVelocity(new Vector3(7f, 0f, 0f));

            for (int step = 0; step <= 20; step++)
            {
                float x = Mathf.Lerp(focus.x - 6.5f, focus.x + 6.5f, step / 20f);
                float z = focus.z + Mathf.Sin(step * 0.25f) * 1.1f;
                float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.GetPosition().y + 0.5f;
                ballGo.transform.position = new Vector3(x, y, z);
                ctrl.StepInteractionTrailsForTesting(0.04f);
            }
            inter.InteractionActive = false;
            ctrl.StepInteractionTrailsForTesting(0.02f);
            RenderAndSave(t2, "02-ball-pass-trail.png");

            // 3. Impactos repetidos (4 passagens -> vegetação mais amassada)
            inter.InteractionActive = true;
            for (int pass = 0; pass < 4; pass++)
            {
                ctrl.StepInteractionTrailsForTesting(0.25f);
                for (int step = 0; step <= 16; step++)
                {
                    float x = Mathf.Lerp(focus.x - 6.5f, focus.x + 6.5f, step / 16f);
                    float z = focus.z + Mathf.Sin(step * 0.25f) * 1.1f;
                    float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.GetPosition().y + 0.5f;
                    ballGo.transform.position = new Vector3(x, y, z);
                    ctrl.StepInteractionTrailsForTesting(0.04f);
                }
            }
            inter.InteractionActive = false;
            ctrl.StepInteractionTrailsForTesting(0.02f);
            RenderAndSave(t3, "03-repeated-impacts-trampled.png");

            // 4. Recuperação intermediária (+6.0 s sem esfera)
            for (int s = 0; s < 20; s++)
                ctrl.StepInteractionTrailsForTesting(0.3f);
            RenderAndSave(t4, "04-mid-recovery.png");

            // 5. Retorno ao repouso completo (+50.0 s sem esfera)
            for (int s = 0; s < 100; s++)
                ctrl.StepInteractionTrailsForTesting(0.5f);
            RenderAndSave(t5, "05-rest-recovered.png");

            float dPass = DiffPercent(t1, t2);
            float dTramp = DiffPercent(t1, t3);
            float dMid = DiffPercent(t1, t4);
            float dFinal = DiffPercent(t1, t5);

            // Monta mosaico 2x2 (Passagem | Repetidos / Recuperação | Repouso final)
            Texture2D mosaic = new Texture2D(960, 540, TextureFormat.RGBA32, false);
            void BlitQuarter(Texture2D src, int qx, int qy)
            {
                for (int y = 0; y < 270; y++)
                    for (int x = 0; x < 480; x++)
                        mosaic.SetPixel(qx * 480 + x, qy * 270 + y, src.GetPixel(x * 2, y * 2));
            }
            BlitQuarter(t2, 0, 1);
            BlitQuarter(t3, 1, 1);
            BlitQuarter(t4, 0, 0);
            BlitQuarter(t5, 1, 0);
            mosaic.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, "sprint12-trail-recovery-sequence.png"), mosaic.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(mosaic);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Relatório Visual — Sprint 12 (Rastros Temporários e Recuperação Elástica)");
            sb.AppendLine();
            sb.AppendLine($"- Cena: `CampoMultibioma.unity` · Resolução: `960 × 540` · Vento: `desligado` (isolamento puro de rastros)");
            sb.AppendLine($"- Mapa GPU: `R16G16B16A16_SFloat` `{ctrl.TrailMapSystem.Resolution} × {ctrl.TrailMapSystem.Resolution}` ({ctrl.TrailMapSystem.WorldSizeMeters:F0} m × {ctrl.TrailMapSystem.WorldSizeMeters:F0} m, `{ctrl.TrailMapSystem.EstimatedGpuMemoryBytes / (1024f * 1024f):F2} MiB` ping-pong)");
            sb.AppendLine();
            sb.AppendLine("| Etapa | Arquivo | Pixels alterados vs Repouso inicial |");
            sb.AppendLine("|---|---|---:|");
            sb.AppendLine($"| 1. Repouso inicial | `01-rest-before.png` | 0,000% |");
            sb.AppendLine($"| 2. Passagem da esfera (objeto retirado) | `02-ball-pass-trail.png` | {dPass:F3}% |");
            sb.AppendLine($"| 3. Impactos repetidos (4 passagens) | `03-repeated-impacts-trampled.png` | {dTramp:F3}% |");
            sb.AppendLine($"| 4. Recuperação intermediária (+6,0 s) | `04-mid-recovery.png` | {dMid:F3}% |");
            sb.AppendLine($"| 5. Retorno ao repouso (+50,0 s) | `05-rest-recovered.png` | {dFinal:F4}% |");
            sb.AppendLine();
            sb.AppendLine("![Sequência Sprint 12](sprint12-trail-recovery-sequence.png)");
            File.WriteAllText(Path.Combine(OutputDir, "visual-sequence-summary.md"), sb.ToString());

            Debug.Log($"[Sprint12Validation] Pass={dPass:F3}% | Trampled={dTramp:F3}% | MidRec={dMid:F3}% | Rest={dFinal:F4}% | HasActiveTrails={ctrl.TrailMapSystem.HasActiveTrails}");
        }
        finally
        {
            if (ballGo != null) UnityEngine.Object.DestroyImmediate(ballGo);
            UnityEngine.Object.DestroyImmediate(camGo);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(t1);
            UnityEngine.Object.DestroyImmediate(t2);
            UnityEngine.Object.DestroyImmediate(t3);
            UnityEngine.Object.DestroyImmediate(t4);
            UnityEngine.Object.DestroyImmediate(t5);
            GrassInteractionManager.ClearAllForTesting();
        }
    }
}
#endif
