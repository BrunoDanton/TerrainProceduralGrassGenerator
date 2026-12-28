# Arquitetura do Terrain Procedural Grass Generator

O gerador transforma amostras de um Terrain em meshes de grama agrupadas por região. A CPU decide onde plantar e quais regiões desenhar. O Shader Graph anima as folhas. Este documento descreve a implementação em `7cfe668` e separa as mudanças planejadas no [quadro de entregas](https://github.com/users/BrunoDanton/projects/12).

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

### Geração sob demanda

1. O [Inspector](../Assets/Editor/TerrainGrassGeneratorEditor.cs) ou o menu de contexto chama `GenerateGrass()` no [controlador](../Assets/Scripts/GrassGenerationController.cs). A chamada remove o contêiner anterior e cria outra geração. O método `Start()` inicializa referências e recursos de interação.
2. O [processador de terreno](../Assets/Scripts/TerrainDataProcessor.cs) mantém os pesos do alphamap em memória e fornece altura, normal e cor. O controlador passa um peso mínimo de 0,5 para as camadas permitidas.
3. O [construtor de meshes](../Assets/Scripts/GrassMeshBuilder.cs) percorre células por chunk, combina Perlin e [Voronoi](../Assets/Scripts/VoronoiNoiseGenerator.cs) e filtra células por ruído e camada. Cada tentativa de plantio usa o primeiro tipo de folha, aplica dispersão e consulta novamente a altura.
4. O construtor cria os segmentos, centraliza os vértices no espaço local do chunk e atribui uma mesh e o material compartilhado a cada região ocupada. [GrassModels.cs](../Assets/Scripts/GrassModels.cs) define as configurações e os dados usados pelo controlador.

### Execução por frame

O controlador envia parâmetros de vento ao [Shader Graph](../Assets/Shaders/GrassShaderGraph.shadergraph). Quando a interação está ativa, alterna duas RenderTextures com um passe de atualização ou envia a posição e o raio do jogador no caminho alternativo. Ao destruir o controlador, libera as texturas.

O culling usa a distância da câmera ao centro do chunk e, opcionalmente, testa os limites expandidos contra o frustum. A lista de chunks é privada e preenchida durante a geração. A entrada em Play Mode após uma recarga de domínio pode deixar renderers na hierarquia sem referências nessa lista.

## Contratos de dados

| Dado | Implementação atual | Evolução prevista |
|---|---|---|
| Posição | Vértices locais ao chunk | Converter a raiz para espaço mundial antes de calcular distância |
| UV0 | Coordenadas da folha | Preservar em todos os níveis de detalhe |
| UV1 | O construtor não grava esse canal | XYZ para raiz local, W para variação estável |
| Cor dos vértices | RGB com gradiente e alfa com altura normalizada | Manter o alfa para a mistura vertical |
| Cor do chão | Textura difusa amostrada com UV do terreno nas camadas permitidas | Compor todas as camadas com escala e deslocamento próprios |
| Visibilidade | Distância ao centro e frustum | Distância aos bounds na CPU e redução por raiz na GPU |

## Evolução por marco

| Épico | Sprints | Decisão de arquitetura e validação |
|---|---|---|
| [Integração com o terreno](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/1) | 01–02 | Extrair o culling e gerar um mapa de cor. Validar a transição com o [plano detalhado](plano-grama.md). |
| [Distribuição procedural](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/4) | 03–04 | Separar seleção de espécies e tufos da construção das meshes. Regerar regiões em outra ordem e comparar posições com a mesma seed. |
| [Geometria das folhas](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/7) | 05–06 | Consumir os perfis de espécie e orientação de cada tufo. Preservar os canais usados pelo vento, interação e fade. |
| [Otimização da renderização](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/10) | 07–08 | Comparar LOD, instancing e culling na GPU com o mesmo percurso. Registrar o custo por plataforma antes de selecionar o caminho de renderização. |
| [Geração em tempo de execução](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/13) | 09–10 | Separar amostragem, cálculo e aplicação das meshes. Medir cache, Jobs, Burst e reutilização de chunks durante trajetos repetidos. |

## Limites e decisões em aberto

- **Material compartilhado.** Dois terrenos com mapas diferentes podem sobrescrever parâmetros do mesmo material. Antes de suportar múltiplos terrenos, testar propriedades por renderer ou materiais por terreno e medir o efeito no agrupamento dos desenhos.
- **Dados persistentes.** Alterar o layout dos canais exige regenerar meshes antigas. Repintar o solo exige atualizar o mapa de cor e, se os pesos alterarem a elegibilidade das células, regenerar a distribuição da área afetada.
- **Custo de renderização.** Reduzir folhas no shader ainda processa vértices. Medir separadamente o custo do fade e a economia do descarte de chunks no Profiler e no Frame Debugger.
- **Trabalho assíncrono.** A proposta para o último marco usa cópias das amostras e identifica cada geração por versão. Descartar resultados obsoletos antes de atribuir uma mesh a um chunk reutilizado.

## Verificação de mudanças

Usar a [SampleScene](../Assets/Scenes/SampleScene.unity) no Unity 6000.3.9f1. Registrar câmera, resolução, iluminação, densidade e percurso. Comparar a mesma região antes e depois, incluindo uma recarga de domínio e uma passagem pelas bordas dos chunks. Anexar os resultados à entrega da sprint e atualizar os contratos acima quando a implementação mudar.
