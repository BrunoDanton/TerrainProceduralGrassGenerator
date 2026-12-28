# Grama procedural • Distance culling e integração com o terreno

**Estado** — Planejado · 0 de 8 fases concluídas · Cena de validação [SampleScene](../Assets/Scenes/SampleScene.unity)

Ao afastar a câmera, a grama deve assumir a cor do solo e encolher até a raiz antes que um chunk inteiro deixe de ser renderizado. De perto, as folhas devem manter o gradiente, o vento e a interação com o jogador.

## Sequência de entrega

| Fase | Entrega | Depende de | Prioridade |
|---|---|---|---|
| 1 | Descarte por distância e frustum | — | Crítica |
| 2 | Amostragem das camadas do terreno | — | Alta |
| 3 | Mapa de cores do terreno | 2 | Alta |
| 4 | Dados da raiz na mesh | — | Alta |
| 5 | Redução gradual da geometria | 1, 4 | Crítica |
| 6 | Transição de cor e iluminação | 3, 5 | Crítica |
| 7 | Inspector e diagnóstico | 1–6 | Alta |
| 8 | Validação visual e de desempenho | 1–7 | Alta |

## Comportamento de referência

Valores iniciais para a SampleScene, em unidades Unity tratadas como metros. A GPU calcula a distância até a raiz de cada folha. A CPU usa a distância até o ponto mais próximo dos limites do chunk.

| Distância da raiz | Escala da folha e amplitude do vento | Mistura com o solo por distância |
|---:|---:|---:|
| 0–30 m | 100% | 0% |
| 40 m | 100% | 7% |
| 50 m | 100% | 26% |
| 60 m | 84% | 50% |
| 70 m | 50% | 74% |
| 80 m | 16% | 93% |
| 90 m ou mais | 0% | 100% |

Curvas de referência com variação individual desligada e intensidade máxima. A mistura vertical da raiz é independente. O descarte por distância ocorre quando **todo o chunk está além de 95 m**. O frustum pode descartar antes os chunks fora da visão.

## 1. Corrigir o culling

Arquivos envolvidos — [GrassGenerationController.cs](../Assets/Scripts/GrassGenerationController.cs), [GrassModels.cs](../Assets/Scripts/GrassModels.cs), novo `GrassCullingSystem.cs` e SampleScene.

- [ ] Registrar a configuração original da cena, que tem distância máxima igual a 1. Usar 95 m para os testes.
- [ ] Extrair o culling e comparar `Bounds.SqrDistance(cameraPosition)` com o quadrado da distância máxima.
- [ ] Reutilizar o array de seis planos do frustum. Atualizar o renderer apenas quando a visibilidade mudar.
- [ ] Incluir a deformação máxima do vento e da interação nos limites da mesh e aplicar margem inicial de 2 m ao teste de frustum.
- [ ] Recuperar os renderers sob `GrassContainer` ao iniciar com grama gerada no editor. Restaurar a visibilidade ao desligar o culling.

**Aceite** — Aproximar a câmera de uma quina de um chunk de 64 m com o centro fora do alcance. A parte próxima deve permanecer visível, inclusive após sair e entrar em Play Mode.

## 2. Corrigir a amostragem do terreno

Arquivo envolvido — [TerrainDataProcessor.cs](../Assets/Scripts/TerrainDataProcessor.cs).

- [ ] Separar `CanGenerateGrass` de `SampleTerrainColor`. Somar apenas pesos autorizados para decidir onde plantar e incluir todas as camadas na composição de cor.
- [ ] Converter a posição mundial para coordenadas locais do Terrain. Usar UV normalizada para o alphamap e aplicar `tileSize` e `tileOffset` de cada camada à textura difusa.
- [ ] Interpolar os pesos bilinearmente e preparar um índice das configurações por camada.
- [ ] Conferir a cor na posição final da raiz após a dispersão. Preservar o controle de geração nas bordas de estradas.

**Aceite** — Comparar pontos de referência em grama, terra e na transição entre ambas, com duas escalas de repetição e o Terrain deslocado da origem.

## 3. Gerar o Terrain Color Map

Novos arquivos — `TerrainColorMapGenerator.cs` e `TerrainColorMapBake.shader`.

- [ ] Compor as texturas difusas e os pesos na GPU, sem exigir leitura das texturas pela CPU. Excluir iluminação e sombras do mapa.
- [ ] Gerar mipmaps, conferir espaço de cor e orientação dos eixos, salvar o resultado como asset e liberar recursos temporários.
- [ ] Permitir regeneração manual após pintar o terreno, sem reconstruir meshes. Evitar geração por frame.
- [ ] Enviar `_TerrainColorMap`, `_TerrainWorldPosition` e `_TerrainWorldSize` ao shader. Usar Vertex Color quando o mapa estiver ausente.

| Resolução quadrada | Memória RGBA32 sem mipmaps |
|---:|---:|
| 512 | 1 MiB |
| 1024 | 4 MiB |
| 2048 (inicial) | 16 MiB |
| 4096 | 64 MiB |

**Aceite** — Conferir os quatro cantos e o centro do mapa. Uma área repintada deve aparecer na grama após regenerar somente o mapa.

## 4. Preparar as meshes

Arquivo envolvido — [GrassMeshBuilder.cs](../Assets/Scripts/GrassMeshBuilder.cs).

| Canal | Conteúdo |
|---|---|
| Position, Normal, UV0 | Geometria, normais e UV existentes |
| UV1.xyz | Raiz no espaço local do chunk |
| UV1.w | Valor estável entre 0 e 1 por folha |
| Color.rgb | Cor e variação da vegetação |
| Color.a | Altura normalizada da folha |

- [ ] Repetir a mesma raiz e o mesmo valor aleatório em todos os vértices da folha, inclusive na ponta.
- [ ] Aplicar à raiz a mesma conversão para espaço local usada nos vértices. Conferir se UV1 está livre antes de gravar.
- [ ] Evitar a leitura de cor por célula na CPU quando o mapa estiver disponível. Preservar o gradiente e a alternativa sem mapa.
- [ ] Medir o acréscimo de memória. Um Vector4 em float32 acrescenta 16 bytes por vértice.

**Aceite** — Com o fade desligado, comparar folhas com diferentes números de segmentos. Regenerar as meshes antigas antes de avaliar os novos canais.

## 5. Reduzir a geometria por distância

Integrar o novo `GrassDistanceFade.shadersubgraph` ao estágio de vértices do [GrassShaderGraph](../Assets/Shaders/GrassShaderGraph.shadergraph).

- [ ] Transformar a raiz de UV1.xyz para espaço mundial e calcular a distância até a câmera uma vez por vértice, usando a mesma referência para toda a folha.
- [ ] Começar com variação zero. Depois testar antecipação de até 5 m por folha usando UV1.w, sem ultrapassar o fim do intervalo.
- [ ] Aplicar a escala ao deslocamento total em relação à raiz, incluindo vento e interação uma única vez. Manter o material opaco.

```hlsl
// Posições no mesmo espaço. A deformação deve ser zero na raiz.
float d = distance(cameraWS, rootWS);
float shift = saturate(randomPerBlade) * fadeVariation;
float scale = 1.0 - smoothstep(50.0, 90.0, d + shift);
float3 finalWS = rootWS + (deformedWS - rootWS) * scale;
```

**Aceite** — Percorrer o intervalo de 50 a 95 m nos dois sentidos. A raiz permanece fixa, a folha desaparece até 90 m e o desligamento do renderer é imperceptível.

## 6. Integrar cor e iluminação

Criar `GrassTerrainBlend.shadersubgraph` e conectá-lo ao GrassShaderGraph.

- [ ] Amostrar o mapa pela posição mundial da raiz, sem deslocar a amostra com o vento.
- [ ] Usar Color.a para concentrar a cor do solo nos 40% inferiores da folha. Preservar variação e escurecimento perto da câmera.
- [ ] Aumentar a mistura por distância entre 30 e 90 m. Evitar aplicar o escurecimento da base sobre a cor final do solo a distância.
- [ ] Avaliar a interpolação das normais em espaço mundial, com intensidade inicial de 0,6. Normalizar o resultado e comparar o custo de armazenar ou amostrar a normal do terreno.

```hlsl
float rootMask = (1.0 - smoothstep(0.0, 0.4, height01)) * rootStrength;
float farMask = smoothstep(30.0, 90.0, d) * distanceStrength;
float3 nearColor = lerp(bladeColor, terrainColor, rootMask);
float3 finalColor = lerp(nearColor, terrainColor, farMask);
```

**Aceite** — Observar a transição sob luz frontal, lateral e sombra. Verificar se há uma faixa de cor ou brilho acompanhando a câmera.

## 7. Expor os controles no Inspector

Arquivos envolvidos — [TerrainGrassGeneratorEditor.cs](../Assets/Editor/TerrainGrassGeneratorEditor.cs) e GrassGenerationController.

| Grupo | Controles e valores iniciais |
|---|---|
| Culling | Distância e frustum ativos, máximo 95 m, margem 2 m |
| Geometria | Fade ativo, início 50 m, fim 90 m, variação de 0 a 5 m |
| Raiz | Intensidade 1, altura 0,4 |
| Cor a distância | Início 30 m, fim 90 m, intensidade 1 |
| Normais | Intensidade experimental 0,6 |
| Color Map | Resolução 2048, referência, gerar e visualizar |
| Diagnóstico | Bounds, distâncias, cor do terreno e fator de fade |

- [ ] Substituir as constantes dos exemplos por propriedades configuráveis. Atualizar o shader sem regenerar a geometria.
- [ ] Garantir início não negativo, fim maior que início e fim do fade geométrico dentro da distância máxima. Limitar as intensidades ao intervalo de 0 a 1.
- [ ] Avisar sobre mapas ausentes e meshes antigas. Exibir os intervalos de transição na Scene View.

**Aceite** — Ajustar os intervalos em Play Mode e verificar o resultado sem reconstruir as meshes.

## 8. Validar e registrar resultados

- [ ] Antes das mudanças, registrar uma captura da cena original. Para comparar desempenho, repetir o percurso com a mesma distância máxima de 95 m nas duas versões e confirmar que o culling está ativo.
- [ ] Fixar resolução, câmera, iluminação, densidade e distribuição das folhas. Comparar o mesmo percurso após aquecimento.
- [ ] Testar terreno plano, encostas, bordas entre camadas, câmera ao nível do solo, vista aérea, movimento rápido e retorno ao Play Mode.
- [ ] Repetir com vento e interação ligados e desligados. Comparar o fade isolado, o culling isolado e ambos combinados.
- [ ] Usar Unity Profiler para CPU, GPU e memória. Conferir os draws dos chunks no Frame Debugger.

| Métrica | Antes | Depois | Critério |
|---|---|---|---|
| GC Alloc do culling | — | — | 0 B/frame após aquecimento |
| Tempo de CPU e GPU | — | — | Registrar mediana e percentil 95 em ms |
| Draws da grama | — | — | Chunks descartados sem draws |
| Memória de meshes e mapa | — | — | Registrar aumento em MiB |
| Reconstruções durante o fade | — | — | Zero |
| Transição visual | — | — | Sem corte visível nas capturas e em movimento |

**Decisão de entrega** — Validar primeiro a continuidade visual. Encolher a geometria ainda exige processamento de vértices até o descarte do chunk. Usar as medições para decidir se a próxima etapa deve ser LOD, redução de densidade ou geração orientada à GPU.

Ficam para uma etapa posterior o streaming de chunks, Jobs e Burst, instancing indireto e a atualização parcial do mapa durante a pintura.
