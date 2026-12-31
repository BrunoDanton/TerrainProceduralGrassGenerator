# Relatório de Validação — Sprint 12 · Rastros Temporários e Recuperação Elástica (`#19`)

## 1. Resumo Executivo

A Sprint 12 implementou o mapa de interação dinâmica na GPU (`GrassTrailMapSystem` + `GrassTrailSimulation.compute`), a recuperação elástica amortecida configurável **por espécie**, o acúmulo de impactos consecutivos com limite suave e amassamento parcial, e a preservação de rastros durante o descarregamento/recarga de chunks respeitando o tempo decorrido.

- **Testes automatizados:** **120/120 aprovados** (`98` Edit Mode + `22` Play Mode, `0` falhas, `0` ignorados).
- **Sequência visual (`CampoMultibioma`, `960 × 540`, vento desligado):** rastro visível após retirada da esfera (`3,251%`), aprofundamento em 4 impactos repetidos (`3,688%`), recuperação intermediária em `+6,0 s` (`1,798%`) e retorno exato à posição de repouso (`0,0000%`).
- **Benchmark Full HD (`1920 × 1080`, Direct3D 12, RTX 5060, `CampoMultibioma`, streaming Async Burst):** `GPU p50/p95 = 4,77 / 5,71 ms`, `CPU p50/p95 = 5,00 / 7,55 ms`, `Frame Wall p95 = 9,29 ms`, `0` quadros vazios, `0 B` de alocação GC por quadro.

---

## 2. Arquitetura Implementada

| Componente | Arquivo | Responsabilidade |
|---|---|---|
| Compute Shader de rastros | `Assets/Resources/GrassTrailSimulation.compute` | Ping-pong `R16G16B16A16_SFloat` (`RG` = direção×intensidade acumulada, `B` = `trampleLevel`, `A` = `timeSinceImpact`), scroll exato por texel sem reamostragem, acúmulo suave `C∞` com limite `maxTrailMagnitude` e pulso de amassamento em impactos repetidos |
| Gerenciador de rastros GPU | `Assets/Scripts/GrassTrailMapSystem.cs` | Janela mundial móvel (`512 × 512`, `128 m × 128 m`, `4,00 MiB` ping-pong), snap a texel, 0 custo GPU quando `HasActiveTrails == false`, bounds espaciais ativos para roteamento de buckets e referência CPU `EvaluateElasticRecoveryCpu(...)` idêntica ao HLSL |
| Parâmetros por espécie | `Assets/Scripts/GrassColorPalette.cs` (`GrassClumpSettings`) | `TrailRecoveryTimeSeconds` (`0,5–30 s`), `TrailElasticity` (`0–1`), `TrailDamping` (`0,1–1`), `TrailTrampleRetention` (`0–0,85`) enviados via `_GrassSpeciesTrailParams[16]` |
| Shader indireto URP | `Assets/Shaders/GrassIndirectURP.shader` | Amostra `_GrassTrailMap` em `bladeRootWS.xz` com fade nas bordas, avalia oscilador elástico amortecido + retenção de amassamento por espécie e combina com o contato ao vivo preservando arco circular + rotação de Rodrigues (`0 mm` drift na raiz) |
| Roteamento espacial de buckets | `Assets/Scripts/GrassIndirectRenderer.cs` | Ativa `_indirectMaterialInteraction` apenas em buckets com contato ao vivo ou interseção com `ActiveTrailWorldBounds` (flag bit 20 pula o loop de interatores quando há apenas rastro persistente) |
| Controlador, Inspector e HUD | `GrassGenerationController.cs`, `TerrainGrassGeneratorEditor.cs`, `GrassRuntimeControls.cs`, `GrassDemoHUD.cs` | Controles de resolução, janela mundial, limite de deformação, taxa de amassamento, toggle "Rastros elásticos" e botão "Limpar rastros" |

---

## 3. Evidências Visuais (`CampoMultibioma`)

Relatório bruto: [visual-sequence-summary.md](visual-sequence-summary.md)

| Etapa | Arquivo | Pixels alterados vs Repouso inicial |
|---|---|---:|
| 1. Repouso inicial | [01-rest-before.png](01-rest-before.png) | `0,000%` |
| 2. Passagem da esfera (objeto retirado) | [02-ball-pass-trail.png](02-ball-pass-trail.png) | `3,251%` |
| 3. Impactos repetidos (4 passagens) | [03-repeated-impacts-trampled.png](03-repeated-impacts-trampled.png) | `3,688%` |
| 4. Recuperação intermediária (`+6,0 s`) | [04-mid-recovery.png](04-mid-recovery.png) | `1,798%` |
| 5. Retorno ao repouso (`+50,0 s`) | [05-rest-recovered.png](05-rest-recovered.png) | `0,0000%` |

![Sequência Sprint 12](sprint12-trail-recovery-sequence.png)

---

## 4. Benchmark Full HD (`1920 × 1080`, Direct3D 12, RTX 5060)

Executado na Development Build `Builds/DevBuild/TerrainGrassFullHD.exe` em `CampoMultibioma` com streaming Async Burst (`200` quadros medidos após estabilização completa com fila zerada):

| Métrica | `0` interatores (sem rastros) | `1` interator + rastros elásticos |
|---|---:|---:|
| CPU p50 / p95 | `5,04 / 7,47 ms` | `5,00 / 7,55 ms` |
| GPU p50 / p95 | `4,77 / 5,71 ms` | `4,77 / 5,71 ms` |
| Frame Wall p50 / p95 | `4,82 / 9,40 ms` | `4,81 / 9,29 ms` |
| Folhas desenhadas p50 | `591.614` | `591.614` |
| Triângulos estimados p50 | `2.263.144` | `2.263.144` |
| Quadros com 0 folhas | `0` | `0` |
| Memória própria (pico) | `4,99 MiB` | `4,99 MiB` (+ `4,00 MiB` mapa GPU ping-pong) |

Dados brutos:
- [bench-0-no-trails/course-summary.md](bench-0-no-trails/course-summary.md)
- [bench-1-with-trails/course-summary.md](bench-1-with-trails/course-summary.md)

---

## 5. Cobertura de Testes Automatizados

- **Edit Mode (`98/98` aprovados):**
  - `Sprint12_TrailMap_StampDirectionAccumulationLimitAndScrollPreservation`
  - `Sprint12_ElasticRecovery_PerSpeciesCurvesDampingAndTrampleRetention`
  - `Sprint12_TrailPreservedAcrossChunkUnloadAndReloadWithElapsedTime`
  - `CustomInspector_AllControllerSerializedFieldsAreCovered` (todos os novos campos serializados cobertos)
- **Play Mode (`22/22` aprovados):**
  - `Sprint12_PlayMode_BallPassRepeatedImpactsAndElasticRecoveryToRest` (valida rastro puro na GPU após retirada do objeto, impactos repetidos, recuperação intermediária e retorno completo ao repouso).
