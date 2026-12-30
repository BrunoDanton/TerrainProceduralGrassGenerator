using System;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Overlay e controlador leve ativo APENAS em builds standalone (nunca interfere em EditMode/PlayMode tests):
/// - Garante resolução Full HD (1920x1080) caso não sobrescrita via linha de comando;
/// - Alterna entre Modo Inspetor (câmera livre) e Modo Jogador (bola jogável com colisão na grama) via tecla P ou HUD;
/// - Permite alternar instantaneamente entre CampoMultibioma (F1), CampoExuberante (F2) e SampleScene (F3);
/// - Controles ao vivo de vento (V + slider) e interação/colisão da bola (I + slider de raio) para testar física da vegetação.
/// </summary>
public class GrassSceneSwitcherOverlay : MonoBehaviour
{
    public enum ControlMode
    {
        Inspector = 0,
        PlayerBall = 1
    }

    private static readonly string[] SceneNames = { "CampoMultibioma", "CampoExuberante", "SampleScene" };
    private static GrassSceneSwitcherOverlay _instance;

    private ControlMode _mode = ControlMode.Inspector;
    private bool _showHud = true;
    private float _smoothedFps = 60f;

    // Câmera livre (Inspetor) e órbita (Jogador)
    private float _yaw;
    private float _pitch = 18f;
    private bool _camAnglesInitialized;
    private float _followDistance = 6.2f;

    // Bola jogável
    private const float BallRadius = 0.55f;
    private GameObject _playerBall;
    private Material _ballMaterial;
    private Vector3 _ballVelocityXZ;
    private float _ballVerticalVelocity;
    private float _ballHeightOffset;

    // Controles ao vivo de vento e colisão com a vegetação
    private bool _windEnabled = true;
    private float _windStrength = 0.8f;
    private bool _interactionEnabled = true;
    private float _interactionRadius = 2.8f;
    private float _interactionStrength = 1.6f;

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
        SyncInitialControllerState();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_playerBall != null) Destroy(_playerBall);
        if (_ballMaterial != null) Destroy(_ballMaterial);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _camAnglesInitialized = false;
        if (_playerBall != null)
        {
            Destroy(_playerBall);
            _playerBall = null;
        }
        _ballVelocityXZ = Vector3.zero;
        _ballVerticalVelocity = 0f;
        _ballHeightOffset = 0f;

        SyncInitialControllerState();
        if (_mode == ControlMode.PlayerBall)
        {
            EnsurePlayerBallSpawned();
            ApplyInteractionToControllers();
        }
    }

    private void SyncInitialControllerState()
    {
        GrassGenerationController ctrl = FindFirstObjectByType<GrassGenerationController>();
        if (ctrl != null)
        {
            _windEnabled = ctrl.IsWindEnabled;
            _windStrength = Mathf.Max(0.2f, ctrl.WindStrength);
        }
    }

    private void Update()
    {
        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        _smoothedFps = Mathf.Lerp(_smoothedFps, 1f / dt, 0.08f);

        HandleHotkeys();

        if (FindFirstObjectByType<GrassValidationCourse>() != null)
            return;

        if (_mode == ControlMode.PlayerBall)
            UpdatePlayerBallMode(dt);
        else
            UpdateInspectorFreeCamera(dt);
    }

    private void HandleHotkeys()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f1Key.wasPressedThisFrame) TryLoadScene(SceneNames[0]);
            else if (kb.f2Key.wasPressedThisFrame) TryLoadScene(SceneNames[1]);
            else if (kb.f3Key.wasPressedThisFrame) TryLoadScene(SceneNames[2]);
            else if (kb.pKey.wasPressedThisFrame) ToggleControlMode();
            else if (kb.vKey.wasPressedThisFrame) { _windEnabled = !_windEnabled; ApplyWindToControllers(); }
            else if (kb.iKey.wasPressedThisFrame) { _interactionEnabled = !_interactionEnabled; ApplyInteractionToControllers(); }
            else if (kb.tabKey.wasPressedThisFrame) _showHud = !_showHud;
            else if (kb.escapeKey.wasPressedThisFrame) Application.Quit();
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F1)) TryLoadScene(SceneNames[0]);
        else if (Input.GetKeyDown(KeyCode.F2)) TryLoadScene(SceneNames[1]);
        else if (Input.GetKeyDown(KeyCode.F3)) TryLoadScene(SceneNames[2]);
        else if (Input.GetKeyDown(KeyCode.P)) ToggleControlMode();
        else if (Input.GetKeyDown(KeyCode.V)) { _windEnabled = !_windEnabled; ApplyWindToControllers(); }
        else if (Input.GetKeyDown(KeyCode.I)) { _interactionEnabled = !_interactionEnabled; ApplyInteractionToControllers(); }
        else if (Input.GetKeyDown(KeyCode.Tab)) _showHud = !_showHud;
        else if (Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
#endif
    }

    private void ToggleControlMode()
    {
        if (_mode == ControlMode.Inspector)
        {
            _mode = ControlMode.PlayerBall;
            EnsurePlayerBallSpawned();
            _interactionEnabled = true;
            ApplyInteractionToControllers();
            _pitch = Mathf.Clamp(_pitch, 12f, 38f);
        }
        else
        {
            _mode = ControlMode.Inspector;
            // Mantém a bola estacionada no terreno para permitir inspecionar a abertura da grama de cima
        }
    }

    private void EnsurePlayerBallSpawned()
    {
        if (_playerBall != null)
            return;

        _playerBall = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _playerBall.name = "__PlayableGrassBall";
        _playerBall.transform.localScale = Vector3.one * (BallRadius * 2f);

        if (_ballMaterial == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _ballMaterial = new Material(lit)
            {
                color = new Color(0.84f, 0.85f, 0.88f, 1f)
            };
            _ballMaterial.SetFloat("_Smoothness", 0.55f);
            _ballMaterial.SetFloat("_Metallic", 0.15f);
        }

        Renderer r = _playerBall.GetComponent<Renderer>();
        if (r != null)
            r.sharedMaterial = _ballMaterial;

        // Posiciona a bola no terreno logo à frente da câmera atual (ou no centro do terreno)
        Vector3 spawnPos = new Vector3(64f, 0f, 64f);
        Camera cam = Camera.main;
        Terrain terrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();
        if (cam != null)
        {
            Vector3 flatFwd = new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
            spawnPos = cam.transform.position + flatFwd.normalized * 8f;
        }
        else if (terrain != null && terrain.terrainData != null)
        {
            Vector3 tp = terrain.transform.position;
            Vector3 ts = terrain.terrainData.size;
            spawnPos = new Vector3(tp.x + ts.x * 0.35f, 0f, tp.z + ts.z * 0.35f);
        }

        spawnPos = ClampToTerrainSurface(terrain, spawnPos, 0f);
        _playerBall.transform.position = spawnPos;
        _ballVelocityXZ = Vector3.zero;
        _ballVerticalVelocity = 0f;
        _ballHeightOffset = 0f;
    }

    private void UpdatePlayerBallMode(float dt)
    {
        EnsurePlayerBallSpawned();
        if (_playerBall == null)
            return;

        Camera cam = Camera.main;
        Terrain terrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();

        if (cam != null && !_camAnglesInitialized)
        {
            Vector3 e = cam.transform.eulerAngles;
            _yaw = e.y;
            _pitch = Mathf.Clamp(e.x > 180f ? e.x - 360f : e.x, 8f, 50f);
            _camAnglesInitialized = true;
        }

        Vector2 moveInput = Vector2.zero;
        bool sprint = false;
        bool jumpPressed = false;
        float scrollDelta = 0f;

#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * 0.20f;
                _pitch = Mathf.Clamp(_pitch - delta.y * 0.20f, 5f, 75f);
            }
            scrollDelta = mouse.scroll.ReadValue().y * 0.004f;
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveInput.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveInput.y -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveInput.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveInput.x -= 1f;
            sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            jumpPressed = kb.spaceKey.wasPressedThisFrame;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetMouseButton(1))
        {
            _yaw += Input.GetAxis("Mouse X") * 2.5f;
            _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 2.5f, 5f, 75f);
        }
        scrollDelta = Input.mouseScrollDelta.y * 0.5f;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) moveInput.y += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) moveInput.y -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) moveInput.x += 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) moveInput.x -= 1f;
        sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        jumpPressed = Input.GetKeyDown(KeyCode.Space);
#endif

        if (Mathf.Abs(scrollDelta) > 1e-4f)
            _followDistance = Mathf.Clamp(_followDistance - scrollDelta, 3.0f, 16.0f);

        // Direção horizontal alinhada ao yaw da câmera
        Quaternion yawRot = Quaternion.Euler(0f, _yaw, 0f);
        Vector3 fwd = yawRot * Vector3.forward;
        Vector3 right = yawRot * Vector3.right;
        Vector3 wishDir = fwd * moveInput.y + right * moveInput.x;
        if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();

        float targetSpeed = sprint ? 16f : 7.5f;
        Vector3 targetVel = wishDir * targetSpeed;
        float accel = wishDir.sqrMagnitude > 0.01f ? 10f : 7f;
        _ballVelocityXZ = Vector3.Lerp(_ballVelocityXZ, targetVel, 1f - Mathf.Exp(-accel * dt));

        // Pulo simples para testar contato e descompressão da vegetação
        if (jumpPressed && _ballHeightOffset <= 0.02f)
            _ballVerticalVelocity = 6.2f;

        if (_ballHeightOffset > 0f || _ballVerticalVelocity > 0f)
        {
            _ballVerticalVelocity -= 18f * dt;
            _ballHeightOffset += _ballVerticalVelocity * dt;
            if (_ballHeightOffset < 0f)
            {
                _ballHeightOffset = 0f;
                _ballVerticalVelocity = 0f;
            }
        }

        Vector3 nextPos = _playerBall.transform.position + _ballVelocityXZ * dt;
        nextPos = ClampToTerrainSurface(terrain, nextPos, _ballHeightOffset);
        _playerBall.transform.position = nextPos;

        // Rolagem visual coerente com o deslocamento no solo
        float speedMag = _ballVelocityXZ.magnitude;
        if (speedMag > 0.02f)
        {
            Vector3 rollAxis = Vector3.Cross(Vector3.up, _ballVelocityXZ.normalized);
            float rollDeg = (speedMag * dt / BallRadius) * Mathf.Rad2Deg;
            _playerBall.transform.Rotate(rollAxis, rollDeg, Space.World);
        }

        // Câmera em terceira pessoa suave orbitando a bola
        if (cam != null)
        {
            Quaternion orbitRot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 focus = _playerBall.transform.position + Vector3.up * 0.65f;
            Vector3 desiredCamPos = focus - (orbitRot * Vector3.forward) * _followDistance;

            // Impede a câmera de atravessar o relevo do terreno
            if (terrain != null && terrain.terrainData != null)
            {
                float terrainY = terrain.SampleHeight(desiredCamPos) + terrain.transform.position.y + 0.6f;
                if (desiredCamPos.y < terrainY) desiredCamPos.y = terrainY;
            }

            cam.transform.position = Vector3.Lerp(cam.transform.position, desiredCamPos, 1f - Mathf.Exp(-14f * dt));
            cam.transform.LookAt(focus);
        }
    }

    private void UpdateInspectorFreeCamera(float dt)
    {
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

    private static Vector3 ClampToTerrainSurface(Terrain terrain, Vector3 worldPos, float extraHeight)
    {
        if (terrain == null || terrain.terrainData == null)
        {
            worldPos.y = BallRadius + extraHeight;
            return worldPos;
        }

        Vector3 tp = terrain.transform.position;
        Vector3 ts = terrain.terrainData.size;
        float margin = BallRadius + 0.5f;
        worldPos.x = Mathf.Clamp(worldPos.x, tp.x + margin, tp.x + ts.x - margin);
        worldPos.z = Mathf.Clamp(worldPos.z, tp.z + margin, tp.z + ts.z - margin);
        worldPos.y = terrain.SampleHeight(worldPos) + tp.y + BallRadius + extraHeight;
        return worldPos;
    }

    private void ApplyInteractionToControllers()
    {
        GrassGenerationController[] controllers = FindObjectsByType<GrassGenerationController>(FindObjectsSortMode.None);
        Transform target = _playerBall != null ? _playerBall.transform : null;
        for (int i = 0; i < controllers.Length; i++)
        {
            controllers[i].SetPlayerInteraction(target, _interactionEnabled && target != null, _interactionRadius, _interactionStrength);
        }
    }

    private void ApplyWindToControllers()
    {
        GrassGenerationController[] controllers = FindObjectsByType<GrassGenerationController>(FindObjectsSortMode.None);
        for (int i = 0; i < controllers.Length; i++)
        {
            controllers[i].SetWindRuntime(_windEnabled, _windStrength);
        }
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
        string modeLabel = _mode == ControlMode.PlayerBall ? "Jogador (Bola)" : "Inspetor (Livre)";

        GUI.Box(new Rect(14, 14, 366, 250), $"Terrain Procedural Grass · {Screen.width}×{Screen.height} · {_smoothedFps:F0} FPS");
        GUI.Label(new Rect(26, 38, 340, 20), $"Cena: {activeName}  |  Modo: {modeLabel}");

        // Troca de cenas
        for (int i = 0; i < SceneNames.Length; i++)
        {
            float bx = 24 + i * 116;
            if (GUI.Button(new Rect(bx, 60, 110, 24), $"F{i + 1}: {SceneNames[i].Replace("Campo", "")}"))
                TryLoadScene(SceneNames[i]);
        }

        // Alternância Inspetor <-> Jogador (Bola)
        string toggleBtn = _mode == ControlMode.Inspector
            ? "P: Entrar no Modo Jogador (Bola)"
            : "P: Voltar ao Modo Inspetor (Livre)";
        if (GUI.Button(new Rect(24, 90, 344, 28), toggleBtn))
            ToggleControlMode();

        // Controles ao vivo de vento
        bool newWind = GUI.Toggle(new Rect(26, 124, 115, 20), _windEnabled, " V: Vento");
        float newWindStr = GUI.HorizontalSlider(new Rect(145, 128, 155, 16), _windStrength, 0f, 2.5f);
        GUI.Label(new Rect(306, 124, 62, 20), $"{newWindStr:F2}");
        if (newWind != _windEnabled || Mathf.Abs(newWindStr - _windStrength) > 0.005f)
        {
            _windEnabled = newWind;
            _windStrength = newWindStr;
            ApplyWindToControllers();
        }

        // Controles ao vivo de colisão/interação da bola
        bool newInter = GUI.Toggle(new Rect(26, 150, 115, 20), _interactionEnabled, " I: Colisão");
        float newRadius = GUI.HorizontalSlider(new Rect(145, 154, 155, 16), _interactionRadius, 1.0f, 5.0f);
        GUI.Label(new Rect(306, 150, 62, 20), $"{newRadius:F1}m");
        if (newInter != _interactionEnabled || Mathf.Abs(newRadius - _interactionRadius) > 0.01f)
        {
            _interactionEnabled = newInter;
            _interactionRadius = newRadius;
            if (_interactionEnabled && _playerBall == null) EnsurePlayerBallSpawned();
            ApplyInteractionToControllers();
        }

        string controlsLine = _mode == ControlMode.PlayerBall
            ? "WASD/Setas: rolar bola | Shift: correr | Espaço: pular"
            : "WASD/QE + Botão Direito: voar | Shift: rápido";
        GUI.Label(new Rect(26, 180, 344, 20), controlsLine);
        GUI.Label(new Rect(26, 200, 344, 20), _mode == ControlMode.PlayerBall
            ? "Botão Direito: girar câmera | Scroll: zoom"
            : "Pressione P para controlar a bola sobre o terreno");
        GUI.Label(new Rect(26, 224, 344, 20), "Tab: ocultar HUD | Esc: sair");
    }
}
