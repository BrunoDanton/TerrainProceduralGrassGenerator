# Relatório de Validação — Sprint 02 (#3 · Fade, iluminação, vento e interação no Shader Graph · Fases 5–8)

- **Issue / Módulo:** Módulo 1 — Integração com o terreno · Entrega `#3` (Fases 5–8)
- **Data:** `29/12/2026`
- **Revisão base:** `10c3c2b` (`feat(sprint-01)`) + correções da Sprint 02
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Rastreamento completo de materiais, Shader Graph e passes HLSL

| Cena | Modo ativo | Material | Shader / SubGraphs / Includes HLSL |
|---|---|---|---|
| [SampleScene.unity](../../../Assets/Scenes/SampleScene.unity) | `ChunkMeshes` (64 m · 95 m) | [M_Grass.mat](../../../Assets/Shaders/M_Grass.mat) | [GrassShaderGraph.shadergraph](../../../Assets/Shaders/GrassShaderGraph.shadergraph) → [GrassDistanceFade.shadersubgraph](../../../Assets/Shaders/GrassDistanceFade.shadersubgraph) (`VertexDescription.Position`) + [GrassTerrainBlend.shadersubgraph](../../../Assets/Shaders/GrassTerrainBlend.shadersubgraph) (`BaseColor`, `Occlusion`, `NormalWS`) → [GrassTerrainBlendBridge.hlsl](../../../Assets/Shaders/GrassTerrainBlendBridge.hlsl) → [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl) |
| [CampoExuberante.unity](../../../Assets/Scenes/CampoExuberante.unity) | `IndirectInstanced` (16 B + Streaming · 205 m) | Instância runtime `Grass/IndirectURP` + material contínuo do Terrain | [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader) (`ForwardLit`, `ShadowCaster`, `DepthOnly`, `DepthNormals`) → [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl); terreno via [GrassTerrainContinuousLit.shader](../../../Assets/Shaders/GrassTerrainContinuousLit.shader) / [GrassTerrainContinuousLitBase.shader](../../../Assets/Shaders/GrassTerrainContinuousLitBase.shader) → [GrassTerrainContinuousPasses.hlsl](../../../Assets/Shaders/GrassTerrainContinuousPasses.hlsl) |

## 2. Divergências encontradas nas Fases 5–8 e corrigidas

| # | Componente | Divergência encontrada | Correção aplicada |
|---|---|---|---|
| 1 | [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) (`UpdateInteractionSystem`) | Quando `_interactionFadeMaterial` (`M_InteractionFade.mat`) estava atribuído (caso das duas cenas), o ramo `else if (_playerTransform != null)` nunca executava — `_InteractionPos` e `_InteractionRadius` não eram enviados aos shaders de grama. | Removido o `else`; `_InteractionPos` e `_InteractionRadius` são sempre atualizados quando `_playerTransform != null`, mantendo o blit opcional de `_InteractionMap` independente. |
| 2 | [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) + [GrassShaderGraph.shadergraph](../../../Assets/Shaders/GrassShaderGraph.shadergraph) | Com `_canInteract == false`, enviar `Vector4.zero` colocava `_InteractionPos` em `(0, 0, 0)` com `_InteractionRadius = 3 m`, fazendo o `Lerp(wind, interaction=0, mask)` do Shader Graph anular o vento em um raio de 3 m da origem mundial. | Adicionado `DisabledInteractionPos = (0, -1e6, 0, 0)` com `_InteractionRadius >= 0.01f` tanto em `Update()` quanto em `SyncShaderProperties()`, garantindo `interactionMask = 0` em todo o terreno sem risco de `NaN`. |
| 3 | [GrassTerrainBlendBridge.hlsl](../../../Assets/Shaders/GrassTerrainBlendBridge.hlsl) (`EvaluateGrassDistanceFade_float`) | Subtraía `TransformObjectToWorld(rootOS.xyz) - GetCameraPositionWS()`, enquanto `EvaluateGrassTerrainBlend_float` convertia ambos com `GetAbsolutePositionWS(...)`. | Unificado `EvaluateGrassDistanceFade_float` para usar `GetAbsolutePositionWS(...)` nos dois pontos, assegurando paridade exata entre fade geométrico, blend de cor/normais e diagnósticos em câmeras elevadas (`Distance3D` e `HorizontalXZ`). |
| 4 | [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) | `HasColorMapMismatch` existia no controlador, mas apenas `HasLegacyMeshesWithoutUV1` exibia caixa de aviso e botão de reconstrução no Inspector. | Adicionado alerta visual `[Aviso]` + botão `Reconstruir` para `HasColorMapMismatch` e inclusão no resumo `BuildDiagnosticoSummary()`. |

## 3. Passos executados e resultados (Fases 5–8)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), incluindo testes reais de GPU no Shader Graph (`M_Grass`) e diagnósticos UV1/ColorMap | **58 / 58 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Interação com `M_InteractionFade` atribuído, desativação segura sem matar vento em `(0,0,0)` e transição com vento/interação/fade/câmera elevada | **7 / 7 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
| **Fase 5 — Fade geométrico na GPU (Fade OFF vs. ON e câmera elevada)** | A `75 m > FadeEnd=70 m`, Fade ON colapsa totalmente na raiz (`0 px`); a `Y=+80 m`, `Distance3D` colapsa e `HorizontalXZ` (`10 m`) preserva visibilidade | Comprovado em pixel readback na GPU (`Sprint02_ShaderGraphGpu_...`) e em capturas comparáveis | [phase5-fade-off-vs-on.png](phase5-fade-off-vs-on.png), [phase5-elevated-camera-3d-vs-xz.png](phase5-elevated-camera-3d-vs-xz.png) |
| **Fase 6 — Mistura de cor/normais sem escurecimento duplicado na GPU** | Malha neutra vs. malha legada com cor gravada + `TerrainColorMap` com mesma luminância; normal distante converge para normal do terreno (`DebugMode=3`) | Aprovado na GPU (normal distante `0,8745` vs `0,877` sRGB esperado — erro `0,25%`; luminância idêntica sem escurecimento duplicado) | [phase6-color-and-normal-blend.png](phase6-color-and-normal-blend.png) |
| **Fase 7 — Vento + Interação no Shader Graph** | Folhas deslocam radialmente ao redor do jogador mantendo raízes fixas mesmo com `M_InteractionFade` atribuído | **`3.895` pixels** deslocados ao redor da esfera (`r=3,5 m`) e `_InteractionPos` validado em Play Mode | [phase7-wind-and-interaction.png](phase7-wind-and-interaction.png) |
| **Fase 8 — Controles do Inspector, diagnóstico sem UV1 e registros do Profiler** | Meshes sem UV1 forçam `_DistanceFadeEnabled = 0`; alertas no Inspector; medições de renderização registradas | `Sprint02_LegacyMeshesWithoutUV1_...` e `Sprint02_ColorMapMismatch_...` aprovados + medições `Camera.Render()` e Development Build (D3D12) registradas | [phase8-profiler-metrics.md](phase8-profiler-metrics.md), [baseline/README.md](../baseline/README.md) |

## 4. Evidências visuais (Fases 5–7)

### Fase 5 — Fade geométrico desligado (esq.) vs. ligado `50–90 m` com vento ativo (dir.)
![Fade geométrico desligado vs ligado](phase5-fade-off-vs-on.png)

### Fase 5 — Câmera elevada (`Y = +75 m`): `Distance3D` (esq.) vs. `HorizontalXZ` (dir.)
![Câmera elevada 3D vs HorizontalXZ](phase5-elevated-camera-3d-vs-xz.png)

### Fase 6 — Lit normal (`DebugMode=0`), Diagnóstico Fade/Blend (`DebugMode=2`) e Normais (`DebugMode=3`)
![Mistura de cor e normais](phase6-color-and-normal-blend.png)

### Fase 7 — Vento puro (esq.) vs. Vento + Interação com jogador em `r = 3,5 m` (dir.)
![Vento e interação](phase7-wind-and-interaction.png)

## 5. Validação manual da Fase 8 e limitações registradas

- **Registros de desempenho:** os tempos de renderização por cenário do Shader Graph `M_Grass` estão em [phase8-profiler-metrics.md](phase8-profiler-metrics.md) (`1,29–1,79 ms` por `Camera.Render()` em regime aquecido para `76.312` folhas / `839.432` vértices; o primeiro quadro de `Fade OFF` em `22,91 ms` inclui aquecimento de pipeline/shader no Editor). Os tempos isolados de GPU sem `ReadPixels` em Development Build D3D12 nas duas cenas constam em [docs/validacao/baseline/README.md](../baseline/README.md) (`1,62/2,37 ms` em `SampleScene` e `3,02/3,69 ms` em `CampoExuberante`).
- **Observação visual da Fase 8:** no modo `DebugMode=3` (Normais), o Shader Graph aplica iluminação PBR sobre `finalNormalWS * 0.5 + 0.5`; em cenas com luz direcional intensa, a saída sRGB fica mais clara que uma visualização puramente unlit, sem afetar a precisão do vetor normal (validado na GPU em `0,25%` de erro sem luz externa).
- **Cobertura de `GrassShaderGraph.shadergraph`:** o modo convencional (`M_Grass`) continua recebendo valores fixos de índice LOD (`0`) e `isRootFillBlade = 0` via [GrassTerrainBlendBridge.hlsl](../../../Assets/Shaders/GrassTerrainBlendBridge.hlsl), pois LOD multi-faixa e preenchimento de raiz são exclusivos do caminho principal `GrassIndirectURP`.
