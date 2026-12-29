# Relatório de Validação — Sprint 01 (#2 · Integração com o terreno · Fases 1–4)

- **Issue / Módulo:** Módulo 1 — Integração com o terreno · Entrega `#2` (Fases 1–4)
- **Data:** `29/12/2026`
- **Revisão base:** `05dc5e1` + correções locais da Sprint 01
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Escopo auditado

1. `GrassGenerationController` e `GrassCullingSystem`:
   - Recuperação de chunks pré-existentes sob `GrassContainer` ao entrar em Play Mode (inclusive quando salvos com `MeshRenderer.enabled == false`).
   - Alternância do culling (ligar/desligar Distance e Frustum Culling) e atualização com câmera ativa em `Update()`.
   - Câmera próxima à quina de um chunk de `64 × 64 m` com o centro fora de `maxRenderDistance` (`88 m` até a quina vs. `124 m` até o centro com limite de `95 m`).
2. `TerrainDataProcessor`, `TerrainColorMapGenerator`, `TerrainColorMapBake.shader` e `GrassMeshBuilder`:
   - Terreno deslocado da origem (`(-120, 35, 240)` e `(-150, 42.5, 310)`) com relevo em rampa e ondulação.
   - Camadas com `tileSize` e `tileOffset` distintos e pesos mistos (25% × 4 camadas e transição gradual entre grama e terra).
   - Raízes armazenadas em `UV1` (espaço local do chunk) transformadas para espaço mundial sobre a superfície do terreno.

## 2. Divergências encontradas nas Fases 1–4 e corrigidas

| # | Componente | Divergência encontrada | Correção aplicada |
|---|---|---|---|
| 1 | [GrassCullingSystem.cs](../../../Assets/Scripts/GrassCullingSystem.cs) | `RecoverChunksFromContainer` lia `renderer.bounds`, que no Unity retorna `Bounds(position, Vector3.zero)` quando `MeshRenderer.enabled == false`, fazendo o culling voltar a medir pelo centro e causar desaparecimento prematuro nas quinas. | Criado `ComputeWorldBoundsFromMesh(child, sharedMesh)` a partir de `mesh.bounds` + `localToWorldMatrix`, imune ao estado `renderer.enabled`. |
| 2 | [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) | Ao recuperar chunks existentes sem rodar `GenerateGrass()`, métricas (`TotalChunks`, `ResidentBlades`, `GeneratedWithColorMap`) podiam permanecer zeradas; `ProcessChunkMeshCulling` não atualizava `_mainCamera` se desativada. | Restauração das métricas a partir dos chunks/`GrassChunkOwnedMeshTag` recuperados, recarga segura de `Camera.main` quando inativa e método `SetReferenceCamera(Camera)`. |
| 3 | [TerrainColorMapBake.shader](../../../Assets/Shaders/TerrainColorMapBake.shader) e [TerrainDataProcessor.cs](../../../Assets/Scripts/TerrainDataProcessor.cs) | (a) O bake GPU amostrava `_Control` sem a correção de meio texel `(_Control_TexelSize.zw - 1 + 0.5) * _Control_TexelSize.xy` usada pelo URP `TerrainLit` e pelo CPU sampler; (b) em projetos Linear, `SampleTerrainColor` somava cores em sRGB enquanto a GPU misturava em Linear (divergência medida de `0,513` vs `0,651` no canal R com pesos mistos 25% × 4). | Aplicado alinhamento de meio texel em `TerrainColorMapBake.shader` e conversão `.linear → soma ponderada → .gamma` em `TerrainDataProcessor.SampleTerrainColorAt` para projetos Linear. |
| 4 | [ProjectSettings.asset](../../../ProjectSettings/ProjectSettings.asset), [GraphicsSettings.asset](../../../ProjectSettings/GraphicsSettings.asset) e [GrassValidationCourse.cs](../../../Assets/Scripts/GrassValidationCourse.cs) | `enableFrameTimingStats` estava desabilitado (`0`), zeros de GPU indisponível podiam contaminar p50/p95, e os 4 shaders carregados via `Shader.Find` eram removidos em builds standalone. | Habilitado `enableFrameTimingStats: 1`, descartadas amostras GPU/CPU indisponíveis com contagem explícita de amostras válidas, e adicionados os 4 shaders em `m_AlwaysIncludedShaders` (comprovado em Development Build). |
| 5 | [TerrainDataProcessor.cs](../../../Assets/Scripts/TerrainDataProcessor.cs), [GrassDistributionSampler.cs](../../../Assets/Scripts/GrassDistributionSampler.cs), [GrassStreamingManager.cs](../../../Assets/Scripts/GrassStreamingManager.cs) e [GrassValidationCourse.cs](../../../Assets/Scripts/GrassValidationCourse.cs) | O primeiro benchmark em Development Build manteve fila de `192–222` requisições e `5` quadros com `0` folhas devido a: (a) chamadas nativas `SampleHeight`/`GetInterpolatedNormal` por instância e reconstrução redundante de chunks/subcélulas cujo `ResidentMaxMultiplier` não mudou entre faixas; (b) `PendingRequestCount` reportando o total da lista inicial em vez do restante ao fim do quadro; (c) limiar de teletransporte (`233 m`) acima do salto de `226 m` e salto não intencional de `494 m` antes de `ChunkBorderCrossing`; (d) limite curto de estabilização inicial (`90` quadros). | Cache de heightmap em C# com paridade `< 2 mm` (e atualização regional em `InvalidateRegion`), skip de rotações completas no caminho indireto, atualização O(1) de banda quando o multiplicador não muda, contabilização exata de requisições restantes, limiar de teletransporte reduzido com cobertura imediata do primeiro chunk no próprio quadro, quina contígua em `ChunkBorderCrossing` e estabilização até fila `= 0` (`448` quadros). |

## 3. Passos executados e resultados (esperado vs. observado)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), incluindo testes das fases 1–4 e regressão de drenagem de fila/teletransporte | **55 / 55 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Recuperação com renderer desabilitado, culling na quina em `Update()`, terreno deslocado com bake GPU/UV1 (`< 1 cm`), percurso de 5 trechos, descarte de amostras GPU inválidas e inicialização automática de cena `ChunkMeshes` limpa em Play Mode normal | **5 / 5 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
| **Divergência CPU vs GPU em 4 quadrantes + centro misto (25% × 4)** | Diferença `<= 0,07` em todos os canais RGB nos 5 pontos | Aprovado após correção Linear/meio-texel (`Sprint01_GpuColorMapBake_...`) | [editmode-results.xml](editmode-results.xml) |
| **Alinhamento vertical das raízes `UV1` em terreno deslocado com relevo** | Erro vertical `< 1 cm` em todas as raízes transformadas para mundo (Edit Mode e Play Mode unificados em `0,01 m`) | Aprovado (`< 1 cm` comprovado nos dois ambientes em >100 amostras cada) | [editmode-results.xml](editmode-results.xml), [playmode-results.xml](playmode-results.xml) |
| **Development Build estabilizado (`CampoExuberante`, D3D12, `1280×720`)** | Fila drenada a `0` na estabilização, `0` quadros sem vegetação e medição isolada de CPU/GPU via `FrameTimingStats` | Estabilização `448` qds (`fila = 0`); **`0` quadros sem folhas**; **`598.165` folhas p50**; CPU p50/p95 `3,94 / 9,93 ms` (`300/300`); GPU p50/p95 `3,02 / 3,69 ms` (`257/300`); Pico `8,96 MiB` | [course-summary.md](../baseline/devbuild-campo-exuberante/course-summary.md) |
| **Development Build (`SampleScene` limpa para `21,5 KiB`, D3D12, `1280×720`)** | Cena limpa sem malhas de `8 GiB` regenerando em runtime (`ChunkMeshes`), `0` quadros vazios e triângulos visíveis corretos | **`0` quadros sem folhas**; **`295.090` folhas p50** (`1.475.450` triângulos p50); CPU p50/p95 `1,83 / 2,50 ms` (`300/300`); GPU p50/p95 `1,62 / 2,37 ms` (`263/300`); Pico `4.100,12 MiB` | [course-summary.md](../baseline/devbuild-sample-scene/course-summary.md) |
| **Evidências visuais (`Sprint01ValidationExporter`)** | Mapa de cores com camadas distintas/pesos mistos e captura com raízes apoiadas na encosta deslocada | Exportado com `ExitCode = 0` e verificado visualmente (zero raízes soltas) | Imagens abaixo |

## 4. Evidências visuais

### Terrain Color Map gerado na GPU (terreno deslocado `(-120, 35, 240)`, duas camadas com `tileSize`/`tileOffset` distintos e transição mista)
![Terrain Color Map gerado na GPU](displaced-terrain-colormap.png)

### Terrain Normal Map linear gerado para a mesma encosta
![Terrain Normal Map](displaced-terrain-normalmap.png)

### Captura das raízes apoiadas sobre a superfície do terreno deslocado `(-120, 35, 240)`
![Raízes sobre a superfície em terreno deslocado](displaced-terrain-roots.png)

## 5. Limitações registradas e decisão arquitetural

- As capturas visuais desta entrega usam uma cena sintética controlada (`Sprint01ValidationExporter`) para garantir controle exato de deslocamento, relevo e pesos mistos.
- **Limitação oficial de memória do `ChunkMeshes`:** o percurso em Development Build está validado nas duas cenas (`CampoExuberante` e `SampleScene`). Em `SampleScene` (`ChunkMeshes` 64 m), o teto de memória de `4.096 MiB` interrompe a geração após `~25,2 s` no chunk `(6,9)` (`105` chunks / `5.039.495` folhas, cobertura `X <= 448 m`), deixando apenas `2` chunks visíveis no teletransporte para `X = 480 m`. Com isso, estabelece-se oficialmente **`IndirectInstanced + Streaming`** (`8,96 MiB`) como arquitetura principal e **`ChunkMeshes`** como modo de compatibilidade e referência de testes (com `_autoGenerateChunkMeshesOnStart = true` garantindo funcionamento normal em Play Mode na `SampleScene` limpa de `21,5 KiB`).
