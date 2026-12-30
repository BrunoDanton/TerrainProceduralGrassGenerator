# Relatório de Validação — Sprint 11 · Colisão e Deformação Dinâmica (Módulo 06)

- **Módulo:** 6 · Interação física e dinâmica
- **Data:** 30/12/2026 | **Base:** `6c20bdc` | **Unity:** `6000.3.9f1` | **URP:** `17.3.0` | **API:** `Direct3D 12`
- **Hardware:** `AMD Ryzen 7 5700X` | `NVIDIA GeForce RTX 5060` | **Resolução do benchmark:** `1920 × 1080` (`TerrainGrassFullHD.exe`)

---

## 1. Arquitetura desacoplada implementada

```text
GrassBallController / Personagens / NPCs / Veículos
        │
        ▼
GrassInteractor ([ExecuteAlways], Sphere / Capsule / Box, velocidade e direção)
        │
        ▼
GrassInteractionManager (até 16 interatores priorizados por proximidade · 0 B GC/frame)
        │
        ▼
GrassGenerationController -> GrassIndirectURP.shader
```

- **[GrassInteractor.cs](../../../Assets/Scripts/GrassInteractor.cs):** componente acoplável a qualquer objeto com 3 formatos (`Sphere`, `Capsule`, `Box`), cálculo automático ou injetado de velocidade/direção (`SetExternalVelocity`, `StepVelocity`) e registro automático.
- **[GrassInteractionManager.cs](../../../Assets/Scripts/GrassInteractionManager.cs):** priorização top-16 por distância à câmera sem alocações GC (`0 B` em 200 iterações testadas), fallback automático para o modo legado (`_InteractionPos`) quando nenhum interator está registrado, e função de referência CPU (`EvaluateCpuDisplacement`) idêntica ao shader HLSL.
- **[GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader):** avalia até 16 interatores em loop, combinando afastamento radial + inclinação direcional proporcional à velocidade + compressão vertical natural + saturação suave para múltiplos interatores sobrepostos, preservando **raiz estritamente fixa (`bendMask = 0` na base)** e **rigidez por espécie**.
- **Integração com a demonstração ([GrassBallController.cs](../../../Assets/Scripts/Demo/GrassBallController.cs), [GrassRuntimeControls.cs](../../../Assets/Scripts/Demo/GrassRuntimeControls.cs)):** a esfera jogável acopla automaticamente um `GrassInteractor`, transmite sua velocidade real de rolagem/salto e respeita o toggle/sliders do HUD.

---

## 2. Evidência visual e deformação pura na GPU ([sprint11-interaction-metrics.md](sprint11-interaction-metrics.md))

![Deformação multi-interator: sem interatores (esquerda) vs 3 interatores simultâneos (direita)](multi-interactor-deformation.png)

- **Esquerda:** campo sem interatores (vento desligado).
- **Direita:** 3 interatores simultâneos invisíveis (sem `MeshRenderer`, garantindo medição exclusiva da vegetação): Esfera em movimento (`9 m/s`), Cápsula vertical e Caixa — **`52.702` pixels exclusivos de vegetação deformados (`22,87%` do quadro `640 × 360`)**.

---

## 3. Verificação de regressão Full HD (`1920 × 1080`, D3D12, RTX 5060, fila inicial = 0)

| Métrica | Referência Sprint 08.1 | **Sprint 11 (multi-interator)** |
|---|---:|---:|
| GPU p50 / p95 | `3,67 / 4,61 ms` | **`4,68 / 5,47 ms`** |
| CPU p50 / p95 | `4,20 / 13,70 ms` | **`4,87 / 11,78 ms`** |
| Frame Wall p50 / p95 | `4,16 / 13,67 ms` | **`4,79 / 13,85 ms` (< 16,67 ms)** |
| Folhas p50 / Quadros vazios | `569.085` / `0` | **`569.085` / `0`** |
| Memória própria | `5,44 MiB` | **`5,44 MiB` (+0,00 MiB)** |

Relatório completo: [devbuild-fullhd/course-summary.md](devbuild-fullhd/course-summary.md)

---

## 4. Testes automatizados — **103 / 103** aprovados

| Suíte | Executados | Aprovados | Falhas | Ignorados | XML |
|---|---:|---:|---:|---:|---|
| Edit Mode | 85 | **85** | 0 | 0 | [editmode-results.xml](editmode-results.xml) |
| Play Mode | 18 | **18** | 0 | 0 | [playmode-results.xml](playmode-results.xml) |
| **Total** | **103** | **103** | **0** | **0** | **100% aprovado** |

Novos testes adicionados nesta sprint:
- `Sprint11_MultiInteractor_ShapesVelocityDirectionPriorityAndZeroGc` (Edit Mode — valida top-16 por proximidade, `0 B` GC, formatos `Sphere`/`Capsule`/`Box`, amplificação e direção por velocidade, raiz fixa e saturação suave).
- `Sprint11_PlayMode_MultiInteractorGpuDeformation_AndBallVelocitySync` (Play Mode — valida 3 interatores simultâneos invisíveis deformando exclusivamente a vegetação na GPU e sincronia de velocidade da esfera jogável).
