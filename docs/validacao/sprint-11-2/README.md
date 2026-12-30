# Validação — Sprint 11.2: Otimização da Flexão Física e Validação Geométrica

> **Objetivo:** Eliminar a regressão de desempenho observada na Sprint 11.1 (`GPU p50: 10,34 ms → < 6 ms`, `Frame Wall p95: 18,36 ms → < 16,67 ms`), tornar o custo de GPU estritamente proporcional aos chunks afetados por colisão, refinar a matemática geométrica em encostas/folhas curvadas/normais e comprovar escalabilidade controlada para `0, 1, 4, 8 e 16` interatores simultâneos.

---

## 1. Otimizações e Refinamentos Implementados

### 1.1. Variante de shader com custo zero (`_GRASS_INTERACTION_ON`) + máscara espacial de 16 bits por chunk
- **Causa raiz da regressão da Sprint 11.1:** mesmo com `0` interatores, o bloco de interação física (arco circular, `exp`, `pow`, 2× `sincos`, 3× Rodrigues) permanecia compilado no mesmo vertex shader para todos os vértices do campo, elevando a pressão de registradores VGPR e derrubando a ocupação da GPU.
- **Solução (`GrassIndirectURP.shader` + `GrassIndirectRenderer.cs` + `GrassInteractionManager.cs`):**
  - Adicionada variante `#pragma multi_compile_local _ _GRASS_INTERACTION_ON` nos 3 passes (`ForwardLit`, `DepthOnly`, `DepthNormals`).
  - `GrassIndirectRenderer` mantém dois materiais sincronizados (`_indirectMaterial` com keyword desligada e `_indirectMaterialInteraction` com keyword ligada) e calcula por chunk visível a máscara de 16 bits `ComputeChunkInteractorMask(h.WorldBounds, ...)` (0 GC/frame).
  - Buckets com `mask == 0` executam a variante leve (**0 VGPRs/ALU extras**); apenas os buckets com `mask != 0` usam `_GRASS_INTERACTION_ON` e avaliam somente os bits ativos de `_ChunkInteractorMask`.

### 1.2. Refinamentos geométricos (`GrassIndirectURP.shader` + `GrassInteractionManager.cs`)
- **Base local em terrenos inclinados (`basisU`):** substitui a vertical mundial `(0, 1, 0)` pela normal local do terreno alinhada à folha (`basisU`), projetando a direção de flexão no plano tangente da encosta.
- **Coerência exata tangente–normal com 1 único `sincos`:** unificado `localPhi == arcAngle` (a derivada exata do arco circular de comprimento constante tem ângulo tangente $\theta t$), removendo um `sincos` e um `pow` extras por vértice.
- **Conservação de comprimento em folhas naturalmente curvadas:** `arcAngle` usa a projeção axial real `clamp(axialProj / bladeLenWS, 0, 1)` (eliminando o alongamento de `+6,4%` detectado pelo novo teste no `Capim Alto` com curvatura `0,45`).

---

## 2. Benchmark Controlado Full HD (`1920 × 1080`, `CampoMultibioma`, `Both9Bands`, `SmoothLod ON`, RTX 5060, D3D12)

### Comparação evolutiva (0 interatores)
| Métrica | Sprint 08.1 | Sprint 11 | Sprint 11.1 | **Sprint 11.2 (`N=0`)** | Variação vs 11.1 |
|---|---:|---:|---:|---:|---:|
| GPU p50 | 3,67 ms | 4,68 ms | 10,34 ms | **`4,48 ms`** | **-56,7%** |
| GPU p95 | 4,61 ms | 5,47 ms | 13,74 ms | **`5,41 ms`** | **-60,6%** |
| CPU p50 | — | 4,87 ms | 10,57 ms | **`4,84 ms`** | **-54,2%** |
| Frame Wall p50 | 4,16 ms | 4,79 ms | 10,35 ms | **`4,82 ms`** | **-53,4%** |
| Frame Wall p95 | 13,67 ms | 13,85 ms | 18,36 ms | **`14,29 ms`** | **-22,2%** |
| Memória própria | 5,44 MiB | 5,44 MiB | 5,44 MiB | **`5,44 MiB`** | `0 B` |

### Escalabilidade por quantidade de interatores simultâneos
| Interatores | GPU p50 | GPU p95 | CPU p50 | Frame Wall p50 | Frame Wall p95 | Folhas p50 | Draw Calls p50 | Memória | Relatório bruto |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| **0** | **`4,48 ms`** | `5,41 ms` | `4,84 ms` | `4,82 ms` | **`14,29 ms`** | 565.494 | 21 | 5,44 MiB | [`interactors-0`](benchmarks/interactors-0/course-summary.md) |
| **1** | **`4,62 ms`** | `5,74 ms` | `4,93 ms` | `4,83 ms` | **`13,41 ms`** | 569.067 | 18 | 5,44 MiB | [`interactors-1`](benchmarks/interactors-1/course-summary.md) |
| **4** | **`4,81 ms`** | `5,97 ms` | `5,03 ms` | `4,90 ms` | **`14,14 ms`** | 569.067 | 18 | 5,44 MiB | [`interactors-4`](benchmarks/interactors-4/course-summary.md) |
| **8** | **`5,15 ms`** | `6,28 ms` | `5,37 ms` | `5,23 ms` | **`14,45 ms`** | 578.458 | 19 | 5,44 MiB | [`interactors-8`](benchmarks/interactors-8/course-summary.md) |
| **16** | **`5,94 ms`** | `7,36 ms` | `6,05 ms` | `5,98 ms` | **`16,24 ms`** | 569.067 | 18 | 5,44 MiB | [`interactors-16`](benchmarks/interactors-16/course-summary.md) |

- **Custo de 1 interator vs 0:** `+0,14 ms` (`+3,1%` na GPU).
- **Todas as configurações (`0` a `16` interatores)** cumprem **`GPU p50 < 6,0 ms`** e **`Frame Wall p95 < 16,67 ms`** (orçamento de 60 FPS).

---

## 3. Benchmark Controlado com Câmera Congelada (`CPU Culling` vs `GPU Compute Culling` × `0–16` Interatores)

Para isolar diferenças sub-milissegundo com **vegetação residente e visível rigorosamente idêntica em todas as 10 execuções** (`759.685` folhas / `2.468.041` triângulos inclusive em `N=0`, `fila = 0/0`, `100/100` amostras válidas de GPU, câmera fixa em `1920 × 1080`), o CSV registra `active_interactors`, `affected_chunks` (`N/A` no GPU Culling), `affected_slices`, `interaction_buckets`, `interaction_veg_pct` e `avg_interactors_per_bucket`:

| Interatores | CPU Culling GPU p50 / p95 | GPU Compute Culling GPU p50 / p95 | Vantagem CPU Culling (p50) | `vegPct` (`CPU` vs `GPU`) | `chunks` / `slices` (`CPU`) | `chunks` / `slices` (`GPU`) |
|---:|---:|---:|---:|---:|---:|---:|
| **0** | `5,26 / 5,76 ms` | `5,21 / 5,63 ms` | `-0,9%` (empate) | `0,00%` vs `0,00%` | `0` / `0` | `N/A` / `0` |
| **1** | **`5,15 / 5,81 ms`** | `5,63 / 6,13 ms` | **`-0,48 ms` (-8,5%)** | **`25,93%`** vs `100,00%` | `4` / `12` | `N/A` / `100` |
| **4** | **`5,28 / 5,92 ms`** | `5,95 / 6,60 ms` | **`-0,67 ms` (-11,3%)** | **`25,93%`** vs `100,00%` | `4` / `12` | `N/A` / `100` |
| **8** | **`5,60 / 6,17 ms`** | `6,58 / 7,18 ms` | **`-0,98 ms` (-14,9%)** | **`25,93%`** vs `100,00%` | `4` / `12` | `N/A` / `100` |
| **16** | **`6,32 / 6,94 ms`** | `8,09 / 8,75 ms` | **`-1,77 ms` (-21,9%)** | **`25,93%`** vs `100,00%` | `4` / `12` | `N/A` / `100` |

- Dados brutos completos: [`frozen-matrix/`](./frozen-matrix/).
- **Achado quantitativo:** mantendo exatamente `759.685` folhas em todas as 10 execuções, a máscara espacial de 16 bits no caminho CPU limita `_GRASS_INTERACTION_ON` a **`25,93%` das instâncias** (`4` chunks / `12` slices / `3` buckets), mantendo o overhead de `16` interatores simultâneos em apenas **`+1,06 ms`** (`6,32 ms` GPU p50, `6,94 ms` p95), contra `+2,88 ms` (`8,09 ms` p50) no GPU Compute Culling (`100%` das `100` slices). A máscara espacial por chunk no `GrassGpuCulling.compute` fica registrada para a **Sprint 13**.

---

## 4. Validação Visual Próxima à Esfera Jogável e Matriz `4 × 3` com Força Constante

- **Matriz controlada `4 × 3` (`Raio` × `Força constante`):** [`radius-strength-matrix-4x3.png`](./radius-strength-matrix-4x3.png)
  - Linhas (topo → base): raios `0,5 m`, `2,0 m`, `6,0 m`, `12,0 m`.
  - Colunas (esquerda → direita): força constante `1`, `3`, `5`.
  - Isola estritamente o efeito do raio (mesma força em cada coluna) e da força (mesmo raio em cada linha), confirmando zero estiramento elástico ou folhas triangulares em todas as 12 células (incluindo `12 m × Força 5`).
- Captura próxima `2 m vs 12 m`: [`closeup-playable-sphere-2m-vs-12m.png`](./closeup-playable-sphere-2m-vs-12m.png).

---

## 5. Testes Automatizados (CI 100% Verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados |
|---|---:|---:|---:|---:|
| EditMode (com GPU) | 87 | **87** | 0 | 0 |
| PlayMode | 19 | **19** | 0 | 0 |
| **Total** | **106** | **106** | **0** | **0** |

Novos testes e regressões cobertas na Sprint 11.2:
- `Sprint11_2_CurvedSlopeSpeciesCompressionAndSpatialChunkMask` (`EditMode`): valida máscara espacial de 16 bits por chunk (`0`, bit 0, bit 1), **reset por quadro de `LastInteractionAffectedChunkCount` (sem acumulação entre quadros)**, todas as 4 espécies (`Relva Alpina`, `Encosta Seca`, `Prado Largo`, `Capim Alto`) com curvatura natural, compressão `0` e máxima (`0,5`), terreno plano e encosta de `30°`.
