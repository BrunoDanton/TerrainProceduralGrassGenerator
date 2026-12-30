# Relatório de Validação — Sprint 07.1 · LOD contínuo e transição individual por raiz

- **Módulo:** 4 · Otimização da renderização (Épico [#10](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/10))
- **Data:** 30/12/2026 | **Base:** `4031653` | **Unity:** `6000.3.9f1` | **URP:** `17.3.0` | **API:** `Direct3D 12`
- **Hardware:** `AMD Ryzen 7 5700X` | `NVIDIA GeForce RTX 5060` | **Resolução do benchmark:** `1920 × 1080` (`TerrainGrassFullHD.exe`)

---

## 1. Arquitetura implementada (híbrida CPU chunks + GPU por raiz)

Mantém chunks como unidade de memória, streaming e culling, e individualiza toda a transição visual por raiz no vertex shader ([GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader)), com **0 bytes extras por instância** (100% compatível com instâncias compactadas de 16 bytes) e **sem renderização simultânea de dois LODs**:

1. **Distância individual por raiz (`PerRootDistance`):** reutiliza `metricDist` a partir de `bladeRootWS` (`inst.pivotWS + worldBladeRootOffset`) com variação determinística por `inst.clumpRandom01` (`RootDistanceJitter`).
2. **Janelas parametrizadas de transição ([GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs)):** `GrassSmoothLodSettings` (`TransitionRatio`, `MinimumTransitionWidth`, `MaximumTransitionWidth`) com seleção conservadora de faixa por chunk (`EvaluateBandIndexConservative` em [GrassIndirectRenderer.cs](../../../Assets/Scripts/GrassIndirectRenderer.cs)) — o chunk só troca para a faixa simplificada após seu ponto mais próximo ultrapassar o fim da janela `transitionEnd`.
3. **Redução estocástica determinística (`DeterministicDensityFade`):** cada tufo encolhe suavemente em torno de sua própria raiz conforme `smoothstep(rand01 - halfSoft, rand01 + halfSoft, relTarget)` com cobertura integral garantida em `100%` (`relTarget >= 0.999`).
4. **Geomorphing contínuo das folhas (`GeometryMorphing`):** atenua progressivamente curvatura Bézier e torção axial ao cruzar transições de `GeometryTier`, preservando raiz estritamente imóvel (`0,0000 m`), normais unitárias, vento e interação.
5. **Compensação contínua de largura (`ContinuousWidthCompensation`):** sincronizada com a densidade efetiva por raiz via `rsqrt(max(effectiveDensity, 0.1))` e limitada por `_MaxWidthMultiplier`.
6. **Diagnóstico e Inspector:** novo modo `GrassDebugVisualizationMode.LodTransitionHeatmap` ([GrassModels.cs](../../../Assets/Scripts/GrassModels.cs)) e subseção **LOD — Transições suaves** em [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs).

---

## 2. Benchmark Full HD (`1920 × 1080`, D3D12, RTX 5060, fila inicial = 0) vs. Metas da Sprint 07.1

| Métrica | Referência Sprint 07 (estabilizada) | Meta Sprint 07.1 | **Observado Sprint 07.1 (`Smooth ON`)** | Controle mesma build (`Smooth OFF`) | Status |
|---|---:|---:|---:|---:|---|
| **GPU p50** | `9,21 ms` | `≤ 10,13 ms` | **`9,32 ms`** | `9,71 ms` | ✅ **Aprovado** |
| **GPU p95** | `12,59 ms` | `≤ 13,85 ms` | **`12,33 ms`** | `12,66 ms` | ✅ **Aprovado** |
| **CPU p50 / p95** | `9,52 / 15,98 ms` | — | **`9,69 / 14,04 ms`** | `9,89 / 15,53 ms` | ✅ **Melhorado** |
| **Wall p95 com fila vazia** | `12,47 ms` | `≤ 13,72 ms` | **`12,39 ms` (`0/45` > 16,67 ms)** | `13,68 ms` (`0/42` > 16,67 ms) | ✅ **Aprovado** |
| **Memória própria** | `5,44 MiB` | `≤ 6,00 MiB` | **`5,44 MiB`** (`+0,00 MiB`) | `5,44 MiB` | ✅ **Aprovado** |
| **Alocações GC / frame estável** | — | `0 B` | **`0 B`** (verificado em teste) | `0 B` | ✅ **Aprovado** |
| **Estabilização inicial** | `315` q (`4,47 s`, fila `0`) | fila `0` | **`319` q (`4,55 s`, fila `0`)** | `321` q (`4,91 s`, fila `0`) | ✅ **Aprovado** |
| **Fronteiras visíveis entre chunks** | Perceptíveis | Eliminadas | **Eliminadas** | Presentes | ✅ **Aprovado** |

Relatórios completos por trecho e CSVs:
- [Smooth ON (`devbuild-smooth-on`)](devbuild-smooth-on/course-summary.md) (`196/200` amostras GPU válidas, `0` quadros com `0` folhas)
- [Smooth OFF (`devbuild-smooth-off`)](devbuild-smooth-off/course-summary.md) (`185/200` amostras GPU válidas, `0` quadros com `0` folhas)

---

## 3. Evidências visuais (câmera elevada, heatmap por raiz e 3 modos de câmera)

### 3.1 Diagnóstico: LOD discreto por chunk (`LodBand`) vs. Transição contínua por raiz (`LodTransitionHeatmap`)

![Heatmap de transição por raiz vs faixas discretas por chunk](smooth-lod-heatmap-elevated.png)

- **Esquerda (`LodBand`):** fronteiras retangulares nítidas dos chunks de `32 × 32 m`.
- **Direita (`LodTransitionHeatmap`):** arcos radiais orgânicos com dispersão individual por raiz (azul-petróleo = região estável; amarelo → magenta = janela de transição ativa), eliminando completamente as fronteiras retangulares.

### 3.2 Aparência final em câmera elevada: `Smooth OFF` (esquerda) vs. `Smooth ON` (direita)

![Comparação visual elevada Smooth OFF vs Smooth ON](smooth-lod-vs-discrete-elevated.png)

### 3.3 Três enquadramentos com `Smooth LOD` ativo (câmera baixa, intermediária e elevada)

![Três enquadramentos de câmera com Smooth LOD](smooth-lod-camera-modes.png)

---

## 4. Testes automatizados (CI 100% verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados | XML |
|---|---:|---:|---:|---:|---|
| Edit Mode | 79 | **79** | 0 | 0 | [editmode-results.xml](editmode-results.xml) |
| Play Mode | 15 | **15** | 0 | 0 | [playmode-results.xml](playmode-results.xml) |
| **Total** | **94** | **94** | **0** | **0** | **100% aprovado** |

Novos testes adicionados nesta sprint:
- `Sprint07_1_SmoothLod_PerRootDensityFade_Geomorphing_WidthCompensation_AndConservativeSelection` (Edit Mode — valida janelas, seleção conservadora, cobertura 100%, redução estocástica determinística, geomorphing monotônico, compensação de largura e `0 B` de alocação GC).
- `Sprint07_1_PlayMode_SmoothLod_Compact16B_GpuSync_AndTransitionHeatmap` (Play Mode — valida compatibilidade com `Compact16Bytes`, sincronização GPU e renderização do modo diagnóstico `LodTransitionHeatmap`).
