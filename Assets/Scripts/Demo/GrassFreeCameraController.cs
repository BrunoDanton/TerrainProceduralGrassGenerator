using UnityEngine;

/// <summary>
/// Controlador de câmera livre (Modo Inspetor) com recuperação automática da Main Camera após troca de cena.
/// </summary>
public sealed class GrassFreeCameraController
{
    public float Yaw { get; set; }
    public float Pitch { get; set; } = 18f;
    public Camera TrackedCamera { get; private set; }

    private bool _anglesInitialized;

    public void ResetCameraBinding()
    {
        TrackedCamera = null;
        _anglesInitialized = false;
    }

    public Camera ResolveCamera()
    {
        if (TrackedCamera == null || !TrackedCamera.isActiveAndEnabled)
        {
            TrackedCamera = Camera.main;
            if (TrackedCamera == null)
                TrackedCamera = Object.FindFirstObjectByType<Camera>();
            _anglesInitialized = false;
        }
        return TrackedCamera;
    }

    public void SyncAnglesFromCamera(Camera cam)
    {
        if (cam == null)
            return;

        Vector3 e = cam.transform.eulerAngles;
        Yaw = e.y;
        Pitch = e.x > 180f ? e.x - 360f : e.x;
        _anglesInitialized = true;
    }

    public void Step(float dt, Vector3 localMoveInput, Vector2 lookDelta, bool rightMouseHeld, bool sprint)
    {
        Camera cam = ResolveCamera();
        if (cam == null)
            return;

        if (!_anglesInitialized)
            SyncAnglesFromCamera(cam);

        if (rightMouseHeld)
        {
            Yaw += lookDelta.x;
            Pitch = Mathf.Clamp(Pitch - lookDelta.y, -85f, 85f);
            cam.transform.rotation = Quaternion.Euler(Pitch, Yaw, 0f);
        }

        if (localMoveInput.sqrMagnitude > 1e-4f)
        {
            float speed = sprint ? 32f : 12f;
            Vector3 worldMove =
                cam.transform.forward * localMoveInput.z +
                cam.transform.right * localMoveInput.x +
                Vector3.up * localMoveInput.y;
            if (worldMove.sqrMagnitude > 1e-4f)
                cam.transform.position += worldMove.normalized * (speed * dt);
        }
    }
}
