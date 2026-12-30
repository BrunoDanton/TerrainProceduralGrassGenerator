using UnityEngine;

/// <summary>
/// Controla o ciclo de vida da esfera jogável (sem duplicação), física simples apoiada no Terrain,
/// rolagem visual e câmera em terceira pessoa com órbita/zoom.
/// </summary>
public sealed class GrassBallController
{
    public const string BallObjectName = "__PlayableGrassBall";
    public const float BallRadius = 0.55f;

    public GameObject BallObject { get; private set; }
    public Transform BallTransform => BallObject != null ? BallObject.transform : null;
    public GrassInteractor BallInteractor { get; private set; }
    public float FollowDistance { get; set; } = 6.2f;
    public Vector3 HorizontalVelocity => _velocityXZ;

    private Material _ballMaterial;
    private Vector3 _velocityXZ;
    private float _verticalVelocity;
    private float _heightOffset;

    public GameObject EnsureBallSpawned(Camera referenceCamera, Terrain terrain)
    {
        if (BallObject != null)
            return BallObject;

        // Garante ausência de esferas órfãs duplicadas na cena
        GameObject existing = GameObject.Find(BallObjectName);
        if (existing != null)
        {
            BallObject = existing;
            return BallObject;
        }

        BallObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        BallObject.name = BallObjectName;
        BallObject.transform.localScale = Vector3.one * (BallRadius * 2f);

        if (_ballMaterial == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (lit != null)
            {
                _ballMaterial = new Material(lit)
                {
                    color = new Color(0.84f, 0.85f, 0.88f, 1f)
                };
                _ballMaterial.SetFloat("_Smoothness", 0.55f);
                _ballMaterial.SetFloat("_Metallic", 0.15f);
            }
        }

        Renderer r = BallObject.GetComponent<Renderer>();
        if (r != null && _ballMaterial != null)
            r.sharedMaterial = _ballMaterial;

        Vector3 spawnPos = new Vector3(64f, 0f, 64f);
        if (referenceCamera != null)
        {
            Vector3 flatFwd = new Vector3(referenceCamera.transform.forward.x, 0f, referenceCamera.transform.forward.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
            spawnPos = referenceCamera.transform.position + flatFwd.normalized * 8f;
        }
        else if (terrain != null && terrain.terrainData != null)
        {
            Vector3 tp = terrain.transform.position;
            Vector3 ts = terrain.terrainData.size;
            spawnPos = new Vector3(tp.x + ts.x * 0.35f, 0f, tp.z + ts.z * 0.35f);
        }

        BallObject.transform.position = ClampToTerrainSurface(terrain, spawnPos, 0f);
        BallInteractor = BallObject.GetComponent<GrassInteractor>() ?? BallObject.AddComponent<GrassInteractor>();
        BallInteractor.Shape = GrassInteractorShape.Sphere;
        BallInteractor.Radius = 2.8f;
        BallInteractor.Strength = 1.6f;
        BallInteractor.VelocityInfluence = 0.85f;
        BallInteractor.MaxSpeedReference = 12f;
        ResetMotion();
        return BallObject;
    }

    public void DespawnBall()
    {
        if (BallObject != null)
        {
            // Renomeia e desativa antes de Destroy() (que em PlayMode só conclui ao fim do frame)
            // para evitar que GameObject.Find(BallObjectName) recupere uma esfera em destruição.
            BallObject.name = BallObjectName + "_Disposed";
            BallObject.SetActive(false);
            if (Application.isPlaying)
                Object.Destroy(BallObject);
            else
                Object.DestroyImmediate(BallObject);
            BallObject = null;
            BallInteractor = null;
        }
        ResetMotion();
    }

    public void Dispose()
    {
        DespawnBall();
        if (_ballMaterial != null)
        {
            if (Application.isPlaying)
                Object.Destroy(_ballMaterial);
            else
                Object.DestroyImmediate(_ballMaterial);
            _ballMaterial = null;
        }
    }

    public void ResetMotion()
    {
        _velocityXZ = Vector3.zero;
        _verticalVelocity = 0f;
        _heightOffset = 0f;
    }

    public void Step(
        float dt,
        Vector2 moveInput,
        Vector2 orbitDelta,
        bool rightMouseHeld,
        float scrollDelta,
        bool sprint,
        bool jumpPressed,
        GrassFreeCameraController cameraController,
        Terrain terrain)
    {
        Camera cam = cameraController.ResolveCamera();
        EnsureBallSpawned(cam, terrain);
        if (BallObject == null)
            return;

        if (rightMouseHeld)
        {
            cameraController.Yaw += orbitDelta.x;
            cameraController.Pitch = Mathf.Clamp(cameraController.Pitch - orbitDelta.y, 5f, 75f);
        }

        if (Mathf.Abs(scrollDelta) > 1e-4f)
            FollowDistance = Mathf.Clamp(FollowDistance - scrollDelta, 3.0f, 16.0f);

        Quaternion yawRot = Quaternion.Euler(0f, cameraController.Yaw, 0f);
        Vector3 wishDir = (yawRot * Vector3.forward) * moveInput.y + (yawRot * Vector3.right) * moveInput.x;
        if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();

        float targetSpeed = sprint ? 16f : 7.5f;
        Vector3 targetVel = wishDir * targetSpeed;
        float accel = wishDir.sqrMagnitude > 0.01f ? 10f : 7f;
        _velocityXZ = Vector3.Lerp(_velocityXZ, targetVel, 1f - Mathf.Exp(-accel * dt));

        if (jumpPressed && _heightOffset <= 0.02f)
            _verticalVelocity = 6.2f;

        if (_heightOffset > 0f || _verticalVelocity > 0f)
        {
            _verticalVelocity -= 18f * dt;
            _heightOffset += _verticalVelocity * dt;
            if (_heightOffset < 0f)
            {
                _heightOffset = 0f;
                _verticalVelocity = 0f;
            }
        }

        Vector3 nextPos = BallObject.transform.position + _velocityXZ * dt;
        BallObject.transform.position = ClampToTerrainSurface(terrain, nextPos, _heightOffset);

        if (BallInteractor != null)
            BallInteractor.SetExternalVelocity(_velocityXZ + Vector3.up * _verticalVelocity);

        float speedMag = _velocityXZ.magnitude;
        if (speedMag > 0.02f)
        {
            Vector3 rollAxis = Vector3.Cross(Vector3.up, _velocityXZ.normalized);
            float rollDeg = (speedMag * dt / BallRadius) * Mathf.Rad2Deg;
            BallObject.transform.Rotate(rollAxis, rollDeg, Space.World);
        }

        if (cam != null)
        {
            float clampedPitch = Mathf.Clamp(cameraController.Pitch, 5f, 75f);
            Quaternion orbitRot = Quaternion.Euler(clampedPitch, cameraController.Yaw, 0f);
            Vector3 focus = BallObject.transform.position + Vector3.up * 0.65f;
            Vector3 desiredCamPos = focus - (orbitRot * Vector3.forward) * FollowDistance;

            if (terrain != null && terrain.terrainData != null)
            {
                float terrainY = terrain.SampleHeight(desiredCamPos) + terrain.transform.position.y + 0.6f;
                if (desiredCamPos.y < terrainY) desiredCamPos.y = terrainY;
            }

            cam.transform.position = Vector3.Lerp(cam.transform.position, desiredCamPos, 1f - Mathf.Exp(-14f * dt));
            cam.transform.LookAt(focus);
        }
    }

    public static Vector3 ClampToTerrainSurface(Terrain terrain, Vector3 worldPos, float extraHeight)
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
}
