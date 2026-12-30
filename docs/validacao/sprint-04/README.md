# Relatório de Validação — Sprint 04 (#6 · Habitats por espécie e orientação de tufos)

- **Issue / Módulo:** Módulo 2 — Distribuição procedural · Entrega `#6` (encerra Épico `#4`)
- **Data:** `29/12/2026`
- **Revisão base:** `e4d1970` (`feat(sprint-03)`) + implementação da Sprint 04
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Implementação entregue

| Componente | Evolução implementada |
|---|---|
| [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs) e [GrassModels.cs](../../../Assets/Scripts/GrassModels.cs) | Adicionados `GrassSpeciesLayerWeight` e `GrassSpeciesHabitatSettings` em `GrassSpeciesAppearance` (exposto em `BladeType.HabitatSettings`), com pesos por camada, curva de altitude, curva de inclinação, `CreateSmoothBandCurve(...)` e valores iniciais estritamente neutros (`HasActiveRules == false`, multiplicador `= 1,0`). |
| [GrassDistributionSampler.cs](../../../Assets/Scripts/GrassDistributionSampler.cs) e [GrassStreamingManager.cs](../../../Assets/Scripts/GrassStreamingManager.cs) | (a) Seleção ponderada por habitat (`EvaluateHabitatWeightsAt` / `SelectSpeciesIndexForHabitat`) com **regras pré-compiladas (`CompiledHabitatRule`)**, rejeição rápida de inclinação por comparação direta de cosseno (`normal.y ∈ [cos(max), cos(min)]`, `0` chamadas de `Mathf.Acos` com curvas constantes), curvas pré-amostradas em LUT de 65 pontos (`EvaluateLut65`, zero GC) e cálculo preguiçoso de `Mathf.Acos` somente quando há curva não-constante; (b) orientação comum por tufo (`ComputeDeterministicYawRadians`) combinando `DominantDirectionDegrees` com variação individual determinística via `AngularDispersion`; (c) cache de mapa de densidade migrado para canal único reutilizável (`byte[]`, 4× menor) com atualização estritamente regional sem alocação (`RefreshDensityMapRegion(Bounds)` via `GetRawTextureData<Color32>()`/`<byte>()`); (d) em `WorldMeters`, coordenadas inteiras mundiais e ancoragem ao centro da célula `(x + 0,5, z + 0,5)` eliminando repetição de padrões e perda de plantas na fronteira entre terrenos independentes e em coordenadas negativas. |
| [GrassCoverageMapGenerator.cs](../../../Assets/Scripts/GrassCoverageMapGenerator.cs) | Ponderação local por habitat em `EvaluateCoverageRectRaw`, `EvaluateCoveragePatchRaw`, `FillMeanColorRect` e `FillMeanColorRectNative`: cada texel calcula área projetada (`R`), altura relativa (`G`) e cor média distante (`MeanColorMap`) conforme os pesos ambientais locais das espécies elegíveis, preservando o contraste entre biomas (ex.: prado verde de folhas largas vs. encosta seca de folhas finas) mesmo após o fade geométrico, e zerando cobertura (`A = 0`) em zonas proibidas. |
| [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) e [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) | Regras de habitat e direção dominante incluídas em `ComputeGenerationConfigHash()`; seção **Habitat ambiental (camadas, altitude e inclinação · neutro = 1)** exposta por espécie no Inspector. |

## 2. Resultados da validação (esperado vs. observado)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), incluindo habitats pré-compilados, convergência estatística `2:1`/`3:2:1`, paridade próximo-distante por bioma, orientação, encontro de 4 chunks, cache regional zero-alloc e terrenos adjacentes/negativos | **69 / 69 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Modo indireto multi-espécie com habitats complementares por camada e direção dominante distinta | **9 / 9 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
| **Benchmark de habitats (`1, 4, 8 e 16 espécies`, `24.576` candidatos)** | Medir escalabilidade com pré-compilação, rejeição por cosseno (`0` `Acos`) e LUTs de 65 amostras vs. neutro | `1 sp`: `+8,6%` (`1.506 ns/cand`); `4 sp`: `+9,0%` (`1.512 ns`); `8 sp`: `+25,0%` (`1.734 ns`); `16 sp`: `+48,6%` (`2.060 ns`, cosseno+LUT) / `+71,2%` (`2.375 ns`, curva inclinação) | [habitat-benchmark.md](habitat-benchmark.md) |
| **Convergência estatística sob ambiente uniforme (`> 8.000` tufos)** | Pesos `2:1` convergem para `66,67% ± 2,0%`; pesos `3:2:1` convergem para `50,0% / 33,33% / 16,67% ± 2,0%`; paridade LUT vs. curva original `< 0,015` | Aprovado com `AnySpeciesNeedsSlopeAcos == false` para curvas constantes (`Sprint04_HabitatWeights_UniformEnvironmentConvergesToExactNormalizedRatio`) | [editmode-results.xml](editmode-results.xml) |
| **Paridade próximo vs. distante por bioma (`CoverageMap` + `MeanColorMap`)** | Prado verde largo (`0,11×0,95 m`) > encosta seca fina (`0,03×0,40 m`) em `R` (cobertura), `G` (altura) e `G−R` (croma verde), incluindo `UpdateCoverageRegion` e `A = 0` no paredão | Aprovado integralmente no mapa completo e na atualização regional (`Sprint04_HabitatCoverageAndMeanColor_PreserveDistinctNearFarBiomeAppearance`) | [editmode-results.xml](editmode-results.xml), [habitat-near-far-biomes.png](habitat-near-far-biomes.png) |
| **Atualização regional zero-alloc do mapa de densidade (`512×512`)** | Cache de canal único (`1 B/texel`), atualização parcial `< 1/16` da textura e zero cópia integral em 20 atualizações | `262.144 B` (`4×` menor que RGBA32), `delta GC < 8 KiB` em 20 chamadas (`Sprint04_DensityMapRegionalRefresh_...`) | [editmode-results.xml](editmode-results.xml) |
| **Terrenos adjacentes independentes e coordenadas negativas (`WorldMeters`)** | Zero repetição de padrões entre `A [0..64]` e `B [64..128]`, continuidade exata vs. terreno unificado `[0..128]` na fronteira `X=64` e validade em `[-64..0]` | `0` padrões repetidos e **`0` divergências** na costura `X=64` (`2.847 == 2.847`, `Sprint04_AdjacentIndependentTerrainsAndNegativeCoords_...`) | [editmode-results.xml](editmode-results.xml) |
| **Comparativo experimental `CampoExuberante` (`128×128 m`, somente-leitura)** | Comparar naturalidade entre `NormalizedLegacy` (atual) e `WorldMeters` (`28 m / 12 m`) sem modificar a cena | Legacy: `100,0%` cobertura / `0,0%` clareiras (`std = 126,7`) vs. `WorldMeters`: `94,8%` / `5,2%` clareiras (`std = 464,8`, `3,7×` mais variabilidade) | [campo-exuberante-worldmeters-comparison.md](campo-exuberante-worldmeters-comparison.md), [campo-exuberante-worldmeters-comparison.png](campo-exuberante-worldmeters-comparison.png) |
| **Espécies por habitat (camada + altitude + inclinação) e zonas proibidas** | Espécies ausentes nas zonas proibidas, proporção ~2:1 na transição, `0` plantas e `A=0` no paredão `> 45°` | Baixada `3.140 / 0` (`100%`), transição `2.668 / 1.939` (`57,9%`), encosta alta `0 / 1.322` (`0%`), paredão **`0 / 0`** (`Sprint04_SpeciesHabitat_...`) | [habitat-counts.md](habitat-counts.md) |
| **Orientação comum de tufo com variação determinística** | `AngularDispersion = 0` alinha em `60°` (`< 0,01°`); `0,25` varia deterministicamente dentro de `60° ± 45°` | Comprovado com `0` divergência entre execuções e dispersão real `> 10°` dentro da faixa (`Sprint04_ClumpCommonOrientation_...`) | [habitat-slope-and-seam.png](habitat-slope-and-seam.png) |
| **Encontro de 4 chunks (`32 × 32 m` em `(32, 32)`) em encosta de 2 camadas** | `0` divergências em posição, espécie e orientação comparado a 1 chunk contínuo de `64 × 64 m` | **`0` divergências** sobre `9.069` tufos (`Sprint04_SlopedTwoLayerFourChunkJunction_...`) | [habitat-counts.md](habitat-counts.md), [habitat-slope-and-seam.png](habitat-slope-and-seam.png) |

## 3. Evidências visuais

### Zonas de habitat e encontro de 4 chunks em vermelho (esq.) · Tufos por espécie (centro) · Vetores de orientação comum `45°` vs. `150°` (dir.)
![Habitats, transição gradual, encontro de 4 chunks e orientação de tufos](habitat-slope-and-seam.png)

### Comparativo experimental em `CampoExuberante` (`128×128 m`, somente-leitura): `NormalizedLegacy` (esq.) vs. `WorldMeters` `28 m / 12 m` (dir.)
![Comparativo CampoExuberante NormalizedLegacy vs WorldMeters](campo-exuberante-worldmeters-comparison.png)

### Paridade próximo vs. distante por bioma (Prado Verde Largo vs. Encosta Seca Fina + Paredão): Coverage Map (esq.) · MeanColorMap (centro) · Tufos próximos (dir.)
![Paridade próximo vs. distante por bioma no Coverage Map e MeanColorMap](habitat-near-far-biomes.png)

## 4. Limitações registradas

- As regras de habitat são avaliadas por candidato na posição exata da raiz (`WorldToNormalized(rootWorldPos)`), preservando ausência total de costuras mesmo com `LeafDispersion > 0`; para cenários extremos com `16+` espécies e milhões de candidatos por frame, a paralelização das regras pré-compiladas (`CompiledHabitatRule` + LUTs de 65 pontos) com Jobs e Burst fica preparada para o Módulo 5 (Sprint 09).
- As cenas principais (`SampleScene.unity`, `CampoExuberante.unity`) preservam `GrassSpeciesHabitatSettings` neutro (`HasActiveRules == false`), garantindo 100% de retrocompatibilidade sem custo adicional no amostrador.
