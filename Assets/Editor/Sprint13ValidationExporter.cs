#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Exportador de evidências visuais da Sprint 13 (Otimização GPU, 128 interatores em tiles e LOD de interação - #20):
/// gera capturas comparativas no CampoMultibioma em docs/validacao/sprint-13/.
/// </summary>
public static class Sprint13ValidationExporter
{
    private const string OutputDir = "docs/validacao/sprint-13";
    private const string ScenePath = "Assets/Scenes/CampoMultibioma.unity";

    [MenuItem("Tools/Terrain Grass/Validacao/Exportar Evidencias Sprint 13 (128 Objetos + Mapa Tiles)")]
    public static void ExportSprint13Visuals()
    {
        Directory.CreateDirectory(OutputDir);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
        if (ctrl == null || terrain == null)
            throw new InvalidOperationException("CampoMultibioma não possui GrassGenerationController/Terrain.");

        GameObject camGo = new GameObject("Sprint13_CaptureCam");
        List<GameObject> interactors = new List<GameObject>(128);
        RenderTexture rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        Texture2D texRef = new Texture2D(1280, 720, TextureFormat.RGBA32, false);
        Texture2D tex128 = new Texture2D(1280, 720, TextureFormat.RGBA32, false);

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.fieldOfView = 55f;
            Vector3 focus = new Vector3(180f, 0f, 160f);
            focus.y = terrain.SampleHeight(focus) + terrain.GetPosition().y;
            cam.transform.position = focus + new Vector3(0f, 12f, -22f);
            cam.transform.LookAt(focus + new Vector3(0f, 0.5f, 12f));

            GrassInteractionManager.ClearAllForTesting();
            GrassInteractionManager.GlobalInteractionEnabled = true;

            ctrl.SetReferenceCamera(cam);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.SetInteractionTrailsEnabled(true);
            ctrl.GenerateGrass();
            ctrl.SetPlayerInteraction(null, true, 2.0f, 2.4f);

            for (int f = 0; f < 160; f++)
            {
                ctrl.StreamingManager.UpdateStreaming(cam.transform.position, ctrl.MaxRenderDistance, ctrl.StreamingPreloadRadius, ctrl.StreamingUnloadRadius,
                    12f, 8L * 1024L * 1024L, 0.7f, false, ctrl.LodSettings, ctrl.DistanceMetric, ctrl.EnableNearSubcells, ctrl.NearSubcell4mRadius, ctrl.NearSubcell8mRadius);
                if (ctrl.StreamingManager.PendingRequestCount == 0 && f > 10)
                    break;
            }
            ctrl.ClearInteractionTrails();

            void RenderTo(Texture2D dst, string file)
            {
                GrassCullingStats stats = default;
                ctrl.IndirectRenderer.RenderVisibleChunks(
                    cam, ctrl.ShouldUseDistanceCulling, ctrl.MaxRenderDistance, ctrl.ShouldUseFrustumCulling, ctrl.FrustumPadding,
                    new Bounds(terrain.GetPosition() + terrain.terrainData.size * 0.5f, terrain.terrainData.size + Vector3.one * 16f),
                    ref stats, ctrl.LodSettings, false, ctrl.DistanceMetric, false, false, terrain);
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                dst.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                dst.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(OutputDir, file), dst.EncodeToPNG());
            }

            // 1. Referência sem interação
            ctrl.StepInteractionTrailsForTesting(0.02f);
            RenderTo(texRef, "01-no-interactors-ref.png");

            // 2. 128 interatores invisíveis distribuídos à frente da câmera (de 6 m até 66 m, cruzando LOD de interação)
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            for (int i = 0; i < 128; i++)
            {
                int ring = i / 16;
                int slot = i % 16;
                float dist = 6f + ring * 7.5f;
                float lat = (slot - 7.5f) * 3.8f;
                Vector3 p = cam.transform.position + fwd * dist + right * lat;
                float y = terrain.GetPosition().y + terrain.SampleHeight(p) + 0.4f;
                GameObject go = new GameObject($"S13_Inter_{i}");
                go.transform.position = new Vector3(p.x, y, p.z);
                var inter = go.AddComponent<GrassInteractor>();
                inter.Shape = (GrassInteractorShape)(i % 3);
                inter.Radius = 2.0f;
                inter.Strength = 2.2f;
                inter.SetExternalVelocity(new Vector3(5f, 0f, 2f));
                interactors.Add(go);
            }

            for (int s = 0; s < 6; s++)
            {
                for (int i = 0; i < interactors.Count; i++)
                {
                    Vector3 p = interactors[i].transform.position + new Vector3(0.45f, 0f, 0.25f);
                    p.y = terrain.GetPosition().y + terrain.SampleHeight(p) + 0.4f;
                    interactors[i].transform.position = p;
                }
                ctrl.StepInteractionTrailsForTesting(0.04f);
            }

            RenderTo(tex128, "02-128-interactors-active.png");

            // 3. Exporta visualização do mapa GPU de rastros (RG=direção mapeada para 0..1, B=amassamento)
            RenderTexture trailRt = ctrl.TrailMapSystem.CurrentTrailTexture;
            if (trailRt != null)
            {
                Texture2D raw = new Texture2D(trailRt.width, trailRt.height, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, UnityEngine.Experimental.Rendering.TextureCreationFlags.None);
                Texture2D vis = new Texture2D(trailRt.width, trailRt.height, TextureFormat.RGBA32, false);
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = trailRt;
                raw.ReadPixels(new Rect(0, 0, trailRt.width, trailRt.height), 0, 0, false);
                raw.Apply(false, false);
                RenderTexture.active = prev;

                Color[] srcPx = raw.GetPixels();
                Color32[] dstPx = new Color32[srcPx.Length];
                for (int i = 0; i < srcPx.Length; i++)
                {
                    Color c = srcPx[i];
                    float mag = Mathf.Clamp01(Mathf.Sqrt(c.r * c.r + c.g * c.g));
                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(c.r * 0.5f + 0.5f) * mag * 255f), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(c.g * 0.5f + 0.5f) * mag * 255f), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 0, 255);
                    dstPx[i] = new Color32(r, g, b, 255);
                }
                vis.SetPixels32(dstPx);
                vis.Apply(false, false);
                File.WriteAllBytes(Path.Combine(OutputDir, "03-trail-map-gpu-128.png"), vis.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(raw);
                UnityEngine.Object.DestroyImmediate(vis);
            }

            Color32[] pa = texRef.GetPixels32();
            Color32[] pb = tex128.GetPixels32();
            int changed = 0;
            for (int i = 0; i < pa.Length; i++)
                if (Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b) > 12)
                    changed++;
            float diffPct = changed * 100f / pa.Length;
            Debug.Log($"[Sprint13Visual] 128 interactors diff={diffPct:F2}% | activeTiles={ctrl.TrailMapSystem.ActiveTileCount}/{GrassTrailMapSystem.TotalTileCount} | computeInteractors={ctrl.ActiveComputeInteractorCount}");
        }
        finally
        {
            for (int i = 0; i < interactors.Count; i++)
                if (interactors[i] != null) UnityEngine.Object.DestroyImmediate(interactors[i]);
            UnityEngine.Object.DestroyImmediate(camGo);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(texRef);
            UnityEngine.Object.DestroyImmediate(tex128);
            GrassInteractionManager.ClearAllForTesting();
        }
    }
}
#endif
