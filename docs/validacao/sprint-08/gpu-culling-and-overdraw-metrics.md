# Evidências Auditadas de Overdraw Real, Paridade CPU/GPU e Escalabilidade — Sprint 08.1

- Cena: `CampoMultibioma.unity` (`256 × 256 m`, `Direct3D 12`, `NVIDIA GeForce RTX 5060`, painel `640 × 360`).
- **Garantia metodológica:** a fila de `Graphics.RenderMeshIndirect` do Editor é drenada antes de cada captura, assegurando **exatamente 1 submissão** por imagem.

## 1. Overdraw real por pixel em hardware GPU (1 submissão exata, `Blend One One`, `ZWrite Off`, `ZTest LEqual` em `ARGBFloat`)

| Regime | Modo de Profundidade | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. | Pixels > 4× | Pixels > 8× |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | Potencial (sem terreno) | `110.437` | `792,08×` | `615×` | `1845×` | `16931×` | `99,6%` | `99,5%` |
| `Both9Bands` (Smooth ON) | Potencial (sem terreno) | `104.095` | **`36,31×`** | **`35×`** | **`83×`** | **`267×`** | **`97,6%`** | **`97,6%`** |
| `ReferenceNoLod` | **Com depth do terreno** | `110.437` | `796,06×` | `618×` | `1854×` | `17014×` | `99,8%` | `99,6%` |
| **`Both9Bands` (Smooth ON)** | **Com depth do terreno** | `104.095` | **`39,23×`** | **`37×`** | **`89×`** | **`281×`** | **`97,7%`** | **`97,6%`** |

- **Redução real medida (potencial):** **`-95,4%`** (`792,08× → 36,31×`).
- **Redução real medida (com depth do terreno):** **`-95,1%`** (`796,06× → 39,23×`).

## 2. Paridade CPU vs. GPU Compute Culling (conjunto congelado, 1 submissão, 6 indicadores)

| Cenário | `MissingVisiblePixels` | `ExtraVisiblePixels` | `ColorDifference` | `MissingVisibleChunks` | `InstanceCountMismatch` | `Active / Slots` GPU | DC CPU / GPU |
|---|---:|---:|---:|---:|---:|---:|---:|
| Câmera parada (campo aberto) | `1,939%` | `0,000%` | `6,215%` | `0` | `+12510` | `76 / 1242` | `23 / 36` |
| Câmera rápida (deslocamento) | `2,285%` | `0,178%` | `2,043%` | `0` | `+10828` | `67 / 1260` | `25 / 72` |
| Câmera elevada (y + 28 m) | `30,585%` | `2,439%` | `3,894%` | `0` | `+32508` | `104 / 1350` | `22 / 36` |
| Atrás de relevo (paredão) | `31,069%` | `0,211%` | `3,098%` | `0` | `+24235` | `115 / 1359` | `25 / 36` |

## 3. Benchmark de escalabilidade: CPU Culling vs. GPU Compute Culling (256 / 1.024 / 4.096 chunks)

| Chunks residentes | Tempo CPU Culling (ms/quadro) | Tempo GPU Compute Dispatch + Submit (ms/quadro) | Comandos ativos / Slots GPU | Vencedor CPU-side |
|---:|---:|---:|---:|---|
| `256` | `0,077 ms` | `0,019 ms` | `56 / 2.304` | **GPU Compute** |
| `1.024` | `0,142 ms` | `0,020 ms` | `56 / 9.216` | **GPU Compute** |
| `4.096` | `0,311 ms` | `0,033 ms` | `56 / 36.864` | **GPU Compute** |
