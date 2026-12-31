using UnityEngine;

/// <summary>
/// Centraliza os controles de runtime de vento e interação/colisão da esfera com cache dos
/// GrassGenerationController da cena (evitando FindObjectsByType durante arraste de sliders)
/// e distinção explícita dos 3 estados de interação no HUD.
/// </summary>
public sealed class GrassRuntimeControls
{
    public enum InteractionStatus
    {
        Disabled = 0,
        ArmedWaitingTarget = 1,
        Active = 2
    }

    public bool WindEnabled { get; private set; } = true;
    public float WindStrength { get; private set; } = 0.8f;
    public bool InteractionEnabled { get; private set; } = true;
    public bool TrailsEnabled { get; private set; } = true;
    public float TrailStrength { get; private set; } = 1.0f;
    public float InteractionRadius { get; private set; } = 1.8f;
    public float InteractionStrength { get; private set; } = 1.2f;
    public int CachedControllerCount => _cachedControllers != null ? _cachedControllers.Length : 0;

    private GrassGenerationController[] _cachedControllers = System.Array.Empty<GrassGenerationController>();

    public InteractionStatus GetInteractionStatus(Transform target)
    {
        if (!InteractionEnabled)
            return InteractionStatus.Disabled;
        return target != null ? InteractionStatus.Active : InteractionStatus.ArmedWaitingTarget;
    }

    public void RefreshControllerCache()
    {
        _cachedControllers = Object.FindObjectsByType<GrassGenerationController>(FindObjectsSortMode.None);
    }

    public void SyncInitialFromScene()
    {
        RefreshControllerCache();
        if (_cachedControllers.Length > 0 && _cachedControllers[0] != null)
        {
            WindEnabled = _cachedControllers[0].IsWindEnabled;
            WindStrength = Mathf.Max(0.2f, _cachedControllers[0].WindStrength);
            TrailsEnabled = _cachedControllers[0].EnableInteractionTrails;
            TrailStrength = _cachedControllers[0].TrailStrength;
        }
    }

    public void SetWind(bool enabled, float strength)
    {
        WindEnabled = enabled;
        WindStrength = Mathf.Clamp(strength, 0f, 4f);
        ApplyWindToControllers();
    }

    public void ToggleWind()
    {
        WindEnabled = !WindEnabled;
        ApplyWindToControllers();
    }

    public void SetInteraction(Transform target, bool enabled, float radius, float strength = -1f)
    {
        InteractionEnabled = enabled;
        if (radius > 0f) InteractionRadius = Mathf.Clamp(radius, 0.25f, 12f);
        if (strength >= 0f) InteractionStrength = Mathf.Clamp(strength, 0f, 5f);
        ApplyInteractionToControllers(target);
    }

    public void ToggleInteraction(Transform target)
    {
        InteractionEnabled = !InteractionEnabled;
        ApplyInteractionToControllers(target);
    }

    public void SetTrails(bool enabled, float strength = -1f)
    {
        TrailsEnabled = enabled;
        if (strength >= 0f)
            TrailStrength = Mathf.Clamp(strength, 0f, 3f);
        EnsureValidCache();
        for (int i = 0; i < _cachedControllers.Length; i++)
        {
            if (_cachedControllers[i] != null)
                _cachedControllers[i].SetInteractionTrailsEnabled(TrailsEnabled, TrailStrength);
        }
    }

    public void SetTrailsEnabled(bool enabled) => SetTrails(enabled, -1f);

    public void ClearTrails()
    {
        EnsureValidCache();
        for (int i = 0; i < _cachedControllers.Length; i++)
        {
            if (_cachedControllers[i] != null)
                _cachedControllers[i].ClearInteractionTrails();
        }
    }

    public void ApplyWindToControllers()
    {
        EnsureValidCache();
        for (int i = 0; i < _cachedControllers.Length; i++)
        {
            if (_cachedControllers[i] != null)
                _cachedControllers[i].SetWindRuntime(WindEnabled, WindStrength);
        }
    }

    public void ApplyInteractionToControllers(Transform target)
    {
        EnsureValidCache();
        if (target != null && target.TryGetComponent<GrassInteractor>(out GrassInteractor ballInteractor))
        {
            ballInteractor.InteractionActive = InteractionEnabled;
            ballInteractor.Radius = InteractionRadius;
            ballInteractor.Strength = InteractionStrength;
        }
        bool active = InteractionEnabled && (target != null || GrassInteractionManager.RegisteredCount > 0);
        for (int i = 0; i < _cachedControllers.Length; i++)
        {
            if (_cachedControllers[i] != null)
                _cachedControllers[i].SetPlayerInteraction(target, active, InteractionRadius, InteractionStrength);
        }
    }

    private void EnsureValidCache()
    {
        if (_cachedControllers == null || _cachedControllers.Length == 0)
        {
            RefreshControllerCache();
            return;
        }
        for (int i = 0; i < _cachedControllers.Length; i++)
        {
            if (_cachedControllers[i] == null)
            {
                RefreshControllerCache();
                return;
            }
        }
    }
}
