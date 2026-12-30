# Evidências de Overdraw Real na GPU, Culling Compute e Oclusão — Sprint 08

- Cena: `CampoMultibioma.unity` (`256 × 256 m`, `Direct3D 12`, `NVIDIA GeForce RTX 5060`, painel `640 × 360`).

## 1. Overdraw real por pixel em hardware GPU (`Blend One One`, `ZWrite Off`, `ZTest LEqual` em `ARGBFloat`)

| Regime | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. camadas | Pixels > 4× | Pixels > 8× |
|---|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` (1 faixa) | `110.270` | `827,43×` | `639×` | `1917×` | `17595×` | `100,0%` | `100,0%` |
| **`Both9Bands` (Smooth ON)** | `99.913` | **`39,48×`** | **`39×`** | **`91×`** | **`195×`** | **`100,0%`** | **`100,0%`** |

- **Redução real medida em hardware de overdraw médio:** **`-95,2%`** (`827,43× → 39,48×`).

## 2. Paridade visual CPU Culling vs. GPU Compute Culling e Oclusão por relevo

| Cenário | Draw Calls CPU | Draw Calls GPU | Pixels visíveis perdidos (GPU vs CPU) | Pixels perdidos c/ Oclusão por relevo |
|---|---:|---:|---:|---:|
| Câmera parada (campo aberto) | `23` | `36` | `14,322%` | `14,322%` |
| Câmera rápida (deslocamento) | `25` | `72` | `11,370%` | `11,370%` |
| Câmera elevada (y + 28 m) | `22` | `36` | `9,152%` | `9,152%` |
| Atrás de relevo (paredão) | `25` | `36` | `0,000%` | `0,000%` |
