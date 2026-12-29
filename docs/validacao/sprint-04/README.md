# Relatório de Validação — Sprint 04 (#6 · Habitats por espécie e orientação de tufos)

- **Issue / Módulo:** Módulo 2 — Distribuição procedural · Entrega `#6` (encerra Épico `#4`)
- **Data:** `29/12/2026`
- **Revisão base:** `e4d1970` (`feat(sprint-03)`) + implementação da Sprint 04
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Implementação entregue

| Componente | Evolução implementada |
|---|---|
| [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs) e [GrassModels.cs](../../../Assets/Scripts/GrassModels.cs) | Adicionados `GrassSpeciesLayerWeight` e `GrassSpeciesHabitatSettings` em `GrassSpeciesAppearance` (exposto em `BladeType.HabitatSettings`), com pesos por camada, curva de altitude, curva de inclinação, `CreateSmoothBandCurve(...)` e valores iniciais estritamente neutros (`HasActiveRules == false`, multiplicador `= 1,0`). |
| [GrassDistributionSampler.cs](../../../Assets/Scripts/GrassDistributionSampler.cs) e [GrassStreamingManager.cs](../../../Assets/Scripts/GrassStreamingManager.cs) | (a) Seleção ponderada por habitat (`EvaluateHabitatWeightsAt` / `SelectSpeciesIndexForHabitat`) combinando peso base da espécie com afinidade por camadas do alphamap, altitude e inclinação, normalizando entre espécies elegíveis e deixando a célula vazia (`-1`) quando todos os pesos forem zero; (b) orientação comum por tufo (`ComputeDeterministicYawRadians`) combinando `DominantDirectionDegrees` com variação individual determinística via `AngularDispersion`; (c) cache de mapa de densidade migrado para canal único reutilizável (`byte[]`, 4× menor) com atualização estritamente regional sem alocação (`RefreshDensityMapRegion(Bounds)` via `GetRawTextureData<Color32>()`/`<byte>()`); (d) em `WorldMeters`, coordenadas inteiras mundiais e ancoragem ao centro da célula `(x + 0,5, z + 0,5)` eliminando repetição de padrões e perda de plantas na fronteira entre terrenos independentes e em coordenadas negativas. |
| [GrassCoverageMapGenerator.cs](../../../Assets/Scripts/GrassCoverageMapGenerator.cs) | Integrada a verificação de elegibilidade ambiental (`EvaluateHabitatWeightsAt`) para zerar cobertura (`A = 0`) em zonas proibidas (ex.: paredões íngremes onde nenhuma espécie é elegível). |
| [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) e [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) | Regras de habitat e direção dominante incluídas em `ComputeGenerationConfigHash()`; seção **Habitat ambiental (camadas, altitude e inclinação · neutro = 1)** exposta por espécie no Inspector. |

## 2. Resultados da validação (esperado vs. observado)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), incluindo habitats, orientação, encontro de 4 chunks, cache regional zero-alloc e terrenos adjacentes/negativos | **67 / 67 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Modo indireto multi-espécie com habitats complementares por camada e direção dominante distinta | **9 / 9 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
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

## 4. Limitações registradas

- As regras de habitat são avaliadas por candidato na posição exata da raiz (`WorldToNormalized(rootWorldPos)`), preservando ausência total de costuras mesmo com `LeafDispersion > 0`; a ponderação local de cor média por habitat no `MeanColorMap` poderá ser refinada futuramente se biomas de cores opostas compartilharem a mesma faixa distante no Campo Contínuo.
- Cenas existentes (`SampleScene.unity`, `CampoExuberante.unity`) preservam `GrassSpeciesHabitatSettings` neutro (`HasActiveRules == false`) sem custo adicional no amostrador.
