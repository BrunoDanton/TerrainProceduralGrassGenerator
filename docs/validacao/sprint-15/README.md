# Relatório de Validação — Sprint 15 · Forma e Maturidade das Folhas (`#24`)

**Ambiente de medição:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, NVIDIA GeForce RTX 5060, `1920 × 1080` (Development Build `Builds/DevBuild/TerrainGrassFullHD.exe`), cena `CampoMultibioma.unity`, mesma câmera, luz, seed, densidade e segmentação (`0` triângulos adicionais por folha e `0 B` adicionais por instância GPU).

---

## 1. Implementação Técnica

| Recurso | Implementação | Arquivos principais |
|---|---|---|
| **Maturidade determinística em 4 estágios** | `EvaluateGrassMaturityStage` / `GrassMaturityEvaluator`: derivada exclusivamente de `(seed, clumpRandom01, bladeRandom01)` usando a CDF normalizada por espécie (`Young`, `Adult`, `Mature`, `Dry` em `_GrassSpeciesMaturityParams[16]`). 100% invariante a recarga, troca de LOD e regeneração regional | [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs), [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl), [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader) |
| **Relação maturidade ↔ geometria/física/óptica** | Modula altura (`0,72× → 1,16×`), largura (`0,82× → 1,10× → 0,78×`), curvatura (`0,55× → 1,55×`), peso da ponta (tombamento cúbico `t³`, `0,35× → 1,65×`), rigidez (`+0,22 → -0,25`), cor, translucência (`1,22× → 0,35×`), rugosidade (`-0,08 → +0,28`) e anisotropia (`1,12× → 0,30×`) | [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl), [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader) |
| **Dobra transversal em V, nervura central e perfil longitudinal** | Sem adicionar triângulos: deslocamento em V `sin(h * π) * |across|` (estritamente `0` na raiz `h = 0` e na ponta `h = 1`), nervura central por normais no fragment shader (`ApplyGrassMidribAndVFoldNormal`, atenuada com `farMask` para evitar aliasing distante) e perfil longitudinal de largura ancorado na raiz (`1,0` em `h = 0`, leve alargamento em `h ~ 0,35`, afinamento suave até a ponta) | [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader), [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl) |
| **Controles ao vivo no Inspector** | `_enableMaturityAndBladeShape`, `_bladeVFoldStrength`, `_bladeMidribNormalStrength`, `_bladeWidthProfileStrength`, `_bladeTipWeightStrength`, `_maturityColorStrength` + proporções por espécie (`Young/Adult/Mature/Dry`) registrados em `CoveredSerializedFields` | [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs), [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) |

### Proporções de maturidade configuradas em `CampoMultibioma.unity`

| Espécie | Jovem | Adulta | Madura | Seca |
|---|---:|---:|---:|---:|
| **Prado Largo** | `25%` | `48%` | `20%` | `7%` |
| **Capim Alto** | `15%` | `35%` | `35%` | `15%` |
| **Encosta Seca** | `5%` | `20%` | `30%` | `45%` |
| **Relva Alpina** | `35%` | `45%` | `15%` | `5%` |

---

## 2. Comparativos Visuais A/B (Esquerda: `OFF` pré-Sprint 15 · Direita: `ON` Sprint 15)

Capturados em processos limpos com vento desligado, mesma câmera, luz, seed, densidade e segmentação (`0` triângulos extras):

### 2.1 Close-up de forma botânica (`54,22%` pixels alterados)

![Close-up dobra em V, nervura e peso da ponta](comparison-closeup-shape.png)

A dobra transversal em V e a nervura central por normais produzem sombreamento distinto entre as duas faces de cada folha; o peso da ponta faz folhas maduras e secas vergarem naturalmente mantendo as raízes fixas.

### 2.2 Mistura orgânica de maturidade (`53,91%` pixels alterados)

![Mistura jovem/adulta/madura/seca](comparison-maturity-mix.png)

Folhas jovens curtas e vibrantes, adultas nominais, maduras mais altas com pontas aquecidas e folhas secas foscas coexistem de forma orgânica no mesmo prado.

### 2.3 Transição de LOD e silhueta panorâmica (`37,95%` pixels alterados)

![Silhueta e transições de LOD](comparison-lod-silhouette.png)

Atenuação progressiva da nervura e da variação cromática por `farMask` preserva a continuidade visual até o horizonte sem cintilação subpixel.

---

## 3. Benchmarks Full HD `1920 × 1080` (RTX 5060, D3D12) — Comparação com Baseline Sprint 14

### 3.1 Benchmark estacionário A/B (carga geométrica 100% idêntica — `0` diffs nos 200 quadros, fila `0 / 0`)

| Métrica | `Maturity & Shape = OFF` ([CSV](bench-static-off/course-frames.csv)) | `Maturity & Shape = ON` ([CSV](bench-static-on/course-frames.csv)) | Diferença |
|---|---:|---:|---:|
| **Folhas desenhadas** *(medido)* | `790.896` | `790.896` | `0` (idêntico) |
| **Triângulos estimados** *(estimado)* | `2.665.769` | `2.665.769` | `0` (idêntico) |
| **Draw Calls** *(medido)* | `30` | `30` | `0` |
| **Memória própria** *(medido)* | `4,99 MiB` | **`4,99 MiB`** | **`+0,00 MiB`** |
| **GPU FrameTiming p50 / p95** *(medido)* | `5,61 / 5,86 ms` | **`5,72 / 5,95 ms`** | **`+0,11 / +0,09 ms`** (`+1,9% / +1,5%`) |
| **CPU FrameTiming p50 / p95** *(medido)* | `5,63 / 5,91 ms` | `5,73 / 6,03 ms` | `+0,10 / +0,12 ms` |
| **Frame Wall p50 / p95** *(medido)* | `5,56 / 5,99 ms` | `5,66 / 6,05 ms` | `+0,10 / +0,06 ms` |

### 3.2 Resistência dinâmica de `60 s` (`11.353` quadros, Sprint 14 + Sprint 15 ativas)

| Indicador | Resultado Sprint 15 ([CSV](bench-endurance-60s/course-frames.csv)) | Baseline Sprint 14 |
|---|---:|---:|
| **Quadros analisados** | `11.353` (`60,0 s`) | `6.289` |
| **CPU p50 / p95** *(medido)* | **`5,41 / 8,85 ms`** | `10,52 / 14,44 ms` |
| **GPU p50 / p95 (`max`)** *(medido)* | **`5,17 / 6,23 ms`** (`6,88 ms`, `1` outlier rejeitado) | `10,45 / 14,33 ms` |
| **Frame Wall p50 / p95 / p99** *(medido)* | **`5,27 / 10,41 / 11,98 ms`** | `10,28 / 16,70 / 19,07 ms` |
| **Pior quadro** *(medido)* | **`14,53 ms`** | `22,86 ms` |
| **Quadros > `16,67 ms`** *(medido)* | **`0 / 11.353` (`0,000%`)** | `321 / 6.289` (`5,10%`) |
| **Memória própria** *(medido)* | **`9,00 MiB`** (2 blocos) | `9,00 MiB` |
| **Quadros com 0 folhas** *(medido)* | **`0 / 11.353`** | `0` |
| **Drenagem estacionária pós-percurso** | **`24 → 0` em `24` quadros (`125,2 ms`, `SIM`)** | `73 → 0` em `79` f (`433,1 ms`) |

> **Custo incremental puro:** **`+0,11 ms` GPU p50 / `+0,09 ms` GPU p95** no teste estacionário com `790.896` folhas idênticas, **`0` triângulos extras**, **`0 B` por instância GPU** e **`0 / 11.353` violações de 60 FPS** em 60 segundos dinâmicos.

---

## 4. Testes Automatizados (`153/153` aprovados)

- **Edit Mode (`125/125`):**
  - `Sprint15_MaturityDistribution_DeterministicFromSeedAndRoot_RespectsConfiguredProportions`
  - `Sprint15_MaturityProfilesAndBladeShape_FixedRoot_VFoldAndLongitudinalWidth`
  - `Sprint15_ControllerSync_MaturityAndBladeShape_InvarianceAcrossReloadAndLod` (invariância por chave `(SourceCellX, SourceCellZ, SourceAttemptIndex)` entre LOD 100% e LOD 50%)
- **Play Mode (`28/28`):**
  - `Sprint15_PlayMode_GpuMaturityAndVFold_ModifiesSilhouetteAndPreservesReloadIdentity` (alteração visual na GPU `OFF` vs `ON` + **`0` pixels alterados** após recarga completa com a mesma seed).
