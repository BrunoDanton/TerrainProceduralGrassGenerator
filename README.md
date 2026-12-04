# Terrain Procedural Grass Generator

**Gerador procedural modular de vegetação para Unity Terrain com agrupamento por ruído (Perlin + Voronoi), culling por chunk e interação física em tempo real.**

Sistema desenvolvido em **C# para Unity** voltado à geração dinâmica de malhas de grama diretamente sobre o componente `Terrain`, com foco em modularidade (SOLID), performance em pipelines modernos (**URP / HDRP**) e customização completa via Inspector.

> [!IMPORTANT]
> **Parâmetros do projeto:**
> - **Engine:** Unity (`6000.3.9f1`, compatível com `2021.3+` em URP/HDRP)
> - **Licença:** MIT ([LICENSE](LICENSE))
> - **Arquitetura:** Separação modular entre processamento de terreno, geração de ruído, construção de malha adaptativa (16-bit/32-bit), controle em runtime e editor customizado.

---

## Módulos e Funcionalidades

| Código | Módulo | Arquivo Principal | Escopo Resumido |
| :--- | :--- | :--- | :--- |
| **M01** | **Controlador de Geração & Runtime** | `GrassGenerationController.cs` | Orquestra a geração por chunks, Frustum/Distance Culling, atualização de vento em shader e interação física com o jogador via RenderTexture/raio. |
| **M02** | **Construtor de Malhas Adaptativas** | `GrassMeshBuilder.cs` | Constrói lâminas segmentadas com vertex colors (altura no canal Alpha) e alterna automaticamente entre índices 16-bit e 32-bit (`UInt32`) ao superar 65k vértices. |
| **M03** | **Processador de Terreno** | `TerrainDataProcessor.cs` | Lê camadas pintadas (`Terrain Layers`), alturas e normais de inclinação (*slope alignment* com Slerp) para restringir o nascimento da grama. |
| **M04** | **Ruído Orgânico (Clumping)** | `VoronoiNoiseGenerator.cs` | Combina Perlin Noise e Voronoi Noise com limiar (*threshold*) configurável para criar tufos naturais, clareiras e trilhas. |
| **M05** | **Modelos & Editor Customizado** | `GrassModels.cs` · `TerrainGrassGeneratorEditor.cs` | Estruturas serializáveis de lâminas/camadas e Inspector customizado com botão **Gerar Grama** e organização por seções. |

---

## Stack Tecnológica

- **Engine & Linguagem:** **Unity 6 (`6000.3.9f1`) + C#**
- **Renderização & Shaders:** **URP / HDRP + Shader Graph (Two-Sided, Vertex Color + Wind/Interaction uniforms)**
- **Propriedades de Shader Esperadas:** `_WindParams` (`Vector4`), `_WindStrength` (`Float`), `_InteractionPos` (`Vector4`), `_InteractionRadius` (`Float`), `_InteractionMap` (`Texture2D`)

---

## Como Executar

### Pré-requisitos
- Unity Editor (`2021.3+` ou `6000.3+`) configurado com **URP** ou **HDRP**.

### Configuração Rápida
1. Abra o projeto na Unity ou importe `Assets/Scripts/` e `Assets/Editor/` para o seu projeto (mantendo `TerrainGrassGeneratorEditor.cs` em uma pasta `Editor`).
2. Configure um Shader Graph **Two-Sided** expondo as propriedades de vento e interação acima e crie os materiais `M_Grass` e `M_InteractionFade`.
3. Adicione o componente `GrassGenerationController` ao `GameObject` que contém o `Terrain`, configure as `Terrain Layers` e os tipos de lâmina no Inspector.
4. Clique em **Gerar Grama** no Inspector — os chunks são instanciados automaticamente sob o objeto `GrassContainer`.

---

## Estrutura do Repositório

```text
TerrainProceduralGrassGenerator/
├── Assets/
│   ├── Editor/
│   │   └── TerrainGrassGeneratorEditor.cs  # Inspector customizado
│   └── Scripts/
│       ├── GrassGenerationController.cs    # Orquestração, culling, vento e interação
│       ├── GrassMeshBuilder.cs             # Geração procedural de malhas (16/32-bit)
│       ├── GrassModels.cs                  # Modelos de configuração de lâminas e camadas
│       ├── TerrainDataProcessor.cs         # Leitura de Terrain Layers, alturas e normais
│       └── VoronoiNoiseGenerator.cs        # Ruído Voronoi/Perlin para agrupamento
├── ProjectSettings/                        # Configurações do projeto Unity
├── LICENSE                                 # Licença MIT
└── README.md                               # Visão geral do projeto
```
