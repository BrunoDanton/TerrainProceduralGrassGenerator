# Evidências Definitivas de Overdraw Isolado, Identidade CPU/GPU e Escalabilidade — Sprint 08.1

- Cena: `CampoMultibioma.unity` (`256 × 256 m`, `Direct3D 12`, `NVIDIA GeForce RTX 5060`, painel `640 × 360`).
- **Isolamento estrito:** o streaming é drenado via `StreamingManager.UpdateStreaming()` sem enfileirar `RenderMeshIndirect`, e cada captura executa **exatamente 1 passe** via `CommandBuffer` explícito (`Graphics.ExecuteCommandBuffer`).

## 1. Overdraw real por pixel em hardware GPU (CommandBuffer isolado · 1 submissão exata)

| Regime | Modo de Profundidade | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. | Pixels > 4× | Pixels > 8× |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | Potencial (sem terreno) | `95.014` | `4,58×` | `3×` | `12×` | `59×` | `37,0%` | `12,1%` |
| `Both9Bands` (Smooth ON) | Potencial (sem terreno) | `84.931` | **`3,64×`** | **`3×`** | **`9×`** | **`29×`** | **`28,4%`** | **`6,1%`** |
| `ReferenceNoLod` | **Com depth do terreno** | `95.014` | `4,58×` | `3×` | `12×` | `59×` | `37,0%` | `12,1%` |
| **`Both9Bands` (Smooth ON)** | **Com depth do terreno** | `84.931` | **`3,64×`** | **`3×`** | **`9×`** | **`29×`** | **`28,4%`** | **`6,1%`** |

- **Redução real medida (potencial, 1 submissão):** **`-20,4%`** (`4,58× → 3,64×`).
- **Redução real medida (com depth do terreno, 1 submissão):** **`-20,4%`** (`4,58× → 3,64×`).

## 2. Paridade exata por identidade CPU vs. GPU Compute Culling (conjunto congelado, `_CommandStartOffset` corrigido)

| Cenário | `MissingVisiblePixels` | `ExtraVisiblePixels` | `ColorDifference` | `MissingByIdentity` | `ExtraByIdentity` | `LodBandMismatch` | `InstanceDelta` | `Active / Slots` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Câmera parada (campo aberto) | `0,000%` | `0,000%` | `0,000%` | `0` | `0` | `0` | `0` | `69 / 1242` |
| Câmera rápida (deslocamento) | `0,000%` | `0,000%` | `0,000%` | `0` | `0` | `0` | `0` | `57 / 1260` |
| Câmera elevada (y + 28 m) | `0,000%` | `0,000%` | `0,000%` | `0` | `0` | `0` | `0` | `87 / 1242` |
| Atrás de relevo (paredão) | `0,000%` | `0,000%` | `0,000%` | `0` | `0` | `0` | `0` | `99 / 1269` |

## 3. Benchmark de escalabilidade: CPU Culling vs. GPU Compute Culling (256 / 1.024 / 4.096 chunks)

| Chunks residentes | Alcance (visibilidade) | CPU Culling (ms/q) | GPU Dispatch + Submit (ms/q) | Comandos ativos / Slots | Ganho CPU-side |
|---:|---:|---:|---:|---:|---|
| `256` | 250 m (fixa) | `0,083 ms` | `0,018 ms` | `60 / 2.304` | **4,61×** |
| `1.024` | 250 m (fixa) | `0,129 ms` | `0,022 ms` | `58 / 9.216` | **5,97×** |
| `4.096` | 250 m (fixa) | `0,299 ms` | `0,026 ms` | `60 / 36.864` | **11,63×** |
| `256` | 250 m (crescente) | `0,081 ms` | `0,039 ms` | `60 / 2.304` | **2,09×** |
| `1.024` | 500 m (crescente) | `0,301 ms` | `0,020 ms` | `198 / 9.216` | **15,27×** |
| `4.096` | 1.000 m (crescente) | `1,007 ms` | `0,036 ms` | `716 / 36.864` | **28,04×** |
