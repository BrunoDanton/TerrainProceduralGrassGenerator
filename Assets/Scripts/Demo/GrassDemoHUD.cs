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
        Action<bool, float> onInteractionChanged)
    {
        if (!Visible)
            return;

        string modeLabel = mode == GrassDemoController.ControlMode.PlayerBall ? "Jogador (Bola)" : "Inspetor (Livre)";
        GrassRuntimeControls.InteractionStatus status = runtimeControls.GetInteractionStatus(activeBallTarget);
        string statusText = status == GrassRuntimeControls.InteractionStatus.Active
            ? "Ativa (esfera conectada)"
            : (status == GrassRuntimeControls.InteractionStatus.ArmedWaitingTarget ? "Habilitada (aguardando esfera)" : "Desabilitada");

        GUI.Box(new Rect(14, 14, 380, 266), $"Terrain Procedural Grass · {Screen.width}×{Screen.height} · {smoothedFps:F0} FPS");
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

        bool newInter = GUI.Toggle(new Rect(26, 150, 115, 20), runtimeControls.InteractionEnabled, " I: Colisão");
        float newRadius = GUI.HorizontalSlider(new Rect(145, 154, 165, 16), runtimeControls.InteractionRadius, 1.0f, 5.0f);
        GUI.Label(new Rect(316, 150, 62, 20), $"{newRadius:F1}m");
        if (newInter != runtimeControls.InteractionEnabled || Mathf.Abs(newRadius - runtimeControls.InteractionRadius) > 0.01f)
            onInteractionChanged?.Invoke(newInter, newRadius);

        GUI.Label(new Rect(26, 174, 356, 20), $"Colisão: {statusText}");

        string controlsLine = mode == GrassDemoController.ControlMode.PlayerBall
            ? "WASD/Setas: rolar bola | Shift: correr | Espaço: pular"
            : "WASD/QE + Botão Direito: voar | Shift: rápido";
        GUI.Label(new Rect(26, 198, 356, 20), controlsLine);
        GUI.Label(new Rect(26, 218, 356, 20), mode == GrassDemoController.ControlMode.PlayerBall
            ? "Botão Direito: girar câmera | Scroll: zoom"
            : "Pressione P para controlar a bola sobre o terreno");
        GUI.Label(new Rect(26, 240, 356, 20), "Tab: ocultar HUD | Esc: sair");
    }
}
