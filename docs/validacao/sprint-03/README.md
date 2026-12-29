# Relatório de Validação — Sprint 03 (#5 · Densidade determinística, escala mundial e mapa de densidade)

- **Issue / Módulo:** Módulo 2 — Distribuição procedural · Entrega `#5`
- **Data:** `29/12/2026`
- **Revisão base:** `26f3eff` (`feat(sprint-02)`) + implementação da Sprint 03
- **Ambiente:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, AMD Ryzen 7 5700X, NVIDIA GeForce RTX 5060

## 1. Implementação entregue

| Componente | Evolução implementada |
|---|---|
| [GrassModels.cs](../../../Assets/Scripts/GrassModels.cs) | Adicionado enum `GrassNoiseSpaceMode` (`NormalizedLegacy = 0`, `WorldMeters = 1`) preservando 100% o comportamento existente para cenas antigas. |
| [GrassDistributionSampler.cs](../../../Assets/Scripts/GrassDistributionSampler.cs) | (a) `EvaluateNoiseScore` em escala mundial (`WorldMeters`, períodos em metros para Perlin e Voronoi com bias positivo contra simetria em 0), independente do tamanho do terreno e contínua entre terrenos adjacentes; (b) suporte ao mapa de densidade opcional (`DensityMap`, valor neutro `1,0`, cache CPU sem alocações por célula com interpolação bilinear no canal `R` e `RefreshDensityMapCache()`); (c) `SourceAttemptIndex` em `GrassBladeSample` e ordenação canônica `SortSamplesByCellAndAttempt`. |
| [GrassCoverageMapGenerator.cs](../../../Assets/Scripts/GrassCoverageMapGenerator.cs) | Alinhado para usar `GrassDistributionSampler.EvaluateNoiseScore` (escala mundial ou legada) e o mesmo `DensityMap`, garantindo cobertura `0` nas regiões com máscara zero e gradiente contínuo nas transições. |
| [GrassMeshBuilder.cs](../../../Assets/Scripts/GrassMeshBuilder.cs), [GrassStreamingManager.cs](../../../Assets/Scripts/GrassStreamingManager.cs) e [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs) | Propagação de `_noiseSpaceMode`, `_perlinWorldScaleMeters`, `_clumpingWorldScaleMeters` e `_densityMap` nos dois caminhos (`ChunkMeshes` e `IndirectInstanced + Streaming`), atualização do cache de máscara em `InvalidateRegion`, inclusão no `ComputeGenerationConfigHash` e **proteção contra mutação de material compartilhado persistente** (`M_Grass.mat` nunca é alterado em disco por `SyncShaderProperties()`). |
| [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) | Novos controles expostos na seção `Campo` com alternância automática de rótulos (`Período Perlin/Voronoi (m)` vs. `Escala legada 0..1`) e campo `Mapa de densidade (opcional, neutro = 1)`. |

## 2. Resultados da validação (esperado vs. observado)

| Verificação | Esperado | Observado | Evidência |
|---|---|---|---|
| **Edit Mode (`Unity.exe -runTests -testPlatform EditMode`)** | 100% aprovados (`0` falhas, `0` ignorados), incluindo testes novos da Sprint 03 | **62 / 62 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [editmode-results.xml](editmode-results.xml) |
| **Play Mode (`Unity.exe -runTests -testPlatform PlayMode`)** | Invalidação parcial em streaming após edição localizada da máscara de densidade | **8 / 8 aprovados**, `0` falhas, `0` ignorados (`ExitCode = 0`) | [playmode-results.xml](playmode-results.xml) |
| **Escala mundial entre terrenos de tamanhos diferentes e adjacentes** | Mesmo score em `(worldX, worldZ)` para terreno de `64 m` vs. `512 m` e continuidade na fronteira `X = 128 m` | Diferença exata `0,0` no mesmo ponto mundial e na costura; transição `< 0,03` em `0,1 m` (`Sprint03_WorldScaleNoise_...`) | [world-scale-noise-continuity.png](world-scale-noise-continuity.png) |
| **Invariância determinística (`7.745` tufos, 2 espécies)** | `0` divergências em `(CellX, CellZ, Attempt, Pos, Species, Yaw, Scale)` entre normal, ordem inversa, `chunkSize` `8/16/32` e fora da região editada | **`0` divergências** em todas as 4 comparações e **`0` alterações** fora da região editada (`Sprint03_DeterministicOrderInvariance_...`) | [determinism-comparison.md](determinism-comparison.md) |
| **Máscara zero, cheia e gradiente + paridade no Coverage Map** | Máscara zero = `0` plantas e `0%` cobertura; cheia == `null` bit-a-bit; gradiente monotônico nos 4 quartis | Zero = `0` plantas / `0,0%` cobertura; cheia == `null`; gradiente `172 → 539 → 826 → 1.100` tufos (`Sprint03_DensityMask_...`) | [density-mask-comparison.png](density-mask-comparison.png), [determinism-comparison.md](determinism-comparison.md) |
| **Isolamento de material compartilhado (`M_Grass.mat`)** | `SyncShaderProperties()` não muta assets persistentes em disco | `M_Grass.mat` inalterado em disco enquanto `_terrainPropertyBlock` recebe os valores isolados (`Sprint03_SharedPersistentMaterial_...`) | [editmode-results.xml](editmode-results.xml) |

## 3. Evidências visuais

### Máscara de densidade (esq.) · Tufos determinísticos por espécie (centro) · Coverage Map (dir.)
![Comparação da máscara de densidade](density-mask-comparison.png)

### Ruído Perlin + Voronoi entre dois terrenos adjacentes (`64 m` + `128 m`, fronteira em vermelho): `NormalizedLegacy` (esq.) vs. `WorldMeters` (dir.)
![Continuidade de escala mundial entre terrenos adjacentes](world-scale-noise-continuity.png)

## 4. Limitações registradas

- O mapa de densidade opcional utiliza leitura CPU via `GetPixels32()` em cache (requer textura com `Read/Write Enabled`); quando uma textura não legível é atribuída, o amostrador emite aviso explícito e aplica o valor neutro `1,0` sem interromper a geração.
- Cenas existentes (`SampleScene.unity`, `CampoExuberante.unity`) mantêm `NormalizedLegacy` como padrão serializado para preservar retrocompatibilidade até opt-in manual para `WorldMeters`.
