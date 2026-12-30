# Relatório de Validação — Sprint 07 (#11) · Avaliar LOD geométrico e de densidade

- **Módulo:** 4 · Otimização da renderização (Épico [#10](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/10))
- **Issue:** [#11 — Sprint 07 · Avaliar LOD geométrico e de densidade](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/11)
- **Data:** 29–30/12/2026 | **Base:** `d84154d` | **Unity:** `6000.3.9f1` | **URP:** `17.3.0` | **API:** `Direct3D 12`
- **Hardware:** `AMD Ryzen 7 5700X` | `NVIDIA GeForce RTX 5060` | **Resolução do benchmark:** `1920 × 1080` (Development Build `TerrainGrassFullHD.exe`)

---

## 1. Ajustes de polimento da demonstração interativa (pré-Sprint 07)

Antes da rodada de benchmarks, foram concluídos os três refinamentos levantados na revisão anterior:

1. **Estado de colisão em 3 níveis no HUD ([GrassRuntimeControls.cs](../../../Assets/Scripts/Demo/GrassRuntimeControls.cs), [GrassDemoHUD.cs](../../../Assets/Scripts/Demo/GrassDemoHUD.cs)):**
   - `InteractionStatus.Active` (🟢 **Ativa** — esfera ativa e interagindo);
   - `InteractionStatus.ArmedWaitingTarget` (🟡 **Habilitada — aguardando bola** — modo inspetor sem alvo);
   - `InteractionStatus.Disabled` (⚪ **Desativada**).
2. **Cache de controladores sem buscas por arraste ([GrassRuntimeControls.cs](../../../Assets/Scripts/Demo/GrassRuntimeControls.cs)):** `RefreshControllerCache()` atualiza `_cachedControllers` apenas na inicialização e troca de cena, eliminando `FindObjectsByType` durante o arraste dos sliders de vento e colisão.
3. **Consistência de `_InteractionRadius == 0` entre quadros ([GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs)):** quando a interação está desabilitada ou sem alvo, tanto `Update()` quanto `UpdateInteractionSystem()` mantêm `_InteractionRadius = 0` e a posição sentinela consistentemente em todos os quadros subsequentes.

---

## 2. Protocolo controlado de benchmark LOD (4 regimes + 7 vs. 9 faixas)

Todos os regimes foram medidos na **mesma cena** (`CampoMultibioma.unity`, `256 × 256 m`, 4 espécies com perfis distintos de curvatura/torção/rigidez), com **alcance idêntico (`205 m`)**, **densidade inicial idêntica (`100%` próximo à câmera)** e **mesmo percurso automatizado** (`GrassValidationCourse.cs` com 5 trechos: `Approach`, `Retreat`, `ChunkBorderCrossing`, `Turn360`, `Teleport`; `300` quadros de estabilização + `20` de aquecimento + `200` quadros medidos em Development Build Full HD `1920 × 1080`):

| Regime (`-lodRegime`) | Faixas | Redução geométrica | Redução de densidade |
|---|---:|---|---|
| `ReferenceNoLod` | 1 | Desligada (`LOD 0` + 100% folhas/tufo até `205 m`) | Desligada (`100%` até `205 m`) |
| `GeometryOnly` | 9 | Ligada (9 faixas de malha + folhas/tufo) | Desligada (`100%` até `205 m`) |
| `DensityOnly` | 9 | Desligada (`LOD 0` + 100% folhas/tufo) | Ligada (curva de 9 faixas `100% → 7%`) |
| `Both7Bands` | 7 | Ligada (`ContinuousField7Bands`) | Ligada (`100% → 10%`) |
| `Both9Bands` | 9 | Ligada (`LushField9Bands`) | Ligada (`100% → 7%`) |

### Nota metodológica (métricas medidas vs. estimadas)

- **Medidas diretamente em hardware (Development Build `1920 × 1080`):** `GPU FrameTiming p50/p95` e `CPU FrameTiming p50/p95` via `FrameTimingManager` (descartando amostras indisponíveis, sem `ReadPixels`), `Frame Wall p50/p95`, `Draw Calls p50` (`GrassIndirectRenderer.LastDrawCallCount`), `Folhas desenhadas p50`, `Triângulos desenhados p50` e `Pico de memória própria (MiB)`.
- **Estimada / analítica:** `Overdraw relativo (estimado)` na vista panorâmica controlada (`lod-visual-and-overdraw-metrics.md`), calculado como razão proporcional `(triângulos desenhados / pixels vegetados)` normalizada em relação à referência (`1,00×`), já que a ferramenta CLI em headless não expõe contador de hardware por pixel (`Early-Z / Overdraw`). A redução real de rasterização é corroborada pela queda medida de **-56,9% no tempo de GPU p50** na RTX 5060.

---

## 3. Tabela Antes / Depois — Development Build Full HD (`1920 × 1080`, D3D12, RTX 5060)

| Regime LOD | GPU p50 / p95 (ms) | Δ GPU p50 / p95 | CPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Triângulos p50 | Δ Triângulos | Draw Calls p50 | Folhas p50 | Quadros 0 folhas | Pico próprio (MiB) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | `20,86 / 31,05` | **Ref.** | `22,46 / 31,16` | `20,13 / 41,27` | `6.248.121` | **Ref.** | `6` | `1.097.688` | `0` | `9,36` |
| `GeometryOnly` | `12,02 / 15,81` | **-42,4% / -49,1%** | `12,81 / 27,07` | `12,12 / 34,82` | `2.475.041` | **-60,4%** | `27` | `1.075.776` | `0` | `9,43` |
| `DensityOnly` | `11,64 / 15,46` | **-44,2% / -50,2%** | `12,15 / 16,98` | `11,52 / 23,93` | `3.282.300` | **-47,5%** | `21` | `516.473` | `0` | `5,37` |
| `Both7Bands` | `9,53 / 12,18` | **-54,3% / -60,8%** | `10,09 / 18,65` | `9,79 / 22,84` | `2.133.370` | **-65,9%** | `20` | `646.932` | `0` | `5,41` |
| **`Both9Bands`** | **`8,99 / 11,79`** | **-56,9% / -62,0%** | **`9,63 / 14,09`** | **`9,16 / 19,70`** | **`1.955.347`** | **-68,7%** | **`21`** | **`516.473`** | **`0`** | **`5,44`** |

Relatórios completos por trecho e amostras brutas (`.csv`):
- [ReferenceNoLod](devbuild-regimes/ReferenceNoLod/course-summary.md) (`193/200` amostras GPU válidas)
- [GeometryOnly](devbuild-regimes/GeometryOnly/course-summary.md) (`190/200` amostras GPU válidas)
- [DensityOnly](devbuild-regimes/DensityOnly/course-summary.md) (`196/200` amostras GPU válidas)
- [Both7Bands](devbuild-regimes/Both7Bands/course-summary.md) (`184/200` amostras GPU válidas)
- [Both9Bands](devbuild-regimes/Both9Bands/course-summary.md) (`190/200` amostras GPU válidas)

### Vista panorâmica controlada e overdraw estimado ([lod-visual-and-overdraw-metrics.md](lod-visual-and-overdraw-metrics.md))

| Regime LOD | Faixas | Triângulos desenhados | Redução de triângulos | Draw Calls | Memória própria (MiB) | Diferença média de cor vs. Referência | Overdraw relativo (estimado) |
|---|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | 1 | `8.478.138` | **Ref.** | `8` | `9,37` | `0,00%` | `1,00×` |
| `GeometryOnly` | 9 | `2.352.201` | **-72,3%** | `31` | `9,44` | `0,94%` | `0,28×` |
| `DensityOnly` | 9 | `3.435.267` | **-59,5%** | `25` | `5,37` | `0,35%` | `0,41×` |
| `Both7Bands` | 7 | `1.963.705` | **-76,8%** | `22` | `5,41` | `0,89%` | `0,23×` |
| **`Both9Bands`** | **9** | **`1.773.565`** | **-79,1%** | **`25`** | **`5,44`** | **`1,01%`** | **`0,21×`** |

---

## 4. Capturas das transições e verificação visual

### 4.1 Comparação dos 4 regimes no mesmo enquadramento panorâmico

![Comparação visual dos 4 regimes LOD](lod-transitions-comparison.png)

- Superior esquerdo: `ReferenceNoLod` | Superior direito: `GeometryOnly`
- Inferior esquerdo: `DensityOnly` | Inferior direito: `Both9Bands`
- **Observação:** diferença média de cor de apenas `1,01%` entre `Both9Bands` e a referência completa (`8,48 M → 1,77 M` triângulos), **sem lacunas visíveis** nas transições entre faixas nem na junção com o `CoverageMap` distante.

### 4.2 Diagnóstico de faixas LOD: 7 faixas (`ContinuousField7Bands`) vs. 9 faixas (`LushField9Bands`)

![Comparação de faixas LOD 7 vs 9](lod-bands-7-vs-9.png)

- Esquerda: `Both7Bands` (7 faixas) | Direita: `Both9Bands` (9 faixas) em `DebugMode.LodBand`.
- **Observação:** transições concêntricas limpas, sem descontinuidades de chunk, com degraus intermediários mais suaves no preset de 9 faixas.

---

## 5. Subconjuntos determinísticos e justificativa do preset escolhido

- **Subconjuntos determinísticos verificados:** o teste `Sprint07_FourLodRegimes_DeterministicNestedSubsetsAndMonotonicTriangleReduction` confirma que, para qualquer fração de densidade $f_1 < f_2 \le 1$, o conjunto de instâncias retidas em $f_1$ é **estritamente um subconjunto** das instâncias de $f_2$ (mesmo prefixo ordenado deterministicamente), impedindo *popping* aleatório ao cruzar fronteiras de faixa.
- **Preset escolhido como padrão:** **`LushField9Bands` (`Both9Bands`)**:
  1. **Maior ganho real em GPU e CPU:** `-56,9%` em GPU p50 (`20,86 → 8,99 ms`, **2,32× mais rápido**), `-62,0%` em GPU p95 (`31,05 → 11,79 ms`) e `-57,1%` em CPU p50 (`22,46 → 9,63 ms`).
  2. **Maior redução geométrica e de overdraw estimado:** `-68,7%` de triângulos no percurso (`-79,1%` na panorâmica) e `0,21×` de overdraw relativo estimado.
  3. **Memória reduzida em `-41,9%`:** `9,36 → 5,44 MiB` graças à combinação com residência adaptativa por faixa.
  4. **Qualidade visual preservada:** `1,01%` de diferença média de cor, zero lacunas visíveis e degraus de densidade mais graduais do que `Both7Bands`, por apenas `+1` draw call na mediana (`20 → 21` draw calls indiretos).
  5. **Alternativa mantida:** `ContinuousField7Bands` (`Both7Bands`) permanece disponível como preset intermediário leve quando se deseja minimizar ainda mais a quantidade de comandos indiretos por espécie.

---

## 6. Testes automatizados (CI 100% verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados | XML |
|---|---:|---:|---:|---:|---|
| Edit Mode | 78 | **78** | 0 | 0 | [editmode-results.xml](editmode-results.xml) |
| Play Mode | 14 | **14** | 0 | 0 | [playmode-results.xml](playmode-results.xml) |
| **Total** | **92** | **92** | **0** | **0** | **100% aprovado** |

Novos testes adicionados nesta sprint:
- `Sprint07_DemoThreeStateInteractionStatusAndControllerCache` (Edit Mode)
- `Sprint07_FourLodRegimes_DeterministicNestedSubsetsAndMonotonicTriangleReduction` (Edit Mode)
- `Sprint07_PlayMode_InteractionDisabledKeepsZeroRadiusAcrossFrames_AndFourLodRegimesReduceTriangles` (Play Mode)
