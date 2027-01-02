# Plano de conclusão dos sete módulos e documentação final

Referência inicial em 29/12/2026 · main em `05dc5e1` · Unity 6000.3.9f1. As datas das Sprints 01–10 preservam o calendário original das as [issues do GitHub](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues). As caixas representam trabalho a verificar ou executar. A presença de código ou testes por si só não comprova aceite.

## Ordem de execução · 30/12/2026

As Sprints 01–07 e o refinamento 07.1 foram concluídos. **A próxima entrega é a Sprint 11**, que usa a esfera jogável para validar a deformação antes dos experimentos de GPU da Sprint 08.

| Ordem | Sprint ou entrega | Objetivo |
|---|---|---|
| 1 | 11 ([#18](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/18)) | Implementar colisão com múltiplos objetos. |
| 2 | 08 ([#12](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/12)) → 09 ([#14](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/14)) → 10 ([#15](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/15)) | Avaliar culling na GPU, paralelizar a geração e estabilizar o streaming. |
| 3 | 12 ([#19](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/19)) → 13 ([#20](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/20)) | Preservar rastros durante o streaming e medir o custo das interações. |
| 4 | Migração da SampleScene ([#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28)) | Preparar as três cenas para a comparação visual e preservar a referência de compatibilidade. |
| 5 | 14 ([#23](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/23)) → 15 ([#24](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/24)) → 16 ([#25](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/25)) | Aprimorar iluminação, forma das folhas e vento. |
| 6 | 17 ([#26](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/26)) → 17.1 ([#29](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/29)) → 18 ([#27](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/27)) | Integrar vegetação e solo, preservar a cobertura à distância e consolidar os controles em presets. |
| 7 | 19 ([#21](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/21)) | Publicar a arquitetura e o relatório técnico dos sete módulos. |

A tabela define a sequência recomendada. As seções seguintes agrupam as entregas por módulo. A migração [#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28) é transversal e não recebe número de sprint. As novas entregas ainda não têm datas definidas.

## Dependências por módulo

| Épico | Entregas | Condição para avançar |
|---|---|---|
| #1 Integração com o terreno | #2 → #3 | Coordenadas, raízes e aparência validadas nas duas cenas |
| #4 Distribuição procedural | #5 → #6 | A mesma célula mantém suas plantas após recarga |
| #7 Geometria das folhas | #8 → #9 | Perfis por espécie preservam a raiz ao animar |
| #10 Otimização da renderização | #11 → [#12](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/12) | Comparação reproduzível dos caminhos de renderização |
| #13 Geração em tempo de execução | [#14](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/14) → [#15](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/15) | Streaming estável com atualização regional e descarte seguro |
| [#17](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/17) Interação física e dinâmica | [#18](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/18) → [#19](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/19) → [#20](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/20) | Deformação, recuperação e custo de múltiplos objetos validados |
| [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22) Realismo visual e direção artística | [#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28) → [#23](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/23) → [#24](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/24) → [#25](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/25) → [#26](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/26) → [#29](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/29) → [#27](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/27) | Três cenas comparadas, compatibilidade preservada e presets reproduzíveis |
| Encerramento | [#21](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/21) | Guia de arquitetura e relatório técnico conferidos na mesma revisão |

A sprint 09 depende do amostrador das sprints 03 e 04 e pode começar mesmo se o experimento de GPU atrasar. A sprint 10 deve funcionar com o caminho de renderização compatível, independentemente da decisão da sprint 08.

## Antes de alterar o gerador

- [x] Registrar revisão, pacotes, hardware, API gráfica, resolução, preset, seed e parâmetros da câmera. Separar as alterações locais de SampleScene, CampoExuberante e M_Grass da referência publicada, preservando o trabalho local. *(Registrado em [docs/validacao/baseline/README.md](validacao/baseline/README.md))*
- [x] Rodar os testes existentes de [GrassSystemTests](../Assets/Editor/Tests/GrassSystemTests.cs) em Edit Mode. Salvar XML, falhas e testes ignorados. Reproduzir em Play Mode os casos que dependem de câmera, material e ciclo de vida. *(XMLs em [editmode-results.xml](validacao/baseline/editmode-results.xml) — 51/51 — e [playmode-results.xml](validacao/baseline/playmode-results.xml) — 5/5)*
- [x] Gravar um percurso repetível nas duas cenas com aproximação, afastamento, passagem por bordas de chunks, giro e teletransporte. Fixar horários das capturas e condições de vento. Reutilizar o [benchmark de densidade](benchmark/README.md) como referência curta e criar uma medição separada em Development Build. O tempo sincronizado publicado inclui leitura de pixel e não mede a GPU isoladamente. *(Executado e estabilizado em Development Build nas duas cenas: `CampoExuberante` — fila `= 0`, `0/300` quadros vazios, `598.165` folhas p50, GPU `3,02/3,69 ms`, `8,96 MiB` em [devbuild-campo-exuberante](validacao/baseline/devbuild-campo-exuberante/course-summary.md); `SampleScene` limpa para `21,5 KiB` — `0/300` quadros vazios, `295.090` folhas p50, GPU `1,62/2,37 ms`, `4.100,12 MiB` em [devbuild-sample-scene](validacao/baseline/devbuild-sample-scene/course-summary.md))*

## Módulo 1 · Integração com o terreno

### Sprint 01 · #2 · 04–17 jan 2027

- [x] Em `GrassGenerationController` e `GrassCullingSystem`, testar recuperação de chunks ao entrar em Play Mode, alternância do culling e câmera próxima ao canto com centro fora do alcance.
- [x] Em `TerrainDataProcessor`, `TerrainColorMapGenerator` e `GrassMeshBuilder`, conferir terreno deslocado, camadas com escala e offset distintos, pesos mistos e raízes UV1 transformadas para espaço mundial. Corrigir divergências encontradas nas fases 1–4.
- **Aceite** — concluído em [docs/validacao/sprint-01/README.md](validacao/sprint-01/README.md): **55/55 Edit Mode** e **5/5 Play Mode** aprovados (tolerância `< 1 cm` unificada nos dois ambientes, regressão de drenagem de fila/teletransporte e inicialização normal em Play Mode de `SampleScene` limpa), sem desaparecimento prematuro nem quadros vazios (`0/600` em Development Build nas duas cenas), com mapa gerado ([displaced-terrain-colormap.png](validacao/sprint-01/displaced-terrain-colormap.png)) e captura com raízes sobre a superfície no terreno deslocado ([displaced-terrain-roots.png](validacao/sprint-01/displaced-terrain-roots.png)).

### Sprint 02 · #3 · 18–31 jan

- [x] Rastrear o material usado em cada cena até o Shader Graph e os passes HLSL. Verificar redução a partir da raiz, mistura de cor e normais por distância, controles do Inspector e diagnóstico de malhas antigas sem UV1.
- [x] Cobrir fases 5–8 com fade ligado e desligado, vento e interação. Registrar a passagem pelas distâncias de início e fim do fade, inclusive com câmera elevada.
- **Aceite** — concluído em [docs/validacao/sprint-02/README.md](validacao/sprint-02/README.md): **58/58 Edit Mode** e **7/7 Play Mode** aprovados (incluindo verificação real na GPU de fade pela raiz, câmera elevada `3D` vs `HorizontalXZ`, anti-escurecimento duplicado e convergência de normais com `0,25%` de erro), correções de interação/vento no `GrassGenerationController` e `GrassTerrainBlendBridge.hlsl`, alertas de diagnóstico no Inspector, capturas comparáveis ([phase5-fade-off-vs-on.png](validacao/sprint-02/phase5-fade-off-vs-on.png), [phase5-elevated-camera-3d-vs-xz.png](validacao/sprint-02/phase5-elevated-camera-3d-vs-xz.png), [phase6-color-and-normal-blend.png](validacao/sprint-02/phase6-color-and-normal-blend.png), [phase7-wind-and-interaction.png](validacao/sprint-02/phase7-wind-and-interaction.png)) e medições em [phase8-profiler-metrics.md](validacao/sprint-02/phase8-profiler-metrics.md).

## Módulo 2 · Distribuição procedural

### Sprint 03 · #5 · 01–14 fev

- [x] Consolidar em `GrassDistributionSampler` a geração por seed e coordenadas inteiras da célula. Verificar a escala atual de Perlin e Voronoi em terrenos de tamanhos diferentes. Adicionar escala mundial e mapa de densidade opcional com valor neutro 1, preservando o modo existente para cenas antigas.
- [x] Comparar registros ordenados por célula e índice da planta após geração normal, inversa, mudança de tamanho do chunk e invalidação parcial. Testar máscara zero, cheia e em gradiente.
- **Aceite** — concluído em [docs/validacao/sprint-03/README.md](validacao/sprint-03/README.md): **62/62 Edit Mode** e **8/8 Play Mode** aprovados (`70/70`), **`0` divergências** entre ordem normal, inversa, `chunkSize` `8/16/32` e fora da região editada, máscara zero com `0` plantas, gradiente monotônico (`172 → 539 → 826 → 1.100`), continuidade entre terrenos adjacentes em `WorldMeters`, e visualização anexada ([density-mask-comparison.png](validacao/sprint-03/density-mask-comparison.png), [world-scale-noise-continuity.png](validacao/sprint-03/world-scale-noise-continuity.png), [determinism-comparison.md](validacao/sprint-03/determinism-comparison.md)).

### Sprint 04 · #6 · 15–28 fev

- [x] Acrescentar ao perfil de espécie pesos por camada e curvas de altitude e inclinação com valores iniciais neutros. Combinar com o peso existente, normalizar entre espécies elegíveis e deixar a célula vazia quando todos os pesos forem zero.
- [x] Aplicar orientação comum ao tufo com variação individual determinística. Testar uma encosta com duas camadas, transição gradual e encontro de quatro chunks.
- **Aceite** — concluído em [docs/validacao/sprint-04/README.md](validacao/sprint-04/README.md): **67/67 Edit Mode** e **9/9 Play Mode** aprovados (`76/76`), espécies ausentes nas zonas proibidas (`0` plantas no paredão `> 45°`), proporções coerentes na transição gradual (`3.140/0 → 2.668/1.939 → 0/1.322`), orientação comum por tufo (`45°` vs `150°`), **`0` costuras** no encontro de 4 chunks (`9.069` tufos) e entre terrenos independentes/negativos, cache regional zero-alloc de canal único (`byte[]`), e evidências anexadas ([habitat-counts.md](validacao/sprint-04/habitat-counts.md), [habitat-slope-and-seam.png](validacao/sprint-04/habitat-slope-and-seam.png), [campo-exuberante-worldmeters-comparison.md](validacao/sprint-04/campo-exuberante-worldmeters-comparison.md)).

## Módulo 3 · Geometria das folhas

### Sprint 05 · #8 · 01–14 mar

- [x] Revisar `GrassModels`, `GrassColorPalette`, `GrassMeshBuilder` e `GrassIndirectRenderer`. Unificar a leitura de largura, altura, segmentos, variação cromática e inclinação individual nos dois caminhos de desenho.
- [x] Testar os menores e maiores perfis em células densas. Verificar limites de índices, dividir malhas quando necessário e comparar folhas solicitadas e emitidas antes do LOD.
- **Aceite** — concluído em [docs/validacao/sprint-05/README.md](validacao/sprint-05/README.md): **72/72 Edit Mode** e **10/10 Play Mode** aprovados (`82/82`), paridade exata de segmentos/triângulos (`1, 3, 5, 7, 9 tri/folha`) e parâmetros cromáticos por espécie entre `ChunkMeshes` e `IndirectInstanced`, inclinação individual determinística combinada à orientação do tufo, divisão automática de células densas com **`0` truncamentos** e **`0` índices inválidos** (`UInt16` e `UInt32`), cena demonstrativa [CampoMultibioma.unity](../Assets/Scenes/CampoMultibioma.unity) (`33,6 KiB`) e evidências anexadas ([dense-cells-and-profiles-report.md](validacao/sprint-05/dense-cells-and-profiles-report.md), [species-silhouettes-comparison.png](validacao/sprint-05/species-silhouettes-comparison.png), [campo-multibioma-overview.png](validacao/sprint-05/campo-multibioma-overview.png)).

### Sprint 06 · #9 · 15–28 mar

- [x] Aproveitar a curva Bézier existente. Girar cada seção em torno da tangente local conforme a altura normalizada, com torção zero na raiz e valor padrão zero para preservar os perfis antigos. Atualizar normais e limites de desenho.
- [x] Conferir UV, gradiente e posição da raiz em todos os níveis de detalhe. Comparar folhas retas, curvas e torcidas sob vento, interação e fade.
- **Aceite** — concluído em [docs/validacao/sprint-06/README.md](validacao/sprint-06/README.md) (encerra **Épico `#7`**): **75/75 Edit Mode** e **11/11 Play Mode** aprovados (`86/86`), raiz fixa (`0,0000 m`), normais unitárias e ortogonais (`|N| = 1,0000`, `|dot(N, T)| = 0,00000`), **`0` inversões de face**, UV/gradiente `100%` preservados em `LOD 0/1/2`, curvatura/torção/rigidez por espécie aplicadas em `CampoMultibioma.unity`, build Full HD `1920 × 1080` com todas as 3 cenas (`TerrainGrassFullHD.exe`), e evidências anexadas ([geometry-twist-metrics.md](validacao/sprint-06/geometry-twist-metrics.md), [straight-vs-curved-vs-twisted-profiles.png](validacao/sprint-06/straight-vs-curved-vs-twisted-profiles.png), [wind-interaction-fade-sequence.png](validacao/sprint-06/wind-interaction-fade-sequence.png), [campo-multibioma-sprint06.png](validacao/sprint-06/campo-multibioma-sprint06.png)).

## Módulo 4 · Otimização da renderização

### Sprint 07 · #11 · 29 mar–11 abr

- [x] Medir no mesmo percurso quatro configurações com alcance e densidade inicial iguais — referência sem redução, apenas geometria, apenas densidade e ambas. Conferir subconjuntos determinísticos e transições dos presets de sete e nove faixas.
- [x] Registrar tempo de GPU, CPU p50/p95, triângulos, chamadas de desenho e overdraw. Usar ferramenta de GPU disponível na plataforma e identificar métricas estimadas ou indisponíveis.
- **Aceite** — concluído em [docs/validacao/sprint-07/README.md](validacao/sprint-07/README.md): **78/78 Edit Mode** e **14/14 Play Mode** aprovados (`92/92`), benchmark controlado em Development Build Full HD `1920 × 1080` (`Direct3D 12`, `RTX 5060`) com **drenagem inicial uniforme (`fila = 0` nos 5 regimes)** e `Both9Bands` (`LushField9Bands`) reduzindo **GPU p50 em -57,3%** (`21,58 → 9,21 ms`, `2,34×` mais rápido), **GPU p95 em -61,2%** (`32,44 → 12,59 ms`), **triângulos em -71,1%** (`-79,1%` na panorâmica), **estabilização inicial em 3,04×** (`13,58 s → 4,47 s`), **memória própria em -41,9%** (`9,36 → 5,44 MiB`), `0 / 46` quadros estacionários acima de `16,67 ms` (`Wall p95 = 12,47 ms`, picos de `19,03 ms` isolados ao streaming síncrono para Sprints 09–10), `0` quadros vazios, subconjuntos determinísticos aninhados e zero lacunas visíveis ([lod-transitions-comparison.png](validacao/sprint-07/lod-transitions-comparison.png), [lod-bands-7-vs-9.png](validacao/sprint-07/lod-bands-7-vs-9.png)). Captura dedicada de overdraw por pixel na GPU reservada para a Sprint 08.

### Sprint 07.1 · LOD contínuo e transição individual por raiz

- [x] Implementar transições individuais por raiz, janelas parametrizadas (`GrassSmoothLodSettings`), seleção conservadora sincronizada entre renderizador e streaming de chunks base, redução estocástica determinística de densidade, geomorphing geométrico completo via `UV5` (projeção exata sobre arestas do LOD destino, raiz fixa, vento/torção/iluminação preservados), early-out no loop do vertex shader, compensação contínua de largura, compatibilidade com 16 bytes compactos, diagnóstico `LodTransitionHeatmap` no Inspector e validação temporal de popping em 6 cenários.
- **Aceite** — concluído em [docs/validacao/sprint-07-1/README.md](validacao/sprint-07-1/README.md): **81/81 Edit Mode** e **16/16 Play Mode** aprovados (`97/97`, `0 B` de alocação GC por frame estável), todas as metas Full HD `1920 × 1080` (`fila = 0`) amplamente superadas — **GPU p50 = `4,46 ms`** (`-51,6%`, meta `≤ 10,13 ms`), **GPU p95 = `5,33 ms`** (`-57,7%`, meta `≤ 13,85 ms`), **Frame Wall p95 global = `13,92 ms`** (`< 16,67 ms`), **Wall p95 fila vazia = `5,20 ms`** (`0/58` quadros > `16,67 ms`, meta `≤ 13,72 ms`), **memória própria = `5,44 MiB`** (`≤ 6,00 MiB`), **validação temporal de 6 cenários (`Smooth OFF` vs. `ON`)** com 5 indicadores separados (`-22,7%` de `TemporalPixelDelta` em câmera elevada, `0` `LodOscillations`, `0` `UnexpectedRootLoss` em [temporal-popping-report.md](validacao/sprint-07-1/temporal-popping-report.md)), fronteiras de subcélulas `4 m`/`8 m` validadas e **fronteiras retangulares eliminadas** ([smooth-lod-heatmap-elevated.png](validacao/sprint-07-1/smooth-lod-heatmap-elevated.png), [smooth-lod-vs-discrete-elevated.png](validacao/sprint-07-1/smooth-lod-vs-discrete-elevated.png), [smooth-lod-camera-modes.png](validacao/sprint-07-1/smooth-lod-camera-modes.png)).

### Sprint 08 · [#12](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/12) · 12–25 abr

- [x] Comparar `ChunkMeshes` e o caminho existente com `RenderMeshIndirect`. Prototipar compute shader opcional para filtrar bounds pelo frustum e compactar comandos visíveis por bloco, espécie e LOD. Evitar leitura de volta pela CPU a cada quadro.
- [x] Comparar com o culling em CPU usando câmera parada, rápida e elevada. Avaliar oclusão em campo aberto e atrás de relevo, além de captura dedicada de overdraw real por pixel na GPU. Testar a seleção automática do caminho compatível sem suporte ao recurso.
- **Aceite** — concluído e auditado na **Sprint 08.1** em [docs/validacao/sprint-08/README.md](validacao/sprint-08/README.md) (encerra **Épico `#10`**): **84/84 Edit Mode** e **17/17 Play Mode** aprovados (**`101/101`**), compute shader opcional sem readback síncrono (`GrassGpuCulling.compute` + `GrassGpuCullingSystem.cs`) com telemetria assíncrona via `AsyncGPUReadback` (separando residentes de desenhadas + folhas por espécie + idade da amostra) e fallback automático validado; **paridade exata CPU vs. GPU por identidade (`0,000%` `MissingVisiblePixels`, `0` `MissingByIdentity`, `0` `LodBandMismatch`, `0` `InstanceDelta` nos 4 cenários)**; **overdraw real isolado (CommandBuffer, 1 submissão exata) reduzido de `4,58× → 3,64×` (`-20,4%` médio, `-25%` p95, `-50,8%` máximo `59× → 29×`, `-49,6%` pixels `> 8×`)**; escalabilidade `256 / 1.024 / 4.096` chunks com visibilidade crescente até **`28,04×`** mais rápido no lado CPU (`1,007 → 0,036 ms`); e benchmarks Full HD reexecutados com paridade exata (`569.085` folhas, `2.063.255` triângulos, `3,67 ms` GPU CPU-cull vs `3,70 ms` GPU-cull), mantendo **`RenderMeshIndirect` + CPU Culling como padrão** no Desktop até `~512 m`.

## Módulo 5 · Geração em tempo de execução

### Sprint 09 · [#14](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/14) · 26 abr–09 mai

- [x] Extrair de `TerrainDataProcessor` dados versionados de alturas, normais, pesos e máscaras. Definir quais regiões ficam desatualizadas após pintura, mudança de relevo ou alteração global do perfil.
- [x] Prototipar Jobs e Burst no amostrador com dados nativos e saída determinística por célula. Manter acesso a objetos Unity e envio à GPU na thread principal. Liberar buffers somente após conclusão dos jobs.
- [x] Comparar execução síncrona e paralela por seed, espécie, posição, tempo, alocações e latência até o chunk ficar visível.
- **Aceite** — concluído em [docs/validacao/sprint-09/README.md](validacao/sprint-09/README.md): **89/89 Edit Mode** e **20/20 Play Mode** aprovados (**`109/109`**), `TerrainNativeSnapshot` versionado (`0,57 MiB`, atualização regional `16 × 16 m` em `1,690 ms` com `0` realocações), `GrassCellSampleParallelJob` + `GrassSortNativeSamplesJob` em `[BurstCompile(FloatPrecision.Standard, FloatMode.Default)]` com **`0` divergências em `166.272` amostras** (`erro máx. 0,0038 mm` vs tolerância documentada de `5,0 mm`), **speedup de `6,52×–6,59×`** (`349,07 → 53,54 ms` em `256 × 256 m`, `0,0 KiB` GC), latência por chunk `32 × 32 m` reduzida de `4,926 → 0,770 ms` (`6,39×`), fallback síncrono preservado e `0` vazamentos nativos.

### Sprint 10 · [#15](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/15) · 10–23 mai

- [x] Integrar resultados ao `GrassStreamingManager` usando o token de geração existente. Descartar respostas antigas após teletransporte ou edição e manter o chunk anterior até o substituto estar pronto quando possível.
- [x] Verificar prioridade por proximidade, reutilização de malhas e blocos, limites de upload e memória. Testar edição no centro, na borda e no canto de quatro chunks durante carregamento.
- [x] Repetir o percurso com a mesma câmera e seed. Como protocolo inicial, usar uma volta de aquecimento e cinco medidas, esvaziando a fila no mesmo ponto ao fim de cada volta.
- **Aceite** — concluído e estabilizado na **Sprint 10.1** em [docs/validacao/sprint-10/README.md](validacao/sprint-10/README.md) (encerra **Épico `#13`**): **94/94 Edit Mode** e **21/21 Play Mode** aprovados (**`115/115`**), streaming assíncrono Jobs + Burst com pool `Allocator.Persistent`, sort `(Espécie, LodPriority)` nas worker threads, adoção limitada a `1` chunk/quadro, correção de `sub.NeedsRefresh = false`, preservação de jobs distantes em edições regionais, buffer circular fixo (`4.096` amostras) com 4 estágios de latência e proteção por revisão no pool de requisições; protocolo `1 + 5` voltas com **`56` chunks residentes**, **`2` blocos GPU** e **`8,96 MiB` exatos (`0,00 MiB` de variação)**; e **benchmark A/B Full HD (`1920 × 1080`, RTX 5060)** superando todas as metas — **CPU P95 `7,95 ms`** (`-37,4%` vs. `12,69 ms` síncrono), **GPU P95 `5,35 ms`**, **Frame Wall P95 `10,14 ms`** (`-28,0%` vs. `14,09 ms` síncrono), **`0/200` (`0,0%`) quadros acima de `16,67 ms`** (vs. `9/200` síncrono), **`1,84×` menos tempo de estabilização inicial** (`3.352 → 1.823 ms`), `0` quadros vazios e `4,95 MiB` pico próprio.

## Módulo 6 · Interação física e dinâmica

O épico [#17](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/17) começa com a Sprint 11 após a 07.1. A Sprint 12 depende das Sprints 10 e 11. A Sprint 13 consolida a continuidade dos rastros entre terrenos, otimiza as interações e mede o custo do conjunto.

### Sprint 11 · Implementar colisão e deformação dinâmica da grama · [#18](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/18)

- [x] Registrar múltiplos GrassInteractor simultâneos com colisores de esfera, cápsula e caixa.
- [x] Combinar as influências na GPU conforme direção, velocidade e profundidade de penetração, inclusive com objetos parados.
- [x] Aplicar a rigidez e o limite de inclinação de cada espécie, preservando raízes, vento, torção e transições de LOD.
- [x] Validar no CampoMultibioma com a esfera jogável, objetos sobrepostos e remoção de objetos. Testar interação ligada e desligada.
- [x] Anexar sequência visual e testes reproduzíveis de raízes fixas e deformação local.
- **Aceite** — concluído em [docs/validacao/sprint-11/README.md](validacao/sprint-11/README.md): **85/85 Edit Mode** e **18/18 Play Mode** aprovados (**`103/103`**), `GrassInteractor` (`[ExecuteAlways]`, `Sphere`/`Capsule`/`Box`) + `GrassInteractionManager` (top-16 por proximidade, `0 B` GC/frame, referência CPU idêntica ao shader), integração com a esfera jogável (`GrassBallController` + velocidade real), **`52.702` pixels exclusivos de vegetação deformados (`22,87%`)** por 3 interatores simultâneos invisíveis ([multi-interactor-deformation.png](validacao/sprint-11/multi-interactor-deformation.png)) e benchmark Full HD estável (`GPU 4,68/5,47 ms`, `CPU 4,87/11,78 ms`, `Wall p95 13,85 ms`, `5,44 MiB`, `0` quadros vazios).

### Sprint 12 · Implementar rastros e recuperação elástica da vegetação · [#19](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/19)

- [x] Manter um mapa de interação dinâmica na GPU para registrar direção e intensidade dos rastros temporários.
- [x] Implementar recuperação gradual com elasticidade, amortecimento e tempo de recuperação configuráveis por espécie.
- [x] Acumular impactos consecutivos com limite de deformação e permitir vegetação parcialmente amassada.
- [x] Preservar rastros temporariamente ao descarregar e recarregar chunks, respeitando o tempo decorrido.
- [x] Anexar testes e capturas com passagem da esfera, impactos repetidos, retirada do objeto e retorno à posição de repouso.
- **Aceite** — concluído em [docs/validacao/sprint-12/README.md](validacao/sprint-12/README.md) e consolidado na Sprint 12.1 ([docs/validacao/sprint-12-1/README.md](validacao/sprint-12-1/README.md)): **102/102 Edit Mode** e **22/22 Play Mode** aprovados (**`124/124`**), mapa ping-pong GPU `R16G16B16A16_SFloat` (`GrassTrailSimulation.compute` + `GrassTrailMapSystem`, `4,00 MiB`, passo fixo `60 Hz` independente de FPS 30–240, pausa com `0` alteração, contato vertical 3D via heightmap do terreno e varredura contínua `prevPos → currPos`), recuperação elástica amortecida por espécie (`_GrassSpeciesTrailParams[16]`), sequência visual no `CampoMultibioma` (`3,251%` → `3,688%` → `1,798%` → `0,0000%`) e matriz Full HD **A–H** (`1920 × 1080`, `790.896` folhas idênticas): custo ocioso `+0,01 ms`, custo incremental de 1 interator + rastros **`+0,06 ms`** sobre colisão pura (`GPU p50 5,62 ms`, `Wall p95 5,97 ms`), 16 interatores + rastros `Wall p95 7,83 ms` (`0/800` quadros > `16,67 ms`).

### Sprint 13 · Continuidade, otimização e escalabilidade das interações na GPU · [#20](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/20)

Repetir a [matriz A–H da Sprint 12.1](validacao/sprint-12-1/README.md) com as últimas correções de trajetória antes de otimizar. Usar essa execução como referência para as etapas abaixo.

#### 1. Continuidade dos rastros e contato com o terreno

- [x] Manter o histórico da última posição simulada por interator e por mapa. Cruzar a fronteira de dois terrenos nas duas direções e inverter a ordem de atualização dos controladores. Verificar continuidade sem duplicar impactos.
- [x] Reiniciar o histórico ao limpar ou desativar rastros e quando um objeto sair da seleção. Deslocar a esfera 8 m enquanto estiver inativa e confirmar que a reativação deixa intacto o trecho percorrido sem contato.
- [x] Vincular a textura de alturas a `HeightVersion` e à identidade do `TerrainData`. Atualizar a região afetada por escultura e verificar que pinturas de densidade ou textura não recriam o heightmap.
- [x] Testar a esfera jogável em percurso em L. Medir o rastro nos dois segmentos e confirmar ausência de deformação na diagonal, fora do raio de contato. Incluir 90 e 165 FPS e intervalos variáveis no teste de trajetória da Sprint 12.1.

#### 2. Seleção espacial e custo de simulação

- [x] Aplicar máscaras individuais por chunk nos caminhos de culling por CPU e GPU, incluindo `GrassGpuCulling.compute`. Comparar os interatores selecionados por chunk com uma referência sem descarte espacial.
- [x] Dividir o mapa em tiles com expiração independente. Limitar os despachos de `GrassTrailSimulation.compute` às regiões de contato e recuperação, preservando os dados válidos ao deslocar a janela. Confirmar zero despachos após a expiração total.
- [x] Aplicar LOD de interação e verificar continuidade visual nas transições de distância, nas bordas dos tiles e após descarregar e recarregar chunks.
- [x] Reutilizar buffers e acompanhar a memória ativa e reservada. Expor no Inspector objetos registrados e processados, chunks e tiles ativos, despachos e visualização dos canais de direção, amassamento e idade.

#### 3. Benchmark e critérios de aceite

- [x] Comparar 0, 1, 4, 8, 16, 32, 64 e 128 objetos simultâneos em Development Build Full HD, com a mesma seed, câmera e percurso. Separar objetos registrados, selecionados e efetivamente processados. Acima do limite atual de 16, identificar explicitamente qualquer descarte ou processamento em lotes.
- [x] Comparar mapas de 256², 512² e 1024² texels com a mesma extensão mundial. Repetir com câmera fixa e com objetos móveis durante streaming, incluindo cruzamento de terrenos, teletransporte e recuperação sem contato.
- [x] Executar um teste prolongado com voltas repetidas após aquecimento. Verificar estabilização da memória e ausência de alocações gerenciadas por quadro atribuíveis às interações. Usar o Profiler ou um contador calibrado e registrar medições indisponíveis como `N/A`.
- [x] Publicar em `docs/validacao/sprint-13/` os CSVs, resultados EditMode e PlayMode, capturas comparáveis e condições de reprodução. Registrar CPU, GPU e Frame Wall p50/p95/p99, quadros acima de 16,67 ms, memória, GC por quadro e contadores de atividade. Invalidar execuções que não exercitem o cenário declarado.
- **Aceite** — concluído em [docs/validacao/sprint-13/README.md](validacao/sprint-13/README.md) e consolidado na Sprint 13.1 ([docs/validacao/sprint-13-1/README.md](validacao/sprint-13-1/README.md)): **113/113 Edit Mode** e **23/23 Play Mode** aprovados (**`136/136`**), lista dinâmica por tile sem descarte silencioso (128 objetos em 1 único tile), histórico independente por mapa, máscaras individuais por chunk em CPU e `GrassGpuCulling.compute`, expiração em `WorldTileKey`, `HeightVersion`, benchmark Full HD `0→128` (`GPU p50 6,38 ms`, `Wall p95/p99 10,81/12,79 ms`, `0/200` > `16,67 ms` com `128` objetos), comparativo `256²/512²/1024²` (`6,34/6,40/6,43 ms` GPU p50) e teste prolongado de `600` quadros (`4,99 → 4,99 MiB`, `Wall p95 8,31 ms`, `0,17%` > `16,67 ms`).

## Módulo 7 · Realismo visual e direção artística

O épico [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22) sucede o módulo 6. A migração [#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28) vem antes da Sprint 14 para evitar trocar o renderizador no meio das comparações visuais. Para cada entrega, comparar antes e depois com a mesma câmera, luz, seed e percurso. Registrar mudanças deliberadas de configuração e medir em Full HD CPU e GPU p50/p95, memória e triângulos. Separar medições de estimativas e vincular as evidências ao relatório final.

### Entrega transversal · Migrar SampleScene para streaming e preservar a cena de compatibilidade · [#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28)

Registrar a referência em `ChunkMeshes` antes de migrar. Guardar as evidências em `docs/validacao/issue-28/`.

- [x] Preservar o cenário legado em Assets/Scenes/Tests/ChunkMeshesCompatibility.unity com os testes de ChunkMeshes e Shader Graph, sem serializar as malhas geradas.
- [x] Migrar a SampleScene demonstrativa para IndirectInstanced com streaming, mantendo câmera, terreno, identidade visual e alternativa compatível.
- [x] Validar início em Play Mode e alternância F1/F2/F3 na build Full HD. Verificar cobertura após teletransporte e além de X = 448 m.
- [x] Comparar tempo até primeira cobertura e estabilização, memória, fila e quadros sem folhas. Confirmar que a geração indireta não é interrompida pelo orçamento.
- [x] Anexar comparativos visuais, testes reproduzíveis e medições conforme o protocolo de [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22).
- **Aceite** — concluído em [docs/validacao/issue-28/README.md](validacao/issue-28/README.md): **118/118 Edit Mode** e **25/25 Play Mode** aprovados (**`143/143`**), cena legada preservada em `Assets/Scenes/Tests/ChunkMeshesCompatibility.unity` (`28,5 KiB`, sem malhas serializadas), `SampleScene.unity` migrada para `IndirectInstanced` + `Compact16Bytes` + `ProgressiveV2` + `Streaming` Async Burst com redução de memória própria de **`4.100,12 → 4,65 MiB` (`-99,89%`, `881×` menor)**, estabilização **`16,3×` mais rápida** (`45,6 s → 2,8 s`), **GPU p50 `-36,4%`** (`2,14 → 1,36 ms`), `0/200` quadros vazios, drenagem pós-percurso em `193,7 ms` (`61` quadros), cobertura confirmada em `X = 520 m` (`72.005` folhas) e `X = 780 m` sem aborto por orçamento, alternância `F1/F2/F3` validada e comparativos visuais anexados ([comparison-default.png](validacao/issue-28/comparison-default.png), [comparison-beyond-448m.png](validacao/issue-28/comparison-beyond-448m.png)).

### Sprint 14 · Aprimorar iluminação, translucência e oclusão da grama · [#23](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/23)

- [x] Simular transmissão de luz pela folha e realce em contraluz.
- [x] Modular a oclusão ambiente pela altura da folha e pela densidade do tufo, evitando escurecimento duplicado junto à raiz.
- [x] Permitir brilho anisotrópico aproximado e rugosidade por espécie, distinguindo folhas verdes e secas.
- [x] Conferir as transições de LOD e comparar os dois caminhos de renderização, documentando diferenças.
- [x] Anexar comparativos visuais, testes reproduzíveis e medições conforme o protocolo de [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22).
- **Aceite** — concluído em [docs/validacao/sprint-14/README.md](validacao/sprint-14/README.md): **122/122 Edit Mode** e **26/26 Play Mode** aprovados (**`148/148`**), transmissão de luz / contraluz (`+17,97%` luminância média em contraluz), AO modulado por altura e densidade do tufo com relaxamento anti-escurecimento duplicado na raiz, brilho anisotrópico Kajiya-Kay (`bladeTangentWS`) e rugosidade por espécie (`0,38` verde vs `0,82` seca), benchmark A/B Full HD idêntico (`591.614` folhas, `2.263.144` triângulos, `+0,33 ms` GPU p50 `4,83 → 5,16 ms`, `+0,00 MiB` memória `4,99 MiB`) e comparativos visuais anexados ([comparison-backlit.png](validacao/sprint-14/comparison-backlit.png), [comparison-green-vs-dry.png](validacao/sprint-14/comparison-green-vs-dry.png), [comparison-lod-transitions.png](validacao/sprint-14/comparison-lod-transitions.png)).

### Sprint 15 · Variar a forma e a maturidade das folhas · [#24](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/24)

- [x] Derivar maturidade estável da seed e da identidade da raiz. Permitir configurar as proporções de folhas jovens, adultas, maduras e secas.
- [x] Relacionar maturidade a altura, cor, largura, curvatura, peso da ponta e rigidez.
- [x] Implementar dobra transversal em V, nervura por normais e variação longitudinal de largura. Avaliar custo com a mesma densidade e segmentação.
- [x] Validar raízes fixas, normais, silhueta e identidade após recarga, troca de LOD e regeneração regional.
- [x] Anexar comparativos visuais, testes reproduzíveis e medições conforme o protocolo de [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22).
- **Aceite** — concluído em [docs/validacao/sprint-15/README.md](validacao/sprint-15/README.md): **125/125 Edit Mode** e **28/28 Play Mode** aprovados (**`153/153`**), 4 estágios determinísticos (`Young/Adult/Mature/Dry`) invariantes a recarga/LOD/regeneração regional (`0` pixels divergentes após recarga), dobra transversal em V (raiz estritamente fixa em `h = 0`), nervura central por normais, variação longitudinal de largura e peso cúbico da ponta com **`0` triângulos extras** e **`0 B` por instância**, benchmark estacionário A/B com `790.896` folhas idênticas (`+0,11 ms` GPU p50 `5,61 → 5,72 ms`, `+0,09 ms` GPU p95, `4,99 MiB`), resistência dinâmica de `60 s` com **`0 / 11.353` (`0,000%`) quadros > `16,67 ms`** (`GPU p50/p95 5,17/6,23 ms`, `Wall p95/p99 10,41/11,98 ms`, pior quadro `14,53 ms`, drenagem `24 → 0` em `125,2 ms`) e comparativos visuais anexados ([comparison-closeup-shape.png](validacao/sprint-15/comparison-closeup-shape.png), [comparison-maturity-mix.png](validacao/sprint-15/comparison-maturity-mix.png), [comparison-lod-silhouette.png](validacao/sprint-15/comparison-lod-silhouette.png)).

### Sprint 16 · Implementar vento procedural em três escalas · [#25](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/25)

- [ ] Expor intensidade, direção, duração e deslocamento das rajadas com turbulência regional de baixa frequência.
- [ ] Variar fase, atraso e movimento residual por altura e rigidez, preservando a raiz.
- [ ] Combinar vento com deformação por contato e recuperação elástica. Conferir continuidade nas bordas e entre LODs.
- [ ] Registrar sequências em repouso, com rajadas e após passagem da esfera nas três cenas.
- [ ] Anexar comparativos visuais, testes reproduzíveis e medições conforme o protocolo de [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22).

### Sprint 17 · Suavizar clareiras e integrar a grama ao solo · [#26](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/26)

- [ ] Expor curva de resposta do ruído à densidade e MinimumCoverage por área elegível. Preservar máscara zero, exclusões por habitat e determinismo.
- [ ] Avaliar Blue Noise ou Poisson Disk como opção de distribuição das raízes para reduzir fileiras e agrupamentos artificiais. Expor a distância mínima entre centros de tufos no Inspector e manter disponível a dispersão atual.
- [ ] Comparar os modos no CampoMultibioma com a mesma semente, em vista rasante e superior. Medir espaçamento entre vizinhos, densidade e custo de geração. Verificar continuidade nas bordas dos chunks e repetibilidade após recarregamento.
- [ ] Ajustar cor do solo pela espécie dominante, variar solo exposto e combinar sombra de raiz e oclusão local com a iluminação da Sprint 14.
- [ ] Manter a transição para os mapas distantes de cobertura e cor em atualizações completas e regionais.
- [ ] Comparar clareiras, trilhas, encostas e limites de chunks de perto e com câmera elevada. Registrar a cobertura por faixa de ruído.
- [ ] Anexar comparativos visuais, testes reproduzíveis e medições conforme o protocolo de [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22).

### Sprint 17.1 · Preservar a cobertura visual da grama à distância · [#29](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/29)

Preservar a percepção de densidade, volume, cor e movimento quando os LODs reduzem as folhas visíveis e o terreno assume a representação do campo.

- [ ] Antes de calibrar a cobertura distante, investigar e reduzir os picos de tempo de quadro no afastamento da câmera (`Retreat`) na [tarefa de otimização #30](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/30). Comparar o custo de GPU, o overdraw e o streaming com a [referência da Sprint 14](validacao/sprint-14/README.md) e verificar a continuidade visual em movimento.

#### Implementação

- [ ] Estimar a cobertura projetada por espécie e LOD. Compensar a largura com limite artístico e preencher a cobertura residual no terreno usando `GrassCoverageMap` e `GrassMeanColorMap`.
- [ ] Comparar tufos agregados e impostores com a geometria atual. Avaliar camadas de vegetação (shell texturing) como alternativa experimental. Preservar a cobertura dos mipmaps quando houver recorte alfa.
- [ ] Sobrepor progressivamente as representações e integrar iluminação, normais, oclusão e vento das Sprints 14 e 16. Preservar clareiras, trilhas, máscaras de exclusão e limites entre habitats após regeneração completa e regional.
- [ ] Expor controles e visualizações de cobertura geométrica, complementar e final, solo exposto e erro por LOD no Inspector. Incluir os controles nos presets da Sprint 18.

#### Validação e metas iniciais

- [ ] Comparar cada distância com uma referência de alta densidade na mesma posição de câmera, com seed, luz e vento reproduzíveis. Medir antes, durante e depois de cada transição, inclusive após o desaparecimento das folhas.
- [ ] Validar nas três cenas com câmera rasante, elevada e em movimento, incluindo encostas, contraluz e rajadas. Buscar erro de cobertura aparente ≤ 5 pontos percentuais, variação de luminância ≤ 5% e ΔE2000 médio ≤ 3, sem transições perceptíveis ou preenchimento de zonas proibidas.
- [ ] Em Full HD, comparar com a configuração atual no mesmo percurso. Buscar custo adicional de GPU p50 ≤ 1 ms e Frame Wall p95 ≤ 16,67 ms. Registrar CPU/GPU p50 e p95, memória, triângulos e overdraw. Publicar CSVs, capturas e justificativa da técnica escolhida em `docs/validacao/sprint-17-1/` para a Sprint 19.

### Sprint 18 · Criar presets artísticos e ferramentas do Inspector · [#27](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/27)

- [ ] Criar GrassVisualPreset como ScriptableObject com grupos de cor, geometria, vento, iluminação, distribuição, integração com terreno, LOD e cobertura à distância da Sprint 17.1.
- [ ] Oferecer presets iniciais de prado de primavera, campo de verão, grama seca, vegetação alpina, campo selvagem, grama tropical e gramado aparado.
- [ ] Salvar, carregar, importar, exportar e aplicar grupos seletivamente. Permitir prévia local, comparação A/B, restauração e Undo.
- [ ] Testar persistência, isolamento de materiais e cenas, compatibilidade com configurações existentes e regeneração apenas quando necessária.
- [ ] Anexar comparativos visuais, testes reproduzíveis e medições conforme o protocolo de [#22](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/22).

## Encerramento · Sprint 19 · [#21](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/21)

Após o aceite dos sete módulos, incluindo a migração [#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28) e a Sprint 18, usar a mesma revisão para as duas entregas.

- [ ] Atualizar o [guia de arquitetura](arquitetura.md) com diagramas de componentes e sequência. Seguir uma raiz do Terrain ao pixel e mapear origem, destino, arquivos, métodos, dados, unidades, ciclo de vida e responsabilidade pela memória em cada conexão. Explicar os caminhos de renderização, as interações, a iluminação, a maturidade, o vento, os presets, as três cenas demonstrativas e a cena de compatibilidade e como adicionar e diagnosticar uma espécie.
- [ ] Criar `docs/relatorio-final.md` com resumo executivo e uma seção por sprint de implementação (01–18), incluindo a 07.1, a migração [#28](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/28) e os refinamentos. Relacionar problemas, motivos, alternativas, medidas adotadas, detalhes técnicos, resultados e limitações a issues, commits e testes.
- [ ] Incluir imagens comparativas com legendas, gráficos de desempenho, condições de medição e links para os dados brutos. Distinguir medições de estimativas e sinalizar cenários incomparáveis.
- [ ] Repetir Edit Mode, Play Mode e o percurso em Development Build nas cenas SampleScene, CampoExuberante e CampoMultibioma. Conferir também ChunkMeshesCompatibility. Registrar configurações, plataformas, resultados e lacunas em `docs/validacao/sprint-19/`.
- [ ] Conferir números, links e diagramas. Publicar os dois documentos no README e na issue [#21](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/21) com uma matriz de rastreabilidade por sprint.

## Fechamento no GitHub

Para cada sprint, salvar em `docs/validacao/sprint-NN/` um relatório com revisão, configuração, passos, resultado esperado e observado, evidências e limitações. Anexar ou vincular esse material à issue correspondente. Marcar apenas critérios demonstrados e registrar falhas reproduzíveis antes de encerrar.

Fechar cada épico após o aceite de todas as suas entregas. Na Sprint 19, atualizar o [benchmark](benchmark/README.md) e conferir a matriz de plataformas efetivamente testadas antes de fechar a issue [#21](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/21).
