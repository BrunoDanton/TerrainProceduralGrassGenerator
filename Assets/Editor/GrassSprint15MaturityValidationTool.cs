using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ferramenta reproduzível da Sprint 15 (#24):
/// Configura proporções realistas de maturidade por espécie em CampoMultibioma.unity,
/// captura comparativos visuais A/B (MaturityAndBladeShape OFF vs ON) com a mesma câmera, luz, seed, densidade e segmentação,
/// e recompila a Development Build Full HD para os benchmarks estacionário + 60 s.
/// </summary>
public static class GrassSprint15MaturityValidationTool
{
    private const string MultibiomaScenePath = "Assets/Scenes/CampoMultibioma.unity";
    private const string OutputDirRel = "docs/validacao/sprint-15";

    public static void RunAllCapturesAndBuild()
    {
        CaptureVisualComparisons();
        GrassDevBuildRunner.BuildAllScenesFullHDDevBuild();
    }

    [MenuItem("Tools/Grass Validation/Sprint 15 - Capture Maturity & Blade Shape Comparisons (OFF vs ON)")]
    public static void CaptureVisualComparisons()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDirRel));
        Directory.CreateDirectory(outDir);

        Scene scene = EditorSceneManager.OpenScene(MultibiomaScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[Sprint15] Falha ao abrir CampoMultibioma.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;
        Light sun = Object.FindFirstObjectByType<Light>();
        if (ctrl == null || terrain == null || cam == null || sun == null)
        {
            Debug.LogError("[Sprint15] Objetos essenciais ausentes em CampoMultibioma.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        // Proporções de maturidade por espécie em CampoMultibioma (sem alterar densidade ou segmentação)
        if (ctrl.BladeTypesList != null && ctrl.BladeTypesList.Count >= 4)
        {
            // Prado Largo: jovem/adulto vibrante com pequena fração madura e seca
            ctrl.BladeTypesList[0].Appearance.YoungProportion = 0.25f;
            ctrl.BladeTypesList[0].Appearance.AdultProportion = 0.48f;
            ctrl.BladeTypesList[0].Appearance.MatureProportion = 0.20f;
            ctrl.BladeTypesList[0].Appearance.DryProportion = 0.07f;

            // Capim Alto: forte presença adulta/madura com pontas pesadas tombando
            ctrl.BladeTypesList[1].Appearance.YoungProportion = 0.15f;
            ctrl.BladeTypesList[1].Appearance.AdultProportion = 0.35f;
            ctrl.BladeTypesList[1].Appearance.MatureProportion = 0.35f;
            ctrl.BladeTypesList[1].Appearance.DryProportion = 0.15f;

            // Encosta Seca: predomínio maduro e seco
            ctrl.BladeTypesList[2].Appearance.YoungProportion = 0.05f;
            ctrl.BladeTypesList[2].Appearance.AdultProportion = 0.20f;
            ctrl.BladeTypesList[2].Appearance.MatureProportion = 0.30f;
            ctrl.BladeTypesList[2].Appearance.DryProportion = 0.45f;

            // Relva Alpina: predomínio jovem/adulto curto
            ctrl.BladeTypesList[3].Appearance.YoungProportion = 0.35f;
            ctrl.BladeTypesList[3].Appearance.AdultProportion = 0.45f;
            ctrl.BladeTypesList[3].Appearance.MatureProportion = 0.15f;
            ctrl.BladeTypesList[3].Appearance.DryProportion = 0.05f;

            EditorUtility.SetDirty(ctrl);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        Vector3 origCamPos = cam.transform.position;
        Quaternion origCamRot = cam.transform.rotation;
        Quaternion origSunRot = sun.transform.rotation;

        try
        {
            ctrl.SetReferenceCamera(cam);
            ctrl.SetEnhancedLightingEnabled(true);
            ctrl.GenerateGrass();

            StringBuilder metricsSb = new StringBuilder();

            // 1) Close-up destacando dobra em V, nervura central por normais, variação longitudinal e peso da ponta
            float gy1 = terrain.SampleHeight(new Vector3(72f, 0f, 68f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(72f, gy1 + 0.85f, 68f);
            cam.transform.LookAt(new Vector3(72f, gy1 + 0.40f, 73f));
            sun.transform.rotation = Quaternion.Euler(28f, 125f, 0f);
            CapturePair(ctrl, cam, outDir, "closeup-shape", metricsSb);

            // 2) Mistura de maturidade (jovem/adulta/madura/seca) na região Prado Largo + Capim Alto
            float gy2 = terrain.SampleHeight(new Vector3(82f, 0f, 75f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(82f, gy2 + 1.8f, 75f);
            cam.transform.LookAt(new Vector3(92f, gy2 + 0.4f, 92f));
            sun.transform.rotation = Quaternion.Euler(24f, 150f, 0f);
            CapturePair(ctrl, cam, outDir, "maturity-mix", metricsSb);

            // 3) Transição de LOD e silhueta panorâmica
            float gy3 = terrain.SampleHeight(new Vector3(90f, 0f, 45f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(90f, gy3 + 12f, 45f);
            cam.transform.LookAt(new Vector3(115f, gy3 + 1f, 125f));
            sun.transform.rotation = Quaternion.Euler(32f, 155f, 0f);
            CapturePair(ctrl, cam, outDir, "lod-silhouette", metricsSb);

            File.WriteAllText(Path.Combine(outDir, "capture-metrics.txt"), metricsSb.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint15] Capturas A/B concluídas em {outDir}:\n{metricsSb}");
        }
        finally
        {
            cam.transform.position = origCamPos;
            cam.transform.rotation = origCamRot;
            sun.transform.rotation = origSunRot;
            ctrl.SetMaturityAndBladeShapeEnabled(true);
            ctrl.ClearOldGrass();
        }
    }

    public static void CaptureAllOff() => CaptureSingleMode(enabled: false);
    public static void CaptureAllOnAndCompose()
    {
        CaptureSingleMode(enabled: true);
        ComposeAllAndComputeMetrics();
    }

    private static void CaptureSingleMode(bool enabled)
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDirRel));
        Directory.CreateDirectory(outDir);
        string suffix = enabled ? "on" : "off";

        Scene scene = EditorSceneManager.OpenScene(MultibiomaScenePath, OpenSceneMode.Single);
        if (!scene.IsValid()) { if (Application.isBatchMode) EditorApplication.Exit(1); return; }

        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;
        Light sun = Object.FindFirstObjectByType<Light>();
        if (ctrl == null || terrain == null || cam == null || sun == null) { if (Application.isBatchMode) EditorApplication.Exit(1); return; }

        Vector3 origCamPos = cam.transform.position;
        Quaternion origCamRot = cam.transform.rotation;
        Quaternion origSunRot = sun.transform.rotation;

        try
        {
            ctrl.SetReferenceCamera(cam);
            ctrl.SetWindRuntime(false, 0f);
            ctrl.SetEnhancedLightingEnabled(true);
            ctrl.SetMaturityAndBladeShapeEnabled(enabled);
            ctrl.GenerateGrass();

            float gy1 = terrain.SampleHeight(new Vector3(72f, 0f, 68f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(72f, gy1 + 0.85f, 68f);
            cam.transform.LookAt(new Vector3(72f, gy1 + 0.40f, 73f));
            sun.transform.rotation = Quaternion.Euler(28f, 125f, 0f);
            DrainStreaming(ctrl, cam);
            RenderToPng(cam, Path.Combine(outDir, $"closeup-shape-{suffix}.png"), 1280, 720);

            float gy2 = terrain.SampleHeight(new Vector3(82f, 0f, 75f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(82f, gy2 + 1.8f, 75f);
            cam.transform.LookAt(new Vector3(92f, gy2 + 0.4f, 92f));
            sun.transform.rotation = Quaternion.Euler(24f, 150f, 0f);
            DrainStreaming(ctrl, cam);
            RenderToPng(cam, Path.Combine(outDir, $"maturity-mix-{suffix}.png"), 1280, 720);

            float gy3 = terrain.SampleHeight(new Vector3(90f, 0f, 45f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(90f, gy3 + 12f, 45f);
            cam.transform.LookAt(new Vector3(115f, gy3 + 1f, 125f));
            sun.transform.rotation = Quaternion.Euler(32f, 155f, 0f);
            DrainStreaming(ctrl, cam);
            RenderToPng(cam, Path.Combine(outDir, $"lod-silhouette-{suffix}.png"), 1280, 720);
        }
        finally
        {
            cam.transform.position = origCamPos;
            cam.transform.rotation = origCamRot;
            sun.transform.rotation = origSunRot;
            ctrl.SetMaturityAndBladeShapeEnabled(true);
            ctrl.ClearOldGrass();
        }
    }

    private static void ComposeAllAndComputeMetrics()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDirRel));
        string[] prefixes = { "closeup-shape", "maturity-mix", "lod-silhouette" };
        StringBuilder sb = new StringBuilder();
        foreach (string p in prefixes)
        {
            string offPath = Path.Combine(outDir, $"{p}-off.png");
            string onPath = Path.Combine(outDir, $"{p}-on.png");
            if (!File.Exists(offPath) || !File.Exists(onPath)) continue;
            ComposeSideBySide(offPath, onPath, Path.Combine(outDir, $"comparison-{p}.png"));

            Texture2D tOff = new Texture2D(2, 2);
            Texture2D tOn = new Texture2D(2, 2);
            try
            {
                tOff.LoadImage(File.ReadAllBytes(offPath));
                tOn.LoadImage(File.ReadAllBytes(onPath));
                Color32[] a = tOff.GetPixels32();
                Color32[] b = tOn.GetPixels32();
                int n = Mathf.Min(a.Length, b.Length);
                int diff = 0;
                for (int i = 0; i < n; i++)
                {
                    int d = Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b);
                    if (d > 12) diff++;
                }
                sb.AppendLine($"{p}: changedPixels={diff} ({(n > 0 ? diff * 100f / n : 0f):F2}%)");
            }
            finally
            {
                Object.DestroyImmediate(tOff);
                Object.DestroyImmediate(tOn);
            }
        }
        File.WriteAllText(Path.Combine(outDir, "capture-metrics.txt"), sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Sprint15] Comparativos limpos OFF vs ON:\n{sb}");
    }

    private static void CapturePair(GrassGenerationController ctrl, Camera cam, string outDir, string prefix, StringBuilder log)
    {
        DrainStreaming(ctrl, cam);

        ctrl.SetMaturityAndBladeShapeEnabled(false);
        InvokeUpdate(ctrl);
        string offPath = Path.Combine(outDir, $"{prefix}-off.png");
        Color32[] pxOff = RenderToPng(cam, offPath, 1280, 720);

        ctrl.SetMaturityAndBladeShapeEnabled(true);
        InvokeUpdate(ctrl);
        string onPath = Path.Combine(outDir, $"{prefix}-on.png");
        Color32[] pxOn = RenderToPng(cam, onPath, 1280, 720);

        int diffPx = 0;
        for (int i = 0; i < pxOff.Length; i++)
        {
            int d = Mathf.Abs(pxOff[i].r - pxOn[i].r) + Mathf.Abs(pxOff[i].g - pxOn[i].g) + Mathf.Abs(pxOff[i].b - pxOn[i].b);
            if (d > 12) diffPx++;
        }
        float diffPct = pxOff.Length > 0 ? (diffPx * 100f / pxOff.Length) : 0f;
        ComposeSideBySide(offPath, onPath, Path.Combine(outDir, $"comparison-{prefix}.png"));
        log.AppendLine($"{prefix}: changedPixels={diffPx} ({diffPct:F2}%)");
    }

    private static void InvokeUpdate(GrassGenerationController ctrl)
    {
        var method = typeof(GrassGenerationController).GetMethod(
            "Update",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        method?.Invoke(ctrl, null);
    }

    private static void DrainStreaming(GrassGenerationController ctrl, Camera cam)
    {
        ctrl.SetReferenceCamera(cam);
        for (int i = 0; i < 400; i++)
        {
            InvokeUpdate(ctrl);
            if (ctrl.CullingStats.PendingLoadChunks == 0 &&
                (ctrl.StreamingManager == null || ctrl.StreamingManager.InFlightAsyncJobCount == 0) &&
                i >= 4)
            {
                break;
            }
        }
    }

    private static Color32[] RenderToPng(Camera cam, string path, int width, int height)
    {
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        RenderTexture prevTarget = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(false, false);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            return tex.GetPixels32();
        }
        finally
        {
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }

    private static void ComposeSideBySide(string leftPath, string rightPath, string outputPath)
    {
        if (!File.Exists(leftPath) || !File.Exists(rightPath)) return;
        Texture2D left = new Texture2D(2, 2);
        Texture2D right = new Texture2D(2, 2);
        Texture2D combined = null;
        try
        {
            left.LoadImage(File.ReadAllBytes(leftPath));
            right.LoadImage(File.ReadAllBytes(rightPath));
            int w = left.width;
            int h = Mathf.Min(left.height, right.height);
            int divider = 6;
            combined = new Texture2D(w * 2 + divider, h, TextureFormat.RGB24, false);
            Color[] divPx = new Color[divider * h];
            for (int i = 0; i < divPx.Length; i++) divPx[i] = new Color(0.95f, 0.75f, 0.15f, 1f);
            combined.SetPixels(0, 0, w, h, left.GetPixels(0, 0, w, h));
            combined.SetPixels(w, 0, divider, h, divPx);
            combined.SetPixels(w + divider, 0, w, h, right.GetPixels(0, 0, w, h));
            combined.Apply(false, false);
            File.WriteAllBytes(outputPath, combined.EncodeToPNG());
        }
        finally
        {
            Object.DestroyImmediate(left);
            Object.DestroyImmediate(right);
            if (combined != null) Object.DestroyImmediate(combined);
        }
    }
}
