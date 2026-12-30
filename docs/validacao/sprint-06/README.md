# Relatório de Validação — Sprint 06 (#9 · Aplicar curvatura e torção)

- **Issue / Módulo:** Módulo 3 — Geometria das folhas · Entrega `#9` (encerra **Épico `#7`**)
- **Data:** `29/12/2026`
- **Revisão base:** `39bef61` (`feat(sprint-05)`) + implementação da Sprint 06 e build Full HD `1920 × 1080`
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Implementação entregue

| Componente | Evolução implementada |
|---|---|
| [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader) e [GrassMeshBuilder.cs](../../../Assets/Scripts/GrassMeshBuilder.cs) | Torção axial progressiva em torno da tangente local `tangentDir` via fórmula de Rodrigues sobre a curva quadrática de Bézier existente (`GrassBladeDeformationUtility.EvaluateSectionDeformation` espelhado exatamente no vertex shader): `t = 0` na raiz (`deslocamento = 0`, `torção = 0`), padrão global `0°` preservando perfis antigos, normais analíticas unitárias e ortogonais à tangente (`|N| = 1`, `dot(N, T) = 0`), e limite de `±135°` prevenindo inversões de face em qualquer nível de detalhe. Inclui também proteção de limite mínimo de vértices por tufo em `BuildChunksFromSamples` (ressalva da revisão da Sprint 05). |
| [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs), [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) e [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) | Adicionados `_bladeTwistDegrees` (`0°–120°`, padrão `0°`), `_bladeTwistVariation` (`0–1`) e parâmetros opcionais por espécie em `GrassClumpSettings` (`UseCustomBladeShape`, `BladeCurvature`, `MaxTwistDegrees`, `Stiffness`), sincronizados via `_GrassSpeciesShapeParams[16]` (ao vivo sem reamostragem), considerados em `CalculateMaxDeformationMargin()`, reversíveis em `PresetSnapshot` e expostos no Inspector. |
| [CampoMultibiomaSceneBuilder.cs](../../../Assets/Editor/CampoMultibiomaSceneBuilder.cs) e [CampoMultibioma.unity](../../../Assets/Scenes/CampoMultibioma.unity) | Aplicados os perfis artísticos por espécie (`Relva Alpina`: `0,12 / 5° / rigidez 0,80`; `Encosta Seca`: `0,28 / 20° / 0,50`; `Prado Largo`: `0,30 / 15° / 0,45`; `Capim Alto`: `0,52 / 35° / 0,20`), paleta verde naturalizada, clareira abrupta corrigida (`_minimumAcceptableNoise = 0,01`), paredão rochoso com silhueta recortada orgânica e sol baixo de fim de tarde (`28°`). |
| [GrassDevBuildRunner.cs](../../../Assets/Editor/GrassDevBuildRunner.cs) e [GrassSceneSwitcherOverlay.cs](../../../Assets/Scripts/GrassSceneSwitcherOverlay.cs) | Gerada a build Full HD `1920 × 1080` unificada (`Builds/DevBuild/TerrainGrassFullHD.exe`, `192,9 MiB`) contendo **todas as três cenas** (`CampoMultibioma`, `CampoExuberante`, `SampleScene`), com troca instantânea por `F1/F2/F3`, câmera livre compatível com `Unity.InputSystem` e suporte a `-loadScene`. |

## 2. Resultados da validação (esperado vs. observado)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), incluindo geometria Bézier + torção em LOD 0/1/2, bounds/normais em `ChunkMeshes`, proteção de limite mínimo por tufo e parâmetros por espécie | **75 / 75 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Reta (`0/0°`), Curva (`0,45/0°`) e Curva+Torcida (`0,45/65°`) sob vento, interação e fade OFF/ON sem erros nem cortes | **11 / 11 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
| **Invariantes geométricas (`LOD 0`, `LOD 1`, `LOD 2` · 4 espécies)** | Raiz fixa (`0,0000 m`), `|N| = 1`, `dot(N, T) = 0`, `0` inversões de face, UV/gradiente 100% preservados e expansão correta de bounds | **`0,0000 m`** na raiz, `|N| = 1,0000`, `|dot(N, T)| = 0,00000`, **`0` inversões de face**, **`100%`** UV/gradiente | [geometry-twist-metrics.md](geometry-twist-metrics.md) |
| **Sequência visual: Reta vs. Curva vs. Torcida + Vento, Interação e Fade** | Diferenciação nítida das silhuetas e sombreado das normais; vento, interação e fade contínuo sem inversões ou cortes | Comprovado nas 3 capturas URP reais (incluindo panorâmica Full HD `1920 × 1080` com `570.221` folhas desenhadas) | [straight-vs-curved-vs-twisted-profiles.png](straight-vs-curved-vs-twisted-profiles.png), [wind-interaction-fade-sequence.png](wind-interaction-fade-sequence.png), [campo-multibioma-sprint06.png](campo-multibioma-sprint06.png) |
| **Build Full HD `1920 × 1080` (todas as cenas)** | Executável Windows 64 compilado sem erros com `CampoMultibioma`, `CampoExuberante` e `SampleScene` | `Builds/DevBuild/TerrainGrassFullHD.exe` (`192,9 MiB`, `3` cenas, `ExitCode = 0`) | [GrassDevBuildRunner.cs](../../../Assets/Editor/GrassDevBuildRunner.cs) |

## 3. Evidências visuais

### Comparativo das silhuetas e normais sob luz direcional (`Capim Alto` 3 segmentos): Reta `0 / 0°` (esq.) · Curva `0,52 / 0°` (centro) · Curva + Torcida `0,52 / 65°` (dir.)
![Folha reta vs curva vs curva e torcida](straight-vs-curved-vs-twisted-profiles.png)

### Sequência GPU real (`GrassIndirectURP`): Repouso Fade OFF (sup. esq.) · Vento Fade OFF (sup. dir.) · Interação Fade OFF (inf. esq.) · Vento + Interação + Fade ON (inf. dir.)
![Sequência sob vento, interação e fade](wind-interaction-fade-sequence.png)

### Panorâmica Full HD (`1920 × 1080`) de `CampoMultibioma.unity` com curvatura, torção e rigidez por espécie (`570.221` folhas desenhadas)
![CampoMultibioma Full HD Sprint 06](campo-multibioma-sprint06.png)

## 4. Limitações registradas

- No caminho `ChunkMeshes`, curvatura e torção são aplicadas durante a construção das malhas (exigindo regeneração ao alterar os parâmetros); no caminho principal `IndirectInstanced`, curvatura, torção e rigidez por espécie atuam integralmente em tempo real na GPU sem reamostragem.
- A rigidez (`Stiffness`) modula a amplitude de resposta ao vento/interação sem alterar o deslocamento estático da curvatura Bézier base, mantendo previsibilidade visual dos perfis em repouso.
