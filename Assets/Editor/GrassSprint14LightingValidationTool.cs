using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ferramenta reproduzível da Sprint 14 (#23):
/// Captura comparativos A/B (EnhancedLighting OFF vs ON) com exatamente a mesma câmera, luz e seed
/// em CampoMultibioma (contraluz, fronteira verde vs seca e transição de LOD),
/// e gera a Development Build Full HD para o benchmark A/B de CPU/GPU/memória/triângulos.
/// </summary>
public static class GrassSprint14LightingValidationTool
{
    private const string MultibiomaScenePath = "Assets/Scenes/CampoMultibioma.unity";
    private const string OutputDirRel = "docs/validacao/sprint-14";

    public static void RunAllCapturesAndBuild()
    {
        CaptureVisualComparisons();
        GrassDevBuildRunner.BuildAllScenesFullHDDevBuild();
    }

    [MenuItem("Tools/Grass Validation/Sprint 14 - Capture Lighting Comparisons (OFF vs ON)")]
    public static void CaptureVisualComparisons()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDirRel));
        Directory.CreateDirectory(outDir);

        Scene scene = EditorSceneManager.OpenScene(MultibiomaScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[Sprint14] Falha ao abrir CampoMultibioma.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;
        Light sun = Object.FindFirstObjectByType<Light>();
        if (ctrl == null || terrain == null || cam == null || sun == null)
        {
            Debug.LogError("[Sprint14] Objetos essenciais ausentes em CampoMultibioma.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        // Ajusta perfis ópticos por espécie para contraste claro entre espécies verdes e secas (sem alterar geometria/seed)
        if (ctrl.BladeTypesList != null && ctrl.BladeTypesList.Count >= 4)
        {
            // Prado Largo (verde exuberante): alta translucência, baixa rugosidade (cerosa), anisotropia nítida
            ctrl.BladeTypesList[0].Appearance.TranslucencyStrength = 0.85f;
            ctrl.BladeTypesList[0].Appearance.Roughness = 0.38f;
            ctrl.BladeTypesList[0].Appearance.AnisotropicSpecStrength = 0.55f;
            ctrl.BladeTypesList[0].Appearance.ClumpOcclusionStrength = 0.50f;

            // Capim Alto (verde-dourado): translucência moderada-alta, rugosidade média
            ctrl.BladeTypesList[1].Appearance.TranslucencyStrength = 0.65f;
            ctrl.BladeTypesList[1].Appearance.Roughness = 0.50f;
            ctrl.BladeTypesList[1].Appearance.AnisotropicSpecStrength = 0.42f;
            ctrl.BladeTypesList[1].Appearance.ClumpOcclusionStrength = 0.55f;

            // Encosta Seca (palha seca): baixa translucência, alta rugosidade (fosca), anisotropia sutil
            ctrl.BladeTypesList[2].Appearance.TranslucencyStrength = 0.20f;
            ctrl.BladeTypesList[2].Appearance.Roughness = 0.82f;
            ctrl.BladeTypesList[2].Appearance.AnisotropicSpecStrength = 0.12f;
            ctrl.BladeTypesList[2].Appearance.ClumpOcclusionStrength = 0.48f;

            // Relva Alpina (curta densa): translucência moderada, rugosidade baixa-média
            ctrl.BladeTypesList[3].Appearance.TranslucencyStrength = 0.52f;
            ctrl.BladeTypesList[3].Appearance.Roughness = 0.46f;
            ctrl.BladeTypesList[3].Appearance.AnisotropicSpecStrength = 0.36f;
            ctrl.BladeTypesList[3].Appearance.ClumpOcclusionStrength = 0.42f;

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
            ctrl.GenerateGrass();

            StringBuilder metricsSb = new StringBuilder();

            // Cenário 1: Contraluz rasante (sol baixo vindo de frente para a câmera sobre o Prado Largo)
            float gy1 = terrain.SampleHeight(new Vector3(72f, 0f, 68f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(72f, gy1 + 1.35f, 68f);
            cam.transform.LookAt(new Vector3(72f, gy1 + 0.55f, 88f));
            sun.transform.rotation = Quaternion.Euler(14f, 180f, 0f); // luz vindo de +Z para -Z (contraluz direto!)
            CapturePair(ctrl, cam, outDir, "backlit", metricsSb);

            // Cenário 2: Fronteira Prado Verde vs Encosta Seca (luz lateral 35° destacando brilho anisotrópico e rugosidade)
            float gy2 = terrain.SampleHeight(new Vector3(105f, 0f, 85f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(95f, gy2 + 2.2f, 74f);
            cam.transform.LookAt(new Vector3(115f, gy2 + 0.4f, 92f));
            sun.transform.rotation = Quaternion.Euler(26f, 130f, 0f);
            CapturePair(ctrl, cam, outDir, "green-vs-dry", metricsSb);

            // Cenário 3: Transições de LOD (câmera média elevada cobrindo várias faixas de LOD até o horizonte)
            float gy3 = terrain.SampleHeight(new Vector3(90f, 0f, 45f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(90f, gy3 + 12f, 45f);
            cam.transform.LookAt(new Vector3(115f, gy3 + 1f, 125f));
            sun.transform.rotation = Quaternion.Euler(32f, 155f, 0f);
            CapturePair(ctrl, cam, outDir, "lod-transitions", metricsSb);

            File.WriteAllText(Path.Combine(outDir, "capture-metrics.txt"), metricsSb.ToString(), Encoding.UTF8);
            Debug.Log($"[Sprint14] Capturas A/B concluídas em {outDir}:\n{metricsSb}");
        }
        finally
        {
            cam.transform.position = origCamPos;
            cam.transform.rotation = origCamRot;
            sun.transform.rotation = origSunRot;
            ctrl.SetEnhancedLightingEnabled(true);
            ctrl.ClearOldGrass();
        }
    }

    private static void CapturePair(GrassGenerationController ctrl, Camera cam, string outDir, string prefix, StringBuilder log)
    {
        DrainStreaming(ctrl, cam);

        // OFF (pré-Sprint 14)
        ctrl.SetEnhancedLightingEnabled(false);
        InvokeUpdate(ctrl);
        string offPath = Path.Combine(outDir, $"{prefix}-off.png");
        float lumOff = RenderToPngAndMeasureMeanLuma(cam, offPath, 1280, 720);

        // ON (Sprint 14)
        ctrl.SetEnhancedLightingEnabled(true);
        InvokeUpdate(ctrl);
        string onPath = Path.Combine(outDir, $"{prefix}-on.png");
        float lumOn = RenderToPngAndMeasureMeanLuma(cam, onPath, 1280, 720);

        ComposeSideBySide(offPath, onPath, Path.Combine(outDir, $"comparison-{prefix}.png"));
        log.AppendLine($"{prefix}: meanLumaOFF={lumOff:F4} | meanLumaON={lumOn:F4} | deltaPct={((lumOn - lumOff) / Mathf.Max(1e-4f, lumOff) * 100f):+0.00;-0.00;0.00}%");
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

    private static float RenderToPngAndMeasureMeanLuma(Camera cam, string path, int width, int height)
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

            // Mede luminância média na metade inferior (onde concentra a vegetação)
            Color32[] px = tex.GetPixels32();
            double sum = 0d;
            int halfRows = height / 2;
            int count = width * halfRows;
            for (int i = 0; i < count; i++)
            {
                Color32 c = px[i];
                sum += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
            }
            return count > 0 ? (float)(sum / count) : 0f;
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
