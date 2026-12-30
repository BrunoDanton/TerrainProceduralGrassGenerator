# Comparativo Visual, Triângulos, Draw Calls e Overdraw Estimado — Sprint 07

- Cena: `CampoMultibioma.unity` (`256 × 256 m`, 4 espécies, alcance `205 m`, densidade inicial `100%` perto da câmera).
- Câmera panorâmica fixa em `(70, 11.5, 54)` olhando para `(162, 15, 140)` (`640 × 360` por painel).
- **Nota metodológica:** triângulos desenhados, folhas, draw calls e memória são **medidos diretamente** do `GrassIndirectRenderer`; o índice de overdraw é **estimado** como razão proporcional `(triângulos desenhados / pixels vegetados)` normalizada em relação ao regime de referência (`1,00×`). Os tempos reais de GPU/CPU são medidos separadamente em Development Build Full HD (`1920 × 1080`) via `FrameTimingManager`.

| Regime LOD | Faixas | Tufos / Folhas desenhadas | Triângulos desenhados | Redução de triângulos | Draw Calls | Memória própria (MiB) | Diferença média de cor vs. Referência | Overdraw relativo (estimado) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | 1 | `233.852` / `1.463.914` | `8.478.138` | **Referência** | 8 | 9,37 | 0,00% | `1,00×` |
| `GeometryOnly` | 9 | `233.852` / `1.463.914` | `2.352.201` | **-72,3%** | 31 | 9,44 | 0,94% | `0,28×` |
| `DensityOnly` | 9 | `95.028` / `552.021` | `3.435.267` | **-59,5%** | 25 | 5,37 | 0,35% | `0,41×` |
| `Both7Bands` | 7 | `115.610` / `677.531` | `1.963.705` | **-76,8%** | 22 | 5,41 | 0,89% | `0,23×` |
| `Both9Bands` | 9 | `95.028` / `552.021` | `1.773.565` | **-79,1%** | 25 | 5,44 | 1,01% | `0,21×` |
