using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Coordenador enxuto da demonstração Full HD (bootstrap automático apenas em builds standalone):
/// compõe GrassSceneSwitcher, GrassFreeCameraController, GrassBallController, GrassRuntimeControls e GrassDemoHUD.
/// </summary>
public sealed class GrassDemoController : MonoBehaviour
{
    public const string HostObjectName = "__GrassDemoController";

    public enum ControlMode
    {
        Inspector = 0,
        PlayerBall = 1
    }

    private static GrassDemoController _instance;

    public static GrassDemoController Instance => _instance;
    public ControlMode CurrentMode { get; private set; } = ControlMode.Inspector;
    public GrassSceneSwitcher SceneSwitcher { get; } = new GrassSceneSwitcher();
    public GrassFreeCameraController FreeCamera { get; } = new GrassFreeCameraController();
    public GrassBallController BallController { get; } = new GrassBallController();
    public GrassRuntimeControls RuntimeControls { get; } = new GrassRuntimeControls();
    public GrassDemoHUD Hud { get; } = new GrassDemoHUD();

    private float _smoothedFps = 60f;

#if !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapInStandaloneBuild()
    {
        GrassSceneSwitcher.ApplyStartupResolutionAndArgs(out string requestedScene);
        GrassDemoController ctrl = EnsureSingletonInstance();
        if (!string.IsNullOrEmpty(requestedScene))
            ctrl.SceneSwitcher.TryLoadScene(requestedScene);
    }
#endif

    public static GrassDemoController EnsureSingletonInstance()
    {
        GrassDemoController[] all = FindObjectsByType<GrassDemoController>(FindObjectsSortMode.None);
        if (_instance == null && all.Length > 0)
            _instance = all[0];

        // Remove eventuais duplicatas remanescentes (tanto em EditMode quanto em runtime)
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i] != _instance)
            {
                if (Application.isPlaying) Destroy(all[i].gameObject);
                else DestroyImmediate(all[i].gameObject);
            }
        }

        if (_instance != null)
            return _instance;

        GameObject host = new GameObject(HostObjectName);
        if (Application.isPlaying)
            DontDestroyOnLoad(host);
        _instance = host.AddComponent<GrassDemoController>();
        return _instance;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
            return;
        }
        _instance = this;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        RuntimeControls.SyncInitialFromScene();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        BallController.Dispose();
        if (_instance == this)
            _instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HandleSceneTransition();
    }

    /// <summary>
    /// Re-vincula câmera, recria a esfera no novo terreno (se em Modo Jogador) e sincroniza controles sem duplicar objetos.
    /// </summary>
    public void HandleSceneTransition()
    {
        FreeCamera.ResetCameraBinding();
        BallController.DespawnBall();
        RuntimeControls.SyncInitialFromScene();

        if (CurrentMode == ControlMode.PlayerBall)
        {
            Camera cam = FreeCamera.ResolveCamera();
            Terrain terrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();
            BallController.EnsureBallSpawned(cam, terrain);
            RuntimeControls.ApplyInteractionToControllers(BallController.BallTransform);
        }
        else
        {
            RuntimeControls.ApplyInteractionToControllers(null);
        }
    }

    public void SetControlMode(ControlMode nextMode)
    {
        if (CurrentMode == nextMode)
            return;

        CurrentMode = nextMode;
        if (CurrentMode == ControlMode.PlayerBall)
        {
            Camera cam = FreeCamera.ResolveCamera();
            Terrain terrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();
            BallController.EnsureBallSpawned(cam, terrain);
            RuntimeControls.SetInteraction(BallController.BallTransform, true, RuntimeControls.InteractionRadius, RuntimeControls.InteractionStrength);
            FreeCamera.Pitch = Mathf.Clamp(FreeCamera.Pitch, 12f, 38f);
        }
    }

    public void ToggleControlMode()
    {
        SetControlMode(CurrentMode == ControlMode.Inspector ? ControlMode.PlayerBall : ControlMode.Inspector);
    }

    public void SetWindRuntime(bool enabled, float strength)
    {
        RuntimeControls.SetWind(enabled, strength);
    }

    public void SetInteractionRuntime(bool enabled, float radius)
    {
        SetInteractionRuntime(enabled, radius, -1f);
    }

    public void SetInteractionRuntime(bool enabled, float radius, float strength)
    {
        if (enabled && BallController.BallTransform == null)
        {
            Camera cam = FreeCamera.ResolveCamera();
            Terrain terrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();
            BallController.EnsureBallSpawned(cam, terrain);
        }
        RuntimeControls.SetInteraction(BallController.BallTransform, enabled, radius, strength);
    }

    /// <summary>
    /// Passo determinístico de atualização (usado tanto no Update() quanto nos testes automatizados).
    /// </summary>
    public void StepSimulation(
        float dt,
        Vector3 freeCamMoveInput,
        Vector2 ballMoveInput,
        Vector2 lookDelta,
        bool rightMouseHeld,
        float scrollDelta,
        bool sprint,
        bool jumpPressed)
    {
        if (CurrentMode == ControlMode.PlayerBall)
        {
            Terrain terrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();
            BallController.Step(dt, ballMoveInput, lookDelta, rightMouseHeld, scrollDelta, sprint, jumpPressed, FreeCamera, terrain);
        }
        else
        {
            FreeCamera.Step(dt, freeCamMoveInput, lookDelta, rightMouseHeld, sprint);
        }
    }

    private void Update()
    {
        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        _smoothedFps = Mathf.Lerp(_smoothedFps, 1f / dt, 0.08f);

        HandleHotkeys();

        if (FindFirstObjectByType<GrassValidationCourse>() != null)
            return;

        ReadInputs(
            out Vector3 freeMove,
            out Vector2 ballMove,
            out Vector2 lookDelta,
            out bool rightMouse,
            out float scrollDelta,
            out bool sprint,
            out bool jump);

        StepSimulation(dt, freeMove, ballMove, lookDelta, rightMouse, scrollDelta, sprint, jump);
    }

    private void HandleHotkeys()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f1Key.wasPressedThisFrame) SceneSwitcher.TryLoadSceneByIndex(0);
            else if (kb.f2Key.wasPressedThisFrame) SceneSwitcher.TryLoadSceneByIndex(1);
            else if (kb.f3Key.wasPressedThisFrame) SceneSwitcher.TryLoadSceneByIndex(2);
            else if (kb.pKey.wasPressedThisFrame) ToggleControlMode();
            else if (kb.vKey.wasPressedThisFrame) RuntimeControls.ToggleWind();
            else if (kb.iKey.wasPressedThisFrame)
            {
                if (!RuntimeControls.InteractionEnabled && BallController.BallTransform == null)
                    BallController.EnsureBallSpawned(FreeCamera.ResolveCamera(), Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>());
                RuntimeControls.ToggleInteraction(BallController.BallTransform);
            }
            else if (kb.tabKey.wasPressedThisFrame) Hud.ToggleVisible();
            else if (kb.escapeKey.wasPressedThisFrame) Application.Quit();
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F1)) SceneSwitcher.TryLoadSceneByIndex(0);
        else if (Input.GetKeyDown(KeyCode.F2)) SceneSwitcher.TryLoadSceneByIndex(1);
        else if (Input.GetKeyDown(KeyCode.F3)) SceneSwitcher.TryLoadSceneByIndex(2);
        else if (Input.GetKeyDown(KeyCode.P)) ToggleControlMode();
        else if (Input.GetKeyDown(KeyCode.V)) RuntimeControls.ToggleWind();
        else if (Input.GetKeyDown(KeyCode.I))
        {
            if (!RuntimeControls.InteractionEnabled && BallController.BallTransform == null)
                BallController.EnsureBallSpawned(FreeCamera.ResolveCamera(), Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>());
            RuntimeControls.ToggleInteraction(BallController.BallTransform);
        }
        else if (Input.GetKeyDown(KeyCode.Tab)) Hud.ToggleVisible();
        else if (Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
#endif
    }

    private void ReadInputs(
        out Vector3 freeMove,
        out Vector2 ballMove,
        out Vector2 lookDelta,
        out bool rightMouse,
        out float scrollDelta,
        out bool sprint,
        out bool jump)
    {
        freeMove = Vector3.zero;
        ballMove = Vector2.zero;
        lookDelta = Vector2.zero;
        rightMouse = false;
        scrollDelta = 0f;
        sprint = false;
        jump = false;

#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            rightMouse = mouse.rightButton.isPressed;
            if (rightMouse)
                lookDelta = mouse.delta.ReadValue() * (CurrentMode == ControlMode.PlayerBall ? 0.20f : 0.18f);
            scrollDelta = mouse.scroll.ReadValue().y * 0.004f;
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            jump = kb.spaceKey.wasPressedThisFrame;

            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) { freeMove.z += 1f; ballMove.y += 1f; }
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) { freeMove.z -= 1f; ballMove.y -= 1f; }
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) { freeMove.x += 1f; ballMove.x += 1f; }
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) { freeMove.x -= 1f; ballMove.x -= 1f; }
            if (kb.eKey.isPressed) freeMove.y += 1f;
            if (kb.qKey.isPressed) freeMove.y -= 1f;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        rightMouse = Input.GetMouseButton(1);
        if (rightMouse)
            lookDelta = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 2.5f;
        scrollDelta = Input.mouseScrollDelta.y * 0.5f;
        sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        jump = Input.GetKeyDown(KeyCode.Space);

        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) { freeMove.z += 1f; ballMove.y += 1f; }
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) { freeMove.z -= 1f; ballMove.y -= 1f; }
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) { freeMove.x += 1f; ballMove.x += 1f; }
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) { freeMove.x -= 1f; ballMove.x -= 1f; }
        if (Input.GetKey(KeyCode.E)) freeMove.y += 1f;
        if (Input.GetKey(KeyCode.Q)) freeMove.y -= 1f;
#endif
    }

    private void OnGUI()
    {
        Hud.Draw(
            _smoothedFps,
            SceneSwitcher.ActiveSceneName,
            SceneSwitcher.SceneNames,
            CurrentMode,
            RuntimeControls,
            BallController.BallTransform,
            sceneName => SceneSwitcher.TryLoadScene(sceneName),
            ToggleControlMode,
            SetWindRuntime,
            SetInteractionRuntime,
            (enabled, strength) => RuntimeControls.SetTrails(enabled, strength),
            () => RuntimeControls.ClearTrails()
        );
    }
}
