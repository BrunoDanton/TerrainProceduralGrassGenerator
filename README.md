# Terrain Procedural Grass Generator

Vegetação procedural para **Unity Terrain**. O sistema distribui espécies conforme o solo, a altitude e a inclinação, ajusta o detalhe das folhas à distância e simula vento, contato e recuperação da grama.

![CampoMultibioma em contraluz, com as pontas das folhas iluminadas e as raízes em sombra](docs/validacao/sprint-14/backlit-on.png)

*CampoMultibioma · [Sprint 14](docs/validacao/sprint-14/README.md) · [Comparar a mesma cena com a iluminação desativada e ativada](docs/validacao/sprint-14/comparison-backlit.png)*

[Executar a demo](#executar-a-demo) · [Galeria](#galeria) · [Arquitetura](#arquitetura) · [Validação](#validação) · [Plano de implementação](docs/plano-implementacao.md)

## Executar a demo

1. No Unity Hub, adicione a pasta raiz do repositório e abra o projeto com **Unity 6000.3.9f1**. O [manifesto de pacotes](Packages/manifest.json) inclui URP e Burst.
2. Abra [CampoMultibioma.unity](Assets/Scenes/CampoMultibioma.unity) e pressione **Play**. Aproxime a câmera do solo para comparar as folhas das diferentes espécies.
3. Selecione o terreno e abra o componente `GrassGenerationController` no Inspector para explorar os parâmetros de distribuição, aparência, vento e interação.

Para gerar a demonstração com as três cenas no Windows x64, use **Tools → Grass Validation → Build All Scenes Full HD (1920x1080)**. O [script de build](Assets/Editor/GrassDevBuildRunner.cs) grava o executável em `Builds/DevBuild/TerrainGrassFullHD.exe`.

| Tecla na demo | O que explorar |
|---|---|
| **F1** · [CampoMultibioma](Assets/Scenes/CampoMultibioma.unity) | Transições entre espécies e resposta das folhas à luz. |
| **F2** · [CampoExuberante](Assets/Scenes/CampoExuberante.unity) | Cobertura de um campo denso em diferentes distâncias. |
| **F3** · [SampleScene](Assets/Scenes/SampleScene.unity) | Carregamento da vegetação à medida que a câmera percorre o terreno. |
| **P** | Alternar entre câmera livre e controle da esfera. |
| **V** e **I** | Alternar o vento e a colisão, respectivamente. O painel permite ajustar o raio e a força da interação. |

## Galeria

### Espécies e geometria das folhas

A distribuição combina [mapas de densidade](docs/validacao/sprint-03/README.md) com [regras de habitat](docs/validacao/sprint-04/README.md). Cada espécie tem uma silhueta própria. A curvatura e a torção mudam o perfil da folha e a forma como ela recebe luz.

| [Sprint 05 · Silhuetas das espécies](docs/validacao/sprint-05/README.md) | [Sprint 06 · Curvatura e torção](docs/validacao/sprint-06/README.md) |
|---|---|
| ![Quatro tufos com alturas, larguras e cores diferentes sobre uma escala comum](docs/validacao/sprint-05/species-silhouettes-comparison.png) | ![Folhas retas, curvas e torcidas vistas de frente](docs/validacao/sprint-06/straight-vs-curved-vs-twisted-profiles.png) |

### Transição de detalhe à distância

Na [Sprint 07.1](docs/validacao/sprint-07-1/README.md), a transição entre níveis de detalhe (LOD) passou a considerar a posição de cada raiz. No mapa de diagnóstico, as cores à esquerda revelam os limites dos blocos de terreno. À direita, as faixas acompanham a distância até a câmera.

![Mapa de LOD com blocos de cores uniformes à esquerda e transições graduais por raiz à direita](docs/validacao/sprint-07-1/smooth-lod-heatmap-elevated.png)

[Ver a comparação sem as cores de diagnóstico](docs/validacao/sprint-07-1/smooth-lod-vs-discrete-elevated.png)

### Contato e recuperação

Na [Sprint 11.2](docs/validacao/sprint-11-2/README.md), o teste com a esfera compara raios de interação de **2 m** à esquerda e **12 m** à direita. Observe como a área afetada aumenta enquanto as folhas se curvam ao redor da esfera.

![Vista próxima da esfera entre as folhas com dois raios de interação](docs/validacao/sprint-11-2/closeup-playable-sphere-2m-vs-12m.png)

A [Sprint 12](docs/validacao/sprint-12/visual-sequence-summary.md) registrou a recuperação após quatro passagens da esfera. A câmera permaneceu fixa e o vento foi desligado para isolar o efeito dos rastros.

| Após quatro passagens | Após 6 segundos | Após 50 segundos |
|---|---|---|
| ![Faixa de grama amassada após impactos repetidos](docs/validacao/sprint-12/03-repeated-impacts-trampled.png) | ![Rastro parcialmente recuperado](docs/validacao/sprint-12/04-mid-recovery.png) | ![Grama de volta à posição de repouso](docs/validacao/sprint-12/05-rest-recovered.png) |

## Arquitetura

O [controlador de geração](Assets/Scripts/GrassGenerationController.cs) coordena a leitura do terreno, a geração de raízes e o envio dos dados à GPU. O [Inspector](Assets/Editor/TerrainGrassGeneratorEditor.cs) reúne os controles de edição.

| Etapa | Responsabilidade | Código |
|---|---|---|
| Terreno e distribuição | Amostrar camadas, alturas e normais. Combinar ruído e regras por espécie para distribuir os tufos. | [TerrainDataProcessor](Assets/Scripts/TerrainDataProcessor.cs) · [VoronoiNoiseGenerator](Assets/Scripts/VoronoiNoiseGenerator.cs) |
| Streaming | Carregar e liberar blocos conforme a câmera se move, com geração assíncrona via Jobs e Burst. | [GrassStreamingManager](Assets/Scripts/GrassStreamingManager.cs) |
| Visibilidade e desenho | Selecionar os blocos visíveis e desenhar as instâncias por comandos indiretos. | [GrassGpuCullingSystem](Assets/Scripts/GrassGpuCullingSystem.cs) · [GrassIndirectRenderer](Assets/Scripts/GrassIndirectRenderer.cs) |
| Interação e iluminação | Atualizar o mapa de rastros, deformar as folhas e aplicar translucência, oclusão e brilho por espécie. | [GrassTrailMapSystem](Assets/Scripts/GrassTrailMapSystem.cs) · [GrassIndirectURP](Assets/Shaders/GrassIndirectURP.shader) |

As três cenas da demo usam `IndirectInstanced`. A cena [ChunkMeshesCompatibility](Assets/Scenes/Tests/ChunkMeshesCompatibility.unity) preserva o caminho legado para [comparações de cobertura e memória](docs/validacao/issue-28/README.md).

## Validação

Os [relatórios das sprints](docs/validacao/) reúnem capturas, condições de teste e medições. Para reproduzir os testes automatizados, abra **Window → General → Test Runner** e execute as suítes [EditMode](Assets/Editor/Tests/GrassSystemTests.cs) e [PlayMode](Assets/Tests/PlayMode/GrassPlayModeTests.cs).

- [Sprint 08 · Visibilidade e overdraw](docs/validacao/sprint-08/README.md) compara o descarte de geometria na CPU e na GPU.
- [Sprint 13.1 · Interações simultâneas](docs/validacao/sprint-13-1/README.md) compara percursos de 60 segundos com 0 e 128 interatores e mede quanto tempo a fila de carregamento leva para esvaziar.
- [Sprint 14 · Iluminação em Full HD](docs/validacao/sprint-14/README.md) compara a iluminação desligada e ligada. Com a câmera fixa e 790.896 folhas, o tempo de GPU no p95 passou de 15,45 para 15,81 ms. No percurso de 60 segundos com iluminação ligada, 5,10% dos quadros ultrapassaram o orçamento de 60 FPS. A [issue #30](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/30) acompanha os picos durante o afastamento da câmera.

## Licença

[MIT](LICENSE) © BrunoDanton
