# Plano de conclusão dos cinco módulos

Referência inicial em 29/12/2026 · main em `05dc5e1` · Unity 6000.3.9f1. As datas abaixo seguem as [issues do GitHub](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues). As caixas representam trabalho a verificar ou executar. A presença de código ou testes por si só não comprova aceite.

## Sequência e dependências

| Épico | Entregas | Condição para avançar |
|---|---|---|
| #1 Integração com o terreno | #2 → #3 | Coordenadas, raízes e aparência validadas nas duas cenas |
| #4 Distribuição procedural | #5 → #6 | A mesma célula mantém suas plantas após recarga |
| #7 Geometria das folhas | #8 → #9 | Perfis por espécie preservam a raiz ao animar |
| #10 Otimização da renderização | #11 → #12 | Comparação reproduzível dos caminhos de renderização |
| #13 Geração em tempo de execução | #14 → #15 | Streaming estável com atualização regional e descarte seguro |

A sequência de calendário permite comparar mudanças isoladas. A sprint 09 depende do amostrador das sprints 03 e 04 e pode começar mesmo se o experimento de GPU atrasar. A sprint 10 deve funcionar com o caminho de renderização compatível, independentemente da decisão da sprint 08.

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

### Sprint 08 · #12 · 12–25 abr

- [ ] Comparar `ChunkMeshes` e o caminho existente com `RenderMeshIndirect`. Prototipar compute shader opcional para filtrar bounds pelo frustum e compactar comandos visíveis por bloco, espécie e LOD. Evitar leitura de volta pela CPU a cada quadro.
- [ ] Comparar com o culling em CPU usando câmera parada, rápida e elevada. Avaliar oclusão em campo aberto e atrás de relevo, além de captura dedicada de overdraw real por pixel na GPU. Testar a seleção automática do caminho compatível sem suporte ao recurso.
- **Aceite** — sem descarte de vegetação visível. Registrar custo, compatibilidade e decisão por plataforma testada. Manter o protótipo desativado se o ganho não for reproduzível.

## Módulo 5 · Geração em tempo de execução

### Sprint 09 · #14 · 26 abr–09 mai

- [ ] Extrair de `TerrainDataProcessor` dados versionados de alturas, normais, pesos e máscaras. Definir quais regiões ficam desatualizadas após pintura, mudança de relevo ou alteração global do perfil.
- [ ] Prototipar Jobs e Burst no amostrador com dados nativos e saída determinística por célula. Manter acesso a objetos Unity e envio à GPU na thread principal. Liberar buffers somente após conclusão dos jobs.
- [ ] Comparar execução síncrona e paralela por seed, espécie, posição, tempo, alocações e latência até o chunk ficar visível.
- **Aceite** — mesmas células e espécies, tolerância de posição documentada antes do teste, sem vazamentos. Anexar resultados e preservar execução síncrona se a alternativa falhar.

### Sprint 10 · #15 · 10–23 mai

- [ ] Integrar resultados ao `GrassStreamingManager` usando o token de geração existente. Descartar respostas antigas após teletransporte ou edição e manter o chunk anterior até o substituto estar pronto quando possível.
- [ ] Verificar prioridade por proximidade, reutilização de malhas e blocos, limites de upload e memória. Testar edição no centro, na borda e no canto de quatro chunks durante carregamento.
- [ ] Repetir o percurso com a mesma câmera e seed. Como protocolo inicial, usar uma volta de aquecimento e cinco medidas, esvaziando a fila no mesmo ponto ao fim de cada volta.
- **Aceite** — sem duplicatas, resultados obsoletos ou regeneração fora da área afetada. Memória estabilizada após aquecimento e dentro do orçamento configurado. Anexar gráfico por volta, fila, chunks residentes e latência p95.

## Fechamento no GitHub

Para cada sprint, salvar em `docs/validacao/sprint-NN/` um relatório com revisão, configuração, passos, resultado esperado e observado, evidências e limitações. Anexar ou vincular esse material à issue correspondente. Marcar apenas critérios demonstrados e registrar falhas reproduzíveis antes de encerrar.

Fechar cada épico após o aceite das duas entregas. Ao fim da sprint 10, repetir a suíte completa e o percurso nas duas cenas, atualizar [arquitetura](arquitetura.md) e [benchmark](benchmark/README.md) e publicar a matriz de plataformas efetivamente testadas.
