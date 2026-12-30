using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gerencia a lista de cenas da demonstração, troca segura em runtime e parâmetros de inicialização
/// (resolução Full HD 1920×1080 e argumento opcional -loadScene).
/// </summary>
public sealed class GrassSceneSwitcher
{
    public static readonly string[] DefaultScenes = { "CampoMultibioma", "CampoExuberante", "SampleScene" };

    public string[] SceneNames { get; }
    public string ActiveSceneName => SceneManager.GetActiveScene().name;

    public GrassSceneSwitcher(string[] sceneNames = null)
    {
        SceneNames = sceneNames != null && sceneNames.Length > 0 ? sceneNames : DefaultScenes;
    }

    public static void ApplyStartupResolutionAndArgs(out string requestedScene)
    {
        requestedScene = null;
        string[] args = Environment.GetCommandLineArgs();
        bool hasWidthArg = false;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("-screen-width", StringComparison.OrdinalIgnoreCase))
                hasWidthArg = true;
            else if (args[i].Equals("-loadScene", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                requestedScene = args[i + 1];
        }

        if (!hasWidthArg && (Screen.width != 1920 || Screen.height != 1080))
        {
            Screen.SetResolution(1920, 1080, FullScreenMode.FullScreenWindow);
        }
    }

    public bool TryLoadScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
            return false;
        if (SceneManager.GetActiveScene().name.Equals(sceneName, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
            return false;

        SceneManager.LoadScene(sceneName);
        return true;
    }

    public bool TryLoadSceneByIndex(int index)
    {
        if (index < 0 || index >= SceneNames.Length)
            return false;
        return TryLoadScene(SceneNames[index]);
    }
}
