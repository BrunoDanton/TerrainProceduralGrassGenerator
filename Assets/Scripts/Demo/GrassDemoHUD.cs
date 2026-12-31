using System;
using UnityEngine;

/// <summary>
/// Renderiza o HUD compacto da demonstração Full HD (troca de cenas, modo Inspetor/Jogador,
/// vento e colisão em tempo real com distinção dos 3 estados de interação).
/// </summary>
public sealed class GrassDemoHUD
{
    public bool Visible { get; set; } = true;

    public void ToggleVisible() => Visible = !Visible;

    public void Draw(
        float smoothedFps,
        string activeSceneName,
        string[] sceneNames,
        GrassDemoController.ControlMode mode,
        GrassRuntimeControls runtimeControls,
        Transform activeBallTarget,
        Action<string> onLoadScene,
        Action onToggleMode,
        Action<bool, float> onWindChanged,
        Action<bool, float, float> onInteractionChanged,
        Action<bool, float> onTrailsChanged = null,
        Action onClearTrails = null)
    {
        if (!Visible)
            return;

        string modeLabel = mode == GrassDemoController.ControlMode.PlayerBall ? "Jogador (Bola)" : "Inspetor (Livre)";
        GrassRuntimeControls.InteractionStatus status = runtimeControls.GetInteractionStatus(activeBallTarget);
        string statusText = status == GrassRuntimeControls.InteractionStatus.Active
            ? "Ativa (esfera conectada)"
            : (status == GrassRuntimeControls.InteractionStatus.ArmedWaitingTarget ? "Habilitada (aguardando esfera)" : "Desabilitada");

        GUI.Box(new Rect(14, 14, 380, 344), $"Terrain Procedural Grass · {Screen.width}×{Screen.height} · {smoothedFps:F0} FPS");
        GUI.Label(new Rect(26, 38, 356, 20), $"Cena: {activeSceneName}  |  Modo: {modeLabel}");

        for (int i = 0; i < sceneNames.Length; i++)
        {
            float bx = 24 + i * 120;
            if (GUI.Button(new Rect(bx, 60, 114, 24), $"F{i + 1}: {sceneNames[i].Replace("Campo", "")}"))
                onLoadScene?.Invoke(sceneNames[i]);
        }

        string toggleBtn = mode == GrassDemoController.ControlMode.Inspector
            ? "P: Entrar no Modo Jogador (Bola)"
            : "P: Voltar ao Modo Inspetor (Livre)";
        if (GUI.Button(new Rect(24, 90, 354, 28), toggleBtn))
            onToggleMode?.Invoke();

        bool newWind = GUI.Toggle(new Rect(26, 124, 115, 20), runtimeControls.WindEnabled, " V: Vento");
        float newWindStr = GUI.HorizontalSlider(new Rect(145, 128, 165, 16), runtimeControls.WindStrength, 0f, 2.5f);
        GUI.Label(new Rect(316, 124, 62, 20), $"{newWindStr:F2}");
        if (newWind != runtimeControls.WindEnabled || Mathf.Abs(newWindStr - runtimeControls.WindStrength) > 0.005f)
            onWindChanged?.Invoke(newWind, newWindStr);

        bool newInter = GUI.Toggle(new Rect(26, 150, 115, 20), runtimeControls.InteractionEnabled, " I: Colisão (Raio)");
        float newRadius = GUI.HorizontalSlider(new Rect(145, 154, 165, 16), runtimeControls.InteractionRadius, 0.5f, 8.0f);
        GUI.Label(new Rect(316, 150, 62, 20), $"{newRadius:F1}m");

        GUI.Label(new Rect(32, 174, 109, 20), "Força interação");
        float newInterStr = GUI.HorizontalSlider(new Rect(145, 178, 165, 16), runtimeControls.InteractionStrength, 0f, 5.0f);
        GUI.Label(new Rect(316, 174, 62, 20), $"{newInterStr:F2}");

        if (newInter != runtimeControls.InteractionEnabled
            || Mathf.Abs(newRadius - runtimeControls.InteractionRadius) > 0.01f
            || Mathf.Abs(newInterStr - runtimeControls.InteractionStrength) > 0.01f)
            onInteractionChanged?.Invoke(newInter, newRadius, newInterStr);

        GUI.Label(new Rect(26, 198, 356, 20), $"Colisão: {statusText}");

        bool newTrails = GUI.Toggle(new Rect(26, 220, 175, 20), runtimeControls.TrailsEnabled, " Rastros elásticos");
        if (GUI.Button(new Rect(220, 218, 158, 22), "Limpar rastros"))
            onClearTrails?.Invoke();

        GUI.Label(new Rect(32, 244, 109, 20), "Força do rastro");
        float newTrailStr = GUI.HorizontalSlider(new Rect(145, 248, 165, 16), runtimeControls.TrailStrength, 0f, 3.0f);
        GUI.Label(new Rect(316, 244, 62, 20), $"{newTrailStr:F2}");

        if (newTrails != runtimeControls.TrailsEnabled || Mathf.Abs(newTrailStr - runtimeControls.TrailStrength) > 0.01f)
            onTrailsChanged?.Invoke(newTrails, newTrailStr);

        string controlsLine = mode == GrassDemoController.ControlMode.PlayerBall
            ? "WASD/Setas: rolar bola | Shift: correr | Espaço: pular"
            : "WASD/QE + Botão Direito: voar | Shift: rápido";
        GUI.Label(new Rect(26, 270, 356, 20), controlsLine);
        GUI.Label(new Rect(26, 290, 356, 20), mode == GrassDemoController.ControlMode.PlayerBall
            ? "Botão Direito: girar câmera | Scroll: zoom"
            : "Pressione P para controlar a bola sobre o terreno");
        GUI.Label(new Rect(26, 312, 356, 20), "Tab: ocultar HUD | Esc: sair");
    }
}
