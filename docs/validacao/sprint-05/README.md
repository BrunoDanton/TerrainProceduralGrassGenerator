# Relatório de Validação — Sprint 05 (#8 · Definir perfis de crescimento)

- **Issue / Módulo:** Módulo 3 — Geometria das folhas · Entrega `#8` (parte do Épico `#7`)
- **Data:** `29/12/2026`
- **Revisão base:** `c5050a3` (`perf(sprint-04)`) + implementação da Sprint 05 e cena `CampoMultibioma.unity`
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Implementação entregue

| Componente | Evolução implementada |
|---|---|
| [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs), [GrassDistributionSampler.cs](../../../Assets/Scripts/GrassDistributionSampler.cs) e [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) | Adicionado `IndividualTiltVariationDegrees` (`0°–35°`, padrão neutro `0°`) em `GrassClumpSettings`, combinado de forma determinística à direção dominante (`DominantDirectionDegrees`), dispersão angular e inclinação base do tufo em `ComputeClumpBladeLayouts(...)` (incluindo perfis de 1 folha) — compartilhado integralmente entre `ChunkMeshes` e `IndirectInstanced` e exposto no Inspector. |
| [GrassMeshBuilder.cs](../../../Assets/Scripts/GrassMeshBuilder.cs) | (a) Corrigida a escala proporcional de `TopVerticesDistance` por `scale × widthScale` em `BuildBladeRecursive` (evitando distorção de segmentos e mantendo `UV0` em `[0..1]`); (b) unificada a contagem de segmentos em `BuildSharedLodReferenceMesh` via `ResolveSegmentsForGeometryTier` (`LOD 0` preserva 100% dos segmentos configurados no perfil — `0, 1, 2, 3, 4+` — com paridade exata frente a `ChunkMeshes`); (c) substituído o truncamento de `BuildChunkFromSamples` por divisão automática em múltiplas submalhas válidas (`BuildChunksFromSamples` → `GrassChunk_X_Z_PartN`) antes de ultrapassar `maxVerticesPerChunk`, garantindo **`0` células/tufos truncados** e índices `UInt16`/`UInt32` sempre válidos. |
| [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs), [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs), [GrassTerrainBlendBridge.hlsl](../../../Assets/Shaders/GrassTerrainBlendBridge.hlsl) e [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader) | Unificada a leitura dos parâmetros cromáticos por espécie (`TerrainColorInfluence`, `VariationStrengths`, `MaxHsvShifts`) nos dois caminhos: `GrassPaletteLutBuilder` grava o índice da espécie no canal alfa linear da LUT (`(row + 0,5) / 16`) e sinaliza presença em `_GrassSpeciesVariationParams[row].w = 1`, preservando inclusive `TerrainColorInfluence = 0` explícito tanto no modo indireto quanto no `ShaderGraph` (`ChunkMeshes`). |
| [CampoMultibioma.unity](../../../Assets/Scenes/CampoMultibioma.unity) e [CampoMultibiomaSceneBuilder.cs](../../../Assets/Editor/CampoMultibiomaSceneBuilder.cs) | Criada a cena demonstrativa leve (`33,6 KiB`, `IndirectInstanced` + `Streaming`, `WorldMeters`, `ContinuousField`) com terreno `256 × 256 m`, 4 perfis geométricos distintos (`Relva Alpina 1 seg`, `Encosta Seca 2 segs fina`, `Prado Largo 2 segs + fill`, `Capim Alto 3 segs`) e paredão rochoso proibido (`> 48°`), servindo como cenário oficial de validação das Sprints 05 e 06. |

## 2. Resultados da validação (esperado vs. observado)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), cobrindo paridade de segmentos/largura/cor, inclinação individual e divisão automática em células densas | **72 / 72 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Renderização indireta multi-espécie com 4 perfis distintos (1, 2 e 3 segmentos + preenchimento de raiz) sem erros | **10 / 10 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
| **Paridade de segmentos e silhuetas (`ChunkMeshes` vs. `IndirectInstanced` LOD 0)** | Mesma contagem de triângulos/folha (`1, 3, 5, 7, 9`), largura proporcional sob escala e parâmetros cromáticos por espécie idênticos | Exato (`1/1`, `3/3`, `5/5`, `7/7`, `9/9`) e `UV0 ∈ [0..1]` (`Sprint05_SpeciesProfiles_...`) | [dense-cells-and-profiles-report.md](dense-cells-and-profiles-report.md), [species-silhouettes-comparison.png](species-silhouettes-comparison.png) |
| **Células densas: menor (`0 seg`) e maior (`4 segs · 8 folhas/tufo`) perfil** | `0` folhas truncadas, `emitidas == solicitadas` antes do LOD, divisão em submalhas `<= maxVerticesPerChunk` e `0` índices inválidos (`UInt16` e `UInt32`) | **`0` truncadas** e **`0` índices inválidos** em todos os 6 perfis (`4` a `25` submalhas; `UInt32` validado acima de `65.000` vértices) | [dense-cells-and-profiles-report.md](dense-cells-and-profiles-report.md), [editmode-results.xml](editmode-results.xml) |
| **Orientação do tufo + inclinação individual** | `IndividualTiltVariationDegrees = 0` preserva layout legado; `> 0` diversifica inclinação deterministicamente nos dois caminhos (inclusive 1 folha) | Comprovado com raízes fixas em `Y = 0` (`Sprint05_ClumpOrientationAndIndividualTilt_...`) | [species-silhouettes-comparison.png](species-silhouettes-comparison.png) |
| **Cena `CampoMultibioma.unity` (URP real)** | 4 biomas/espécies visivelmente distintos, transição contínua e paredão rochoso limpo (`0` grama) | Cena salva em `33,6 KiB`, captura panorâmica renderizada com os 4 perfis e paredão limpo | [campo-multibioma-overview.png](campo-multibioma-overview.png) |

## 3. Evidências visuais

### Comparativo das 4 silhuetas lado a lado na mesma escala métrica (réguas a `0,25 / 0,50 / 0,75 / 1,00 m`): `Relva Alpina` (`0,28 m · 1 seg`) · `Encosta Seca` (`0,48 m · 2 segs fina`) · `Prado Largo` (`0,56 m · 2 segs + fill`) · `Capim Alto` (`1,15 m · 3 segs`)
![Comparativo das 4 silhuetas de crescimento da Sprint 05](species-silhouettes-comparison.png)

### Cena demonstrativa `CampoMultibioma.unity` (URP · `IndirectInstanced` + `Streaming` · `WorldMeters` + `ContinuousField`)
![Panorâmica da cena CampoMultibioma](campo-multibioma-overview.png)

## 4. Limitações registradas

- A curvatura Bézier atual continua plana no plano `(bladeUp, bladeFwd)` sem torção axial progressiva; a rotação em torno da tangente local conforme a altura normalizada (com atualização de normais e bounds) será entregue na **Sprint 06 (`#9`)** utilizando `CampoMultibioma.unity` como cenário de validação.
- Os novos parâmetros (`IndividualTiltVariationDegrees = 0°` e `ResolveSegmentsForGeometryTier`) preservam retrocompatibilidade integral com `SampleScene.unity` e `CampoExuberante.unity`.
