# Arquitetura do Terrain Procedural Grass Generator

O gerador transforma amostras de um Terrain em meshes de grama agrupadas por região. A CPU decide onde plantar e quais regiões desenhar. O Shader Graph anima as folhas. A descrição acompanha o código da revisão `7cfe668`.

## Fluxo atual

```mermaid
flowchart TD
    Inspector[Inspector ou menu de contexto] -->|GenerateGrass| Controller[GrassGenerationController]
    Controller --> Processor[TerrainDataProcessor]
    Terrain[TerrainData] --> Processor
    Controller --> Builder[GrassMeshBuilder]
    Processor -->|alturas, normais e cores| Builder
    Noise[Perlin e Voronoi] --> Builder
    Models[GrassLayerConfig e BladeType] --> Builder
    Builder --> Container[GrassContainer]
    Container --> Chunks[GrassChunk com MeshFilter e MeshRenderer]
    Camera[Camera.main] --> Controller
    Controller -->|visibilidade por frame| Chunks
    Controller -->|vento e interação| Material[Material compartilhado]
    Chunks --> Material
    Material --> Shader[GrassShaderGraph]
```

## Ciclo de vida do controlador

O [GrassGenerationController](../Assets/Scripts/GrassGenerationController.cs) fica no mesmo GameObject que o Terrain. Há dois momentos distintos no ciclo de vida. A geração grava posições, cores e índices nas meshes. Durante a execução, o controlador altera a visibilidade e os parâmetros do material sem reconstruir essas meshes.

| Entrada | Efeito |
|---|---|
| `GenerateGrass()` | Inicializa referências, remove o contêiner anterior, limpa a lista de chunks e tenta ler o terreno. Se a leitura falhar, a chamada termina com a lista vazia. |
| `Start()` | Obtém o Terrain e a câmera principal e prepara as texturas de interação quando habilitadas. Não chama o gerador. |
| `Update()` | Atualiza vento e interação quando habilitados e depois avalia a visibilidade dos chunks. |
| `OnDestroy()` | Libera as duas texturas de renderização da interação. |

O [Inspector personalizado](../Assets/Editor/TerrainGrassGeneratorEditor.cs) e o menu de contexto chamam o mesmo método de geração. O comando de dados de teste preenche uma camada e um tipo de folha. Gerar a geometria é uma ação separada.

## 1. Do terreno à célula

O [TerrainDataProcessor](../Assets/Scripts/TerrainDataProcessor.cs) arredonda as dimensões X e Z do Terrain para inteiros e lê os pesos das texturas com `GetAlphamaps`. A matriz tem a ordem `[z, x, camada]`. A propriedade `TerrainHeight` representa a extensão horizontal em Z. A elevação em Y vem de `SampleHeight`.

O [GrassMeshBuilder](../Assets/Scripts/GrassMeshBuilder.cs) divide cada dimensão pelo tamanho do chunk e arredonda para cima. Limita o último intervalo de cada eixo à borda do terreno. Com 130 unidades de largura e chunks de 64, por exemplo, as três faixas têm larguras de 64, 64 e 2 unidades. Dentro de cada faixa, o gerador percorre X e Z em passos de uma unidade.

Para a célula `(x, z)`, o gerador calcula `u = x / TerrainWidth` e `v = z / TerrainHeight`. As coordenadas normalizadas alimentam o ruído, a leitura das camadas e a consulta da normal. Para amostrar a altura, o construtor usa X e Z sem somar a posição do Terrain. Isso pressupõe um terreno na origem.

### Filtro de ruído

O [VoronoiNoiseGenerator](../Assets/Scripts/VoronoiNoiseGenerator.cs) examina uma vizinhança de 3 × 3 células no espaço do ruído. Cada uma contém um ponto deslocado de forma determinística a partir das coordenadas da célula. O caminho usado pela grama mede a distância euclidiana ao ponto mais próximo, chamada F1, com deslocamento de intensidade 0,9.

```text
perlin = PerlinNoise(u × perlinNoiseScale, v × perlinNoiseScale)
grupo  = 1 − clamp01(F1)
valor  = perlin × (0,5 + 0,5 × grupo)
```

Perto de um ponto de Voronoi, o valor se aproxima do Perlin original. Longe dele, pode cair até a metade. A célula só avança se o valor superar `minimumAcceptableNoise`. O filtro decide se haverá tentativas de plantio naquela célula.

### Camadas e cor

Cada [GrassLayerConfig](../Assets/Scripts/GrassModels.cs) associa um índice de camada à permissão de gerar grama. O processador converte as coordenadas normalizadas em índices inteiros com `floor(uv × (resolução − 1))`. Para cada camada permitida com peso positivo e textura difusa, acumula a cor multiplicada pelo peso. O controlador exige uma soma de pesos de pelo menos 0,5.

Por exemplo, uma célula com 60% de grama permitida e 40% de terra desabilitada passa pelo filtro. A soma das cores é dividida por 0,6, portanto a folha recebe apenas a cor da textura de grama. A leitura usa `GetPixelBilinear(u, v)` na textura difusa, sem aplicar a repetição ou o deslocamento da Terrain Layer. O peso vem de um único ponto do alphamap.

## 2. Da célula à raiz

A normal interpolada define a rotação que alinha a vertical à superfície. `Quaternion.Slerp` mistura essa rotação com a identidade conforme `terrainNormalBlend`. Em zero as folhas ficam verticais. Em um seguem a normal do terreno.

Cada célula aceita executa até `grassDensity` tentativas. O construtor usa o primeiro `BladeType` da lista e calcula a probabilidade de cada tentativa com `Clamp01(DensityMultiplier / 5)`. Na [SampleScene](../Assets/Scenes/SampleScene.unity), dez tentativas com multiplicador um produzem em média duas folhas por célula aceita, antes do limite de vértices.

A cada sucesso, o construtor sorteia deslocamentos independentes em X e Z entre os extremos de `leafDispersion`, consulta a altura na nova posição e sorteia rotação em torno de Y e escala. As folhas compartilham a cor e a inclinação calculadas antes da dispersão. Os sorteios usam o estado global de `UnityEngine.Random`, por isso a distribuição individual pode mudar entre gerações.

## 3. Da raiz à mesh

`BuildBladeGeometry` usa largura e altura de `BladeType.BladeSize` multiplicadas pela escala sorteada. Cada `BladeSegment` define a largura do topo em unidades locais e a fração da altura que o segmento acrescenta. A soma das frações é limitada a um.

`BuildBladeRecursive` cria dois vértices na base e dois no topo de cada segmento, ligados por dois triângulos. A chamada seguinte recria o par na junção. Ao terminar a lista, cria um último par e um vértice central na altura total para fechar a ponta com um triângulo.

Assim, uma folha com **N segmentos** usa **4N + 3 vértices** e **2N + 1 triângulos**. No perfil de teste, os dois segmentos atingem 50% e 80% da altura. A ponta ocupa os 20% restantes. São 11 vértices e 5 triângulos por folha.

| Atributo | Como é produzido | Uso |
|---|---|---|
| Posição | A rotação orienta os pontos da folha em torno da raiz. O centro do chunk é subtraído ao finalizar a mesh. | Coordenadas locais do objeto renderizado |
| Normal | `RecalculateNormals()` após montar os triângulos | Iluminação da superfície |
| UV0 | U varia simetricamente em torno de 0,5 conforme a largura. V acompanha a altura acumulada. | Coordenadas ao longo da folha |
| Cor RGB | O construtor preserva matiz e saturação da cor do terreno e modula o brilho em HSV. | Cor base no shader |
| Cor A | Altura dividida pela altura total, de zero na raiz a um na ponta | Máscara de deformação e oclusão |

Quando o gradiente está ativo, o brilho varia entre `BaseBrightness` e `TipBrightness`. Nos vértices de base de cada segmento abaixo de 20% da altura, um fator extra varia de 0,7 na raiz até 1. Isso escurece a região próxima ao solo.

### Agrupamento dos objetos

O construtor verifica o limite de vértices antes de começar outra folha. Uma folha é sempre construída inteira e pode ultrapassar o limite pelo tamanho da última inserção. Se o limite for atingido, as células restantes do chunk ficam sem novas folhas.

Cada região ocupada gera um filho `GrassChunk_X_Z` sob `GrassContainer`. Sua posição é a média das raízes. O `MeshFilter` recebe a mesh, que usa índices de 32 bits acima de 65.000 vértices. O `MeshRenderer` compartilha o material dos demais chunks, recebe sombras e tem a projeção de sombras desligada. O objeto C# `GrassChunk` guarda o renderer, o centro e os limites mundiais obtidos na criação.

## 4. Vento, interação e iluminação

O [GrassShaderGraph](../Assets/Shaders/GrassShaderGraph.shadergraph) recebe os dados da mesh e as propriedades que o controlador escreve no material compartilhado. Uma atualização do material afeta todos os chunks que o usam.

**Vento.** O controlador converte o ângulo para radianos e monta `_WindParams` com o cosseno do ângulo, a turbulência, o seno do ângulo e o tempo sem escala multiplicado pela velocidade. Envia a intensidade separadamente em `_WindStrength`. O grafo combina posição, tempo e ondas senoidais. A máscara de altura reduz o deslocamento perto da raiz.

**Interação.** Quando habilitada, a inicialização cria duas RenderTextures ARGBFloat quadradas com a resolução do heightmap. O caminho escolhido depende dos recursos disponíveis.

- Com material de dissipação e ambas as texturas, `Graphics.Blit` lê uma textura e escreve na outra. O controlador envia o resultado como `_InteractionMap` e inverte os papéis no próximo frame.
- Sem esses recursos, havendo jogador e material de grama, o controlador grava a posição mundial e a força em `_InteractionPos` e o raio em `_InteractionRadius`. O grafo calcula a influência pela distância e pela direção relativa ao jogador.

O grafo desta revisão expõe as propriedades de posição e raio, mas não declara `_InteractionMap`. A alternância das texturas pelo controlador, por si só, não produz uma trilha visível nesse grafo. Os dois caminhos são mutuamente exclusivos no controlador.

**Superfície.** O grafo liga RGB à cor base, usa a altura da folha na oclusão e lê `_Smoothness` do material. A cor do terreno já está gravada nos vértices. Repintar o Terrain não altera a cor das meshes existentes até uma nova geração.

## 5. Visibilidade por câmera

No fim de `Update()`, `ProcessCulling()` procura `Camera.main` caso a referência esteja vazia. Sem câmera ou sem chunks registrados, retorna imediatamente. Com o teste de frustum ativo, calcula os seis planos uma vez por frame.

1. Mede a distância tridimensional entre a câmera e a média das raízes do chunk.
2. Acima de `maxRenderDistance`, desabilita o renderer inteiro. Uma borda próxima pode desaparecer quando o centro cruza o limite.
3. Dentro do alcance, se o frustum estiver ativo, expande uma cópia dos limites com `Bounds.Expand(frustumPadding)` e testa a caixa contra os planos. A margem afeta somente esse teste.
4. Altera `MeshRenderer.enabled` apenas quando a decisão muda. A mesh continua em memória.

A lista de chunks é preenchida durante `GenerateGrass()` e não é serializada. Após uma recarga de domínio, os objetos podem permanecer na hierarquia enquanto a lista volta a ficar vazia. Como `Start()` não percorre os filhos de `GrassContainer`, nesse estado o controlador não atualiza a visibilidade desses objetos.

## 6. Evolução atual — Instancing Indireto, Campo Contínuo e Campo Exuberante

A arquitetura evoluiu mantendo compatibilidade com o modo `ChunkMeshes` legado e adicionando o pipeline de alta densidade baseado em `Graphics.RenderMeshIndirect`:

- **Amostragem determinística (`GrassDistributionSampler`)**: compartilha distribuição entre `ChunkMeshes` e `IndirectInstanced`, com suporte a tufos, pesos por espécie e modo **Progressivo Direto V2** (`floor(q * mult + u)` com um único `u` por célula), garantindo conjuntos estritamente aninhados entre 5%, 100%, 160%, 220% e 300% sem sobre-amostragem nem segundo corte.
- **Streaming hierárquico com subcélulas esparsas (`GrassStreamingManager`)**: mantém chunks de `32 m` armazenando até `100%` uma única vez (com pré-carga na faixa mais leve) e concentra multiplicadores acima de `100%` apenas perto da câmera via subcélulas esparsas de `8 m` (até `40 m`) e `4 m` (até `15 m`) em intervalos semiabertos sem sobreposição nem lacunas, com antecipação por velocidade, cobertura traseira para giros de 180° e recuperação rápida pós-teleporte.
- **Pool GPU indireto (`GrassIndirectRenderer`)**: suporta registros compactos de `16 B` (com tabela de quantização por chunk) e completos de `32 B`, geometria independente por espécie e até `12` faixas de LOD (presets `Legado 5`, `Campo contínuo 7` e `Campo exuberante 9`), deduplicação de meshes de referência, proteção estrita de leitura dentro da reserva (`instanceCount <= ReservedCapacity`), reclamação in-place de blocos vazios intermediários e zero alocações GC por frame.
- **Shader indireto e integração com o terreno (`GrassIndirectURP.shader`, `GrassTerrainContinuousLit.shader`)**: reconstrói em `ReconstructGrassVertex` (compartilhado entre `ForwardLit`, `DepthOnly` e `DepthNormals`) compensação lateral de largura até `2,5×` pela curva das faixas (`UV3`), curvatura quadrática de Bézier apenas nas folhas segmentadas com raiz fixa (`UV4`), vento/interação em passo único, transição por tufo das camadas extras (`_LayerFadeRange`), *geometry fade*, *color blending* com `GrassCoverageMap` e isolamento completo por terreno via `MaterialPropertyBlock` (sem `Shader.SetGlobal*`).
- **Validação automatizada (`GrassSystemTests.cs`)**: **49/49 testes EditMode aprovados** em Unity `6000.3.9f1` / URP `17.3.0` / Direct3D12 (incluindo renderização real na GPU e zero alocações no GC).
