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

Todos os regimes foram medidos na **mesma cena** (`CampoMultibioma.unity`, `256 × 256 m`, 4 espécies com perfis distintos de curvatura/torção/rigidez), com **alcance idêntico (`205 m`)**, **densidade inicial idêntica (`100%` próximo à câmera)** e **mesmo percurso automatizado** ([GrassValidationCourse.cs](../../../Assets/Scripts/GrassValidationCourse.cs) com 5 trechos: `Approach`, `Retreat`, `ChunkBorderCrossing`, `Turn360`, `Teleport`).

### Drenagem inicial uniforme (`fila = 0` em todos os regimes)

O `GrassValidationCourse` foi instrumentado para aguardar a **drenagem efetiva da fila (`pending == 0`, teto `2.400` quadros)** antes dos `20` quadros de aquecimento e `200` quadros medidos, registrando separadamente o tempo e os quadros gastos na estabilização inicial:

| Regime (`-lodRegime`) | Faixas | Estabilização inicial (quadros) | Tempo de estabilização | Fila no 1º quadro medido |
|---|---:|---:|---:|---:|
| `ReferenceNoLod` | 1 | `517` | `13.579,5 ms` (`13,58 s`) | **`0`** |
| `GeometryOnly` | 9 | `513` | `8.443,1 ms` (`8,44 s`) | **`0`** |
| `DensityOnly` | 9 | `316` | `5.480,5 ms` (`5,48 s`) | **`0`** |
| `Both7Bands` | 7 | `380` | `5.560,6 ms` (`5,56 s`) | **`0`** |
| **`Both9Bands`** | **9** | **`315`** | **`4.469,0 ms` (`4,47 s`, 3,04× mais rápido)** | **`0`** |

### Nota metodológica (métricas medidas vs. estimadas)

- **Medidas diretamente em hardware (Development Build `1920 × 1080`):** `GPU FrameTiming p50/p95` e `CPU FrameTiming p50/p95` via `FrameTimingManager` (descartando amostras indisponíveis, sem `ReadPixels`), `Frame Wall p50/p95`, `Draw Calls p50` (`GrassIndirectRenderer.LastDrawCallCount`), `Folhas desenhadas p50`, `Triângulos desenhados p50`, `Pico de memória própria (MiB)` e `Tempo de estabilização inicial (ms)`.
- **Estimada / analítica:** `Overdraw relativo (estimado)` na vista panorâmica controlada ([lod-visual-and-overdraw-metrics.md](lod-visual-and-overdraw-metrics.md)), calculado como razão proporcional `(triângulos desenhados / pixels vegetados)` normalizada em relação à referência (`1,00×`). Essa métrica é auxiliar e não mede diretamente quantas vezes cada pixel foi rasterizado em hardware; uma captura dedicada com ferramenta/contador de overdraw na GPU está reservada para a **Sprint 08 (`#12`)**.

---

## 3. Tabela Antes / Depois — Development Build Full HD (`1920 × 1080`, D3D12, RTX 5060, fila inicial = 0)

| Regime LOD | GPU p50 / p95 (ms) | Δ GPU p50 / p95 | CPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Triângulos p50 | Δ Triângulos | Draw Calls p50 | Folhas p50 | Quadros 0 folhas | Pico próprio (MiB) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | `21,58 / 32,44` | **Ref.** | `22,30 / 33,14` | `21,55 / 32,20` | `6.766.116` | **Ref.** | `7` | `1.184.190` | `0` | `9,36` |
| `GeometryOnly` | `12,51 / 16,80` | **-42,0% / -48,2%** | `12,59 / 16,83` | `12,51 / 16,85` | `2.515.006` | **-62,8%** | `28` | `1.184.190` | `0` | `9,43` |
| `DensityOnly` | `12,48 / 17,02` | **-42,2% / -47,5%** | `12,93 / 18,35` | `12,38 / 24,16` | `3.282.300` | **-51,5%** | `21` | `516.473` | `0` | `5,37` |
| `Both7Bands` | `9,90 / 12,93` | **-54,1% / -60,1%** | `10,30 / 15,27` | `9,96 / 19,43` | `2.142.075` | **-68,3%** | `20` | `657.276` | `0` | `5,41` |
| **`Both9Bands`** | **`9,21 / 12,59`** | **-57,3% / -61,2%** | **`9,52 / 15,98`** | **`9,03 / 19,03`** | **`1.954.379`** | **-71,1%** | **`21`** | **`516.473`** | **`0`** | **`5,44`** |

Relatórios completos por trecho e amostras brutas (`.csv`):
- [ReferenceNoLod](devbuild-regimes/ReferenceNoLod/course-summary.md) (`200/200` amostras GPU válidas)
- [GeometryOnly](devbuild-regimes/GeometryOnly/course-summary.md) (`200/200` amostras GPU válidas)
- [DensityOnly](devbuild-regimes/DensityOnly/course-summary.md) (`199/200` amostras GPU válidas)
- [Both7Bands](devbuild-regimes/Both7Bands/course-summary.md) (`182/200` amostras GPU válidas)
- [Both9Bands](devbuild-regimes/Both9Bands/course-summary.md) (`184/200` amostras GPU válidas)

### 3.1 Diagnóstico do orçamento de 60 FPS (`16,67 ms`) — Causa raiz dos picos de `Frame Wall p95`

Separando os `200` quadros medidos em cada CSV entre quadros **estacionários (`pending == 0`)** e quadros **com streaming ativo (`pending > 0`)**:

| Regime LOD | Quadros `> 16,67 ms` (total) | Estacionário (`fila = 0`): `> 16,67 ms` / `Wall p95` | Streaming ativo (`fila > 0`): `> 16,67 ms` / `Wall p95` |
|---|---:|---:|---:|
| `ReferenceNoLod` | `138 / 200` | `138 / 200` (`32,20 ms`) | `0 / 0` (`—`) |
| `GeometryOnly` | `12 / 200` | `12 / 200` (`16,85 ms`) | `0 / 0` (`—`) |
| `DensityOnly` | `31 / 200` | `7 / 46` (`17,34 ms`) | `24 / 154` (`30,31 ms`) |
| `Both7Bands` | `13 / 200` | **`0 / 44` (`13,65 ms`)** | `13 / 156` (`29,94 ms`) |
| **`Both9Bands`** | **`14 / 200`** | **`0 / 46` (`12,47 ms`)** | **`14 / 154` (`23,82 ms`)** |

**Conclusão diagnóstica:**
- Em renderização estacionária (`fila = 0`), **`Both9Bands` cumpre 60 FPS em `100%` dos quadros (`0 / 46` acima de `16,67 ms`)**, com **`Wall p95 = 12,47 ms`** (folga de `4,20 ms`) e `GPU p95 = 12,59 ms`.
- **100% dos `14` quadros acima de `16,67 ms`** (`Approach`: 3, `Retreat`: 4, `ChunkBorderCrossing`: 4, `Turn360`: 2, `Teleport`: 1) ocorrem exclusivamente quando a residência adaptativa promove chunks de densidade na CPU de forma síncrona durante o movimento da câmera — confirmando que a eliminação desses picos depende diretamente da paralelização com **Jobs + Burst (Sprint 09)** e do **streaming assíncrono (Sprint 10)**.

### 3.2 Vista panorâmica controlada e overdraw estimado ([lod-visual-and-overdraw-metrics.md](lod-visual-and-overdraw-metrics.md))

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
  1. **Maior ganho real em GPU e CPU:** `-57,3%` em GPU p50 (`21,58 → 9,21 ms`, **2,34× mais rápido**), `-61,2%` em GPU p95 (`32,44 → 12,59 ms`) e `-57,3%` em CPU p50 (`22,30 → 9,52 ms`).
  2. **Maior redução geométrica e de estabilização:** `-71,1%` de triângulos no percurso (`-79,1%` na panorâmica), `0,21×` de overdraw estimado e **3,04× menos tempo de carga inicial** (`13,58 s → 4,47 s`).
  3. **Memória reduzida em `-41,9%`:** `9,36 → 5,44 MiB` graças à residência adaptativa por faixa.
  4. **Orçamento de 60 FPS com folga em estado estacionário:** `0 / 46` quadros acima de `16,67 ms` (`Wall p95 = 12,47 ms` com `fila = 0`), com os picos em movimento isolados ao streaming síncrono (alvo das Sprints 09–10).
  5. **Qualidade visual preservada:** `1,01%` de diferença média de cor, zero lacunas visíveis e degraus de densidade mais graduais do que `Both7Bands`, por apenas `+1` draw call na mediana (`20 → 21`).
  6. **Alternativa mantida:** `ContinuousField7Bands` (`Both7Bands`) permanece disponível como preset intermediário leve.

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
