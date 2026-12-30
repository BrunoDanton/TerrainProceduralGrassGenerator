# Benchmark Controlado Síncrono vs. Jobs + Burst — Sprint 09

- **Cena:** `CampoMultibioma.unity` (`256 × 256 m`, `4` espécies com habitats compilados, `ProgressiveV2`, `WorldMeters`, seed `42`).
- **Protocolo:** buffers gerenciados pré-dimensionados (`220.000` slots), aquecimento completo em `256 × 256 m`, **`20` execuções independentes** por região em ordem alternada, validação estrita de `out bool usedBurst` (execuções em fallback excluídas dos percentis), assinatura determinística validada em **todas as `20` execuções** e dados brutos em [`sync-vs-parallel-raw.csv`](./sync-vs-parallel-raw.csv).
- **Calibração do contador `GC.GetAllocatedBytesForCurrentThread()` (sonda de 64 KiB):** `Indisponível neste runtime Mono (0 B detectados — coluna reportada como N/A)`.
- **Tolerância de posição documentada antes do teste:** `5,0 mm` (`0,0050 m`).
- **Memória residente do snapshot (`TerrainNativeSnapshot`):** `0,57 MiB` (extração inicial `130,76 ms`); atualização regional `16 × 16 m` (`HeightSculpt`, `4` chunk(s)) em **`1,650 ms`** (`0` realocações).

## Comparação Síncrono vs. Paralelo (`20` execuções · P50 / P95)

| Região (chunks `32×32 m`) | Amostras | Burst válidas | Determinismo + Paridade | Síncrono P50 / P95 (ms) | Burst P50 / P95 (ms) | Speedup (P50) | GC Alloc Síncrono | GC Alloc Burst | Native Temp (KiB) | Divergências | Erro máx. (mm) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `64 × 64 m` (`4` chunks) | `13.150` | `20/20` | **`20/20`** | `25,16 / 27,67` | **`4,13 / 4,71`** | **`6,09×`** | `N/A` | **`N/A`** | `2304` | **`0`** | **`0,0005`** |
| `128 × 128 m` (`16` chunks) | `49.835` | `20/20` | **`20/20`** | `97,84 / 104,13` | **`15,01 / 18,00`** | **`6,52×`** | `N/A` | **`N/A`** | `9216` | **`0`** | **`0,0010`** |
| `256 × 256 m` (`64` chunks) | `166.272` | `20/20` | **`20/20`** | `350,00 / 370,61` | **`54,21 / 58,99`** | **`6,46×`** | `N/A` | **`N/A`** | `36864` | **`0`** | **`0,0038`** |

## Latência de Amostragem + Cópia de 1 Chunk (`32 × 32 m`, `20` execuções)

> Nota metodológica: mede exclusivamente amostragem + ordenação + cópia para a thread principal; a latência ponta a ponta (solicitação → fila → upload GPU → primeira renderização) será medida na **Sprint 10**.

- **Síncrono (P50 / P95):** `4,807 / 5,351 ms`
- **Jobs + Burst paralelo (P50 / P95, `20/20` válidas):** **`0,779 / 1,299 ms`** (**`6,17×`** mais rápido no P50)
