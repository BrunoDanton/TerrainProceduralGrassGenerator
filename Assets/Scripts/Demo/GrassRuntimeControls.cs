using UnityEngine;

/// <summary>
/// Centraliza os controles de runtime de vento e interação/colisão da esfera com todos os
/// GrassGenerationController ativos na cena, sem exigir regeneração geométrica.
/// </summary>
public sealed class GrassRuntimeControls
{
    public bool WindEnabled { get; private set; } = true;
    public float WindStrength { get; private set; } = 0.8f;
    public bool InteractionEnabled { get; private set; } = true;
    public float InteractionRadius { get; private set; } = 2.8f;
    public float InteractionStrength { get; private set; } = 1.6f;

    public void SyncInitialFromScene()
    {
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl != null)
        {
            WindEnabled = ctrl.IsWindEnabled;
            WindStrength = Mathf.Max(0.2f, ctrl.WindStrength);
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

    public void ApplyWindToControllers()
    {
        GrassGenerationController[] controllers = Object.FindObjectsByType<GrassGenerationController>(FindObjectsSortMode.None);
        for (int i = 0; i < controllers.Length; i++)
        {
            controllers[i].SetWindRuntime(WindEnabled, WindStrength);
        }
    }

    public void ApplyInteractionToControllers(Transform target)
    {
        GrassGenerationController[] controllers = Object.FindObjectsByType<GrassGenerationController>(FindObjectsSortMode.None);
        bool active = InteractionEnabled && target != null;
        for (int i = 0; i < controllers.Length; i++)
        {
            controllers[i].SetPlayerInteraction(target, active, InteractionRadius, InteractionStrength);
        }
    }
}
