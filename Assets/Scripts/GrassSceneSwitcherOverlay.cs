using System;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Overlay leve ativo APENAS em builds standalone (nunca interfere em EditMode/PlayMode tests):
/// - Garante resolução Full HD (1920x1080) caso não sobrescrita via linha de comando;
/// - Suporta argumento -loadScene &lt;NomeDaCena&gt; para automação;
/// - Permite alternar instantaneamente entre CampoMultibioma (F1), CampoExuberante (F2) e SampleScene (F3),
///   além de câmera livre com WASD/QE + botão direito do mouse compatível com Unity Input System.
/// </summary>
public class GrassSceneSwitcherOverlay : MonoBehaviour
{
    private static readonly string[] SceneNames = { "CampoMultibioma", "CampoExuberante", "SampleScene" };
    private static GrassSceneSwitcherOverlay _instance;

    private bool _showHud = true;
    private float _smoothedFps = 60f;
    private float _yaw;
    private float _pitch;
    private bool _camAnglesInitialized;

#if !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapInStandaloneBuild()
    {
        if (_instance != null)
            return;

        string[] args = Environment.GetCommandLineArgs();
        bool hasWidthArg = false;
        string requestedScene = null;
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

        GameObject host = new GameObject("__GrassSceneSwitcherOverlay");
        DontDestroyOnLoad(host);
        _instance = host.AddComponent<GrassSceneSwitcherOverlay>();

        if (!string.IsNullOrEmpty(requestedScene) &&
            !SceneManager.GetActiveScene().name.Equals(requestedScene, StringComparison.OrdinalIgnoreCase))
        {
            SceneManager.LoadScene(requestedScene);
        }
    }
#endif

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _camAnglesInitialized = false;
    }

    private void Update()
    {
        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        _smoothedFps = Mathf.Lerp(_smoothedFps, 1f / dt, 0.08f);

#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f1Key.wasPressedThisFrame) TryLoadScene(SceneNames[0]);
            else if (kb.f2Key.wasPressedThisFrame) TryLoadScene(SceneNames[1]);
            else if (kb.f3Key.wasPressedThisFrame) TryLoadScene(SceneNames[2]);
            else if (kb.tabKey.wasPressedThisFrame) _showHud = !_showHud;
            else if (kb.escapeKey.wasPressedThisFrame) Application.Quit();
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F1)) TryLoadScene(SceneNames[0]);
        else if (Input.GetKeyDown(KeyCode.F2)) TryLoadScene(SceneNames[1]);
        else if (Input.GetKeyDown(KeyCode.F3)) TryLoadScene(SceneNames[2]);
        else if (Input.GetKeyDown(KeyCode.Tab)) _showHud = !_showHud;
        else if (Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
#endif

        UpdateFreeCamera(dt);
    }

    private void UpdateFreeCamera(float dt)
    {
        if (FindFirstObjectByType<GrassValidationCourse>() != null)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        if (!_camAnglesInitialized)
        {
            Vector3 e = cam.transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
            _camAnglesInitialized = true;
        }

        Vector3 move = Vector3.zero;
        float speed = 12f;

#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.rightButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue();
            _yaw += delta.x * 0.18f;
            _pitch = Mathf.Clamp(_pitch - delta.y * 0.18f, -85f, 85f);
            cam.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.leftShiftKey.isPressed) speed = 32f;
            if (kb.wKey.isPressed) move += cam.transform.forward;
            if (kb.sKey.isPressed) move -= cam.transform.forward;
            if (kb.dKey.isPressed) move += cam.transform.right;
            if (kb.aKey.isPressed) move -= cam.transform.right;
            if (kb.eKey.isPressed) move += Vector3.up;
            if (kb.qKey.isPressed) move -= Vector3.up;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetMouseButton(1))
        {
            _yaw += Input.GetAxis("Mouse X") * 2.5f;
            _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 2.5f, -85f, 85f);
            cam.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }
        if (Input.GetKey(KeyCode.LeftShift)) speed = 32f;
        if (Input.GetKey(KeyCode.W)) move += cam.transform.forward;
        if (Input.GetKey(KeyCode.S)) move -= cam.transform.forward;
        if (Input.GetKey(KeyCode.D)) move += cam.transform.right;
        if (Input.GetKey(KeyCode.A)) move -= cam.transform.right;
        if (Input.GetKey(KeyCode.E)) move += Vector3.up;
        if (Input.GetKey(KeyCode.Q)) move -= Vector3.up;
#endif

        if (move.sqrMagnitude > 1e-4f)
            cam.transform.position += move.normalized * (speed * dt);
    }

    private static void TryLoadScene(string sceneName)
    {
        if (SceneManager.GetActiveScene().name.Equals(sceneName, StringComparison.OrdinalIgnoreCase))
            return;
        if (Application.CanStreamedLevelBeLoaded(sceneName))
            SceneManager.LoadScene(sceneName);
    }

    private void OnGUI()
    {
        if (!_showHud)
            return;

        string activeName = SceneManager.GetActiveScene().name;
        GUI.Box(new Rect(14, 14, 344, 128), $"Terrain Procedural Grass · {Screen.width}×{Screen.height} · {_smoothedFps:F0} FPS");
        GUI.Label(new Rect(26, 38, 320, 20), $"Cena ativa: {activeName}");

        for (int i = 0; i < SceneNames.Length; i++)
        {
            float bx = 24 + i * 108;
            if (GUI.Button(new Rect(bx, 62, 102, 26), $"F{i + 1}: {SceneNames[i].Replace("Campo", "")}"))
            {
                TryLoadScene(SceneNames[i]);
            }
        }

        GUI.Label(new Rect(26, 94, 320, 20), "WASD/QE + Botão Direito: mover | Shift: rápido");
        GUI.Label(new Rect(26, 114, 320, 20), "Tab: ocultar HUD | Esc: sair");
    }
}
