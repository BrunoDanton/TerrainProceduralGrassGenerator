using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Compila Development Builds Windows 64 das cenas de validação em Builds/DevBuild/ (ignorado no .gitignore)
/// para medição isolada de CPU e GPU via FrameTimingManager.
/// </summary>
public static class GrassDevBuildRunner
{
    [MenuItem("Tools/Grass Validation/Build CampoExuberante Development Build")]
    public static void BuildCampoExuberanteDevBuild()
    {
        BuildSceneDevBuild("Assets/Scenes/CampoExuberante.unity", "CampoExuberanteDev.exe");
    }

    [MenuItem("Tools/Grass Validation/Build SampleScene Development Build")]
    public static void BuildSampleSceneDevBuild()
    {
        BuildSceneDevBuild("Assets/Scenes/SampleScene.unity", "SampleSceneDev.exe");
    }

    public static void VerifyAndSaveCleanedSampleScene()
    {
        const string scenePath = "Assets/Scenes/SampleScene.unity";
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[GrassDevBuildRunner] Falha ao abrir SampleScene.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;

        if (ctrl == null || terrain == null || cam == null)
        {
            Debug.LogError($"[GrassDevBuildRunner] Objetos autorais ausentes em SampleScene: ctrl={ctrl != null}, terrain={terrain != null}, cam={cam != null}");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        ctrl.ClearOldGrass();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
        {
            Debug.LogError("[GrassDevBuildRunner] Falha ao salvar SampleScene.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        long bytes = new FileInfo(Path.GetFullPath(scenePath)).Length;
        Debug.Log($"[GrassDevBuildRunner] SampleScene validada e salva ({bytes} B) | Mode={ctrl.RenderingMode} | Chunk={ctrl.LastGenerationMetrics.TotalChunks} | Cam={cam.transform.position} | ColorMap={(ctrl.TerrainColorMap != null ? ctrl.TerrainColorMap.name : "null")} | NormalMap={(ctrl.TerrainNormalMap != null ? ctrl.TerrainNormalMap.name : "null")} | Mat={(ctrl.GrassMaterial != null ? ctrl.GrassMaterial.name : "null")}");
    }

    private static void BuildSceneDevBuild(string scenePath, string exeName)
    {
        string buildDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "DevBuild"));
        Directory.CreateDirectory(buildDir);
        string exePath = Path.Combine(buildDir, exeName);

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = new[] { scenePath },
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development | BuildOptions.AllowDebugging
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[GrassDevBuildRunner] Falha ao gerar Development Build ({exeName}): {report.summary.result} (erros={report.summary.totalErrors}).");
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
            return;
        }

        Debug.Log($"[GrassDevBuildRunner] Development Build ({exeName}) gerado com sucesso em {exePath} ({report.summary.totalSize / (1024f * 1024f):F1} MiB).");
    }
}
