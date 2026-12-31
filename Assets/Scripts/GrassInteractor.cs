using UnityEngine;

/// <summary>
/// Formato do volume de colisão/interação com a vegetação (Sprint 11).
/// </summary>
public enum GrassInteractorShape
{
    Sphere = 0,
    Capsule = 1,
    Box = 2
}

/// <summary>
/// Componente acoplável a qualquer GameObject (esfera jogável, personagem, NPC, veículo ou obstáculo)
/// para deformar a vegetação dinamicamente conforme posição, formato, velocidade e direção do movimento.
/// Registra-se automaticamente no GrassInteractionManager.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class GrassInteractor : MonoBehaviour
{
    [Header("Formato e Alcance")]
    [SerializeField] private GrassInteractorShape _shape = GrassInteractorShape.Sphere;
    [SerializeField] private Vector3 _centerOffset = Vector3.zero;
    [Range(0.1f, 15f)] [SerializeField] private float _radius = 1.8f;
    [Range(0.1f, 10f)] [SerializeField] private float _capsuleHalfHeight = 0.9f;
    [SerializeField] private Vector3 _boxHalfExtents = new Vector3(1.2f, 0.8f, 2.0f);

    [Header("Deformação e Velocidade")]
    [Range(0f, 5f)] [SerializeField] private float _strength = 1.6f;
    [Range(0f, 2f)] [SerializeField] private float _velocityInfluence = 0.85f;
    [Range(1f, 40f)] [SerializeField] private float _maxSpeedReference = 10f;
    [SerializeField] private bool _interactionActive = true;

    private Vector3 _previousWorldPos;
    private bool _hasPreviousPos;
    private Vector3 _lastTrailSimulatedPos;
    private bool _hasLastTrailSimulatedPos;
    private Vector3 _computedVelocity;
    private bool _hasExternalVelocity;
    private Vector3 _externalVelocity;

    public GrassInteractorShape Shape { get => _shape; set => _shape = value; }
    public Vector3 CenterOffset { get => _centerOffset; set => _centerOffset = value; }
    public float Radius { get => Mathf.Clamp(_radius, 0.1f, 15f); set => _radius = Mathf.Clamp(value, 0.1f, 15f); }
    public float CapsuleHalfHeight { get => Mathf.Clamp(_capsuleHalfHeight, 0.1f, 10f); set => _capsuleHalfHeight = Mathf.Clamp(value, 0.1f, 10f); }
    public Vector3 BoxHalfExtents
    {
        get => new Vector3(Mathf.Max(0.1f, _boxHalfExtents.x), Mathf.Max(0.1f, _boxHalfExtents.y), Mathf.Max(0.1f, _boxHalfExtents.z));
        set => _boxHalfExtents = new Vector3(Mathf.Max(0.1f, value.x), Mathf.Max(0.1f, value.y), Mathf.Max(0.1f, value.z));
    }
    public float Strength { get => Mathf.Clamp(_strength, 0f, 5f); set => _strength = Mathf.Clamp(value, 0f, 5f); }
    public float VelocityInfluence { get => Mathf.Clamp(_velocityInfluence, 0f, 2f); set => _velocityInfluence = Mathf.Clamp(value, 0f, 2f); }
    public float MaxSpeedReference { get => Mathf.Clamp(_maxSpeedReference, 1f, 40f); set => _maxSpeedReference = Mathf.Clamp(value, 1f, 40f); }
    public bool InteractionActive { get => _interactionActive && isActiveAndEnabled; set => _interactionActive = value; }

    public Vector3 WorldCenter => transform.TransformPoint(_centerOffset);
    public Vector3 PreviousWorldCenter => _hasPreviousPos ? _previousWorldPos : WorldCenter;
    public bool HasPreviousWorldCenter => _hasPreviousPos;
    public Vector3 LastTrailSimulatedWorldCenter => _hasLastTrailSimulatedPos ? _lastTrailSimulatedPos : WorldCenter;
    public bool HasLastTrailSimulatedPos => _hasLastTrailSimulatedPos;
    public Vector3 CurrentVelocity => _hasExternalVelocity ? _externalVelocity : _computedVelocity;
    public float CurrentSpeed => CurrentVelocity.magnitude;
    public Vector3 MovementDirection => CurrentSpeed > 1e-4f ? CurrentVelocity / CurrentSpeed : Vector3.zero;

    /// <summary>
    /// Permite que controladores físicos ou testes injetem a velocidade exata do objeto (ex.: GrassBallController).
    /// </summary>
    public void SetExternalVelocity(Vector3 velocity)
    {
        _hasExternalVelocity = true;
        _externalVelocity = velocity;
    }

    public void ClearExternalVelocity()
    {
        _hasExternalVelocity = false;
        _externalVelocity = Vector3.zero;
    }

    /// <summary>
    /// Atualiza a velocidade estimada de forma determinística (útil tanto em LateUpdate quanto em testes passo-a-passo).
    /// </summary>
    public void StepVelocity(float dt)
    {
        Vector3 now = WorldCenter;
        if (_hasPreviousPos && dt > 1e-5f)
        {
            Vector3 instant = (now - _previousWorldPos) / dt;
            _computedVelocity = Vector3.Lerp(_computedVelocity, instant, Mathf.Clamp01(dt * 18f));
        }
        else
        {
            _computedVelocity = Vector3.zero;
        }
        _previousWorldPos = now;
        _hasPreviousPos = true;
    }

    public void CommitTrailSimulatedPosition(Vector3 worldCenter)
    {
        _lastTrailSimulatedPos = worldCenter;
        _hasLastTrailSimulatedPos = true;
    }

    public void ResetTrailPositionHistory()
    {
        _lastTrailSimulatedPos = WorldCenter;
        _hasLastTrailSimulatedPos = false;
    }

    public void ResetVelocityTracking()
    {
        _previousWorldPos = WorldCenter;
        _hasPreviousPos = true;
        _lastTrailSimulatedPos = WorldCenter;
        _hasLastTrailSimulatedPos = false;
        _computedVelocity = Vector3.zero;
        _externalVelocity = Vector3.zero;
    }

    private void OnEnable()
    {
        ResetVelocityTracking();
        GrassInteractionManager.Register(this);
    }

    private void OnDisable()
    {
        ResetTrailPositionHistory();
        GrassInteractionManager.Unregister(this);
    }

    private void OnDestroy()
    {
        GrassInteractionManager.Unregister(this);
    }

    private void LateUpdate()
    {
        if (!_hasExternalVelocity)
        {
            StepVelocity(Time.deltaTime);
        }
        else
        {
            // Mantém o histórico de posição atualizado mesmo quando a velocidade vem de controlador externo (ex.: GrassBallController)
            _previousWorldPos = WorldCenter;
            _hasPreviousPos = true;
        }
    }

    /// <summary>
    /// Retorna o raio envolvente máximo do volume para priorização espacial e early-out.
    /// </summary>
    public float GetBoundingRadius()
    {
        switch (_shape)
        {
            case GrassInteractorShape.Capsule:
                return Radius + CapsuleHalfHeight;
            case GrassInteractorShape.Box:
                return BoxHalfExtents.magnitude;
            default:
                return Radius;
        }
    }
}
