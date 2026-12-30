# Benchmark Controlado Síncrono vs. Jobs + Burst — Sprint 09

- **Cena:** `CampoMultibioma.unity` (`256 × 256 m`, `4` espécies com habitats compilados, `ProgressiveV2`, `WorldMeters`, seed `42`).
- **Protocolo:** buffers gerenciados pré-dimensionados (`220.000` slots), aquecimento completo em `256 × 256 m`, **`20` execuções independentes** por região em ordem alternada, validação estrita de `out bool usedBurst` (sem fallback silencioso) e medições individuais exportadas em [`sync-vs-parallel-raw.csv`](./sync-vs-parallel-raw.csv).
- **Tolerância de posição documentada antes do teste:** `5,0 mm` (`0,0050 m`).
- **Memória residente do snapshot (`TerrainNativeSnapshot`):** `0,57 MiB` (extração inicial `120,51 ms`); atualização regional `16 × 16 m` (`HeightSculpt`, `4` chunk(s)) em **`1,828 ms`** (`0` realocações).

## Comparação Síncrono vs. Paralelo (`20` execuções · P50 / P95)

| Região (chunks `32×32 m`) | Amostras | Burst válidas | Síncrono P50 / P95 (ms) | Burst P50 / P95 (ms) | Speedup (P50) | GC Alloc Síncrono (B) | GC Alloc Burst (B) | Native Temp (KiB) | Divergências | Erro máx. (mm) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `64 × 64 m` (`4` chunks) | `13.150` | `20/20` | `25,05 / 26,52` | **`4,01 / 4,56`** | **`6,25×`** | `0` | **`0`** | `2304` | **`0`** | **`0,0005`** |
| `128 × 128 m` (`16` chunks) | `49.835` | `20/20` | `96,88 / 98,81` | **`15,36 / 16,01`** | **`6,31×`** | `0` | **`0`** | `9216` | **`0`** | **`0,0010`** |
| `256 × 256 m` (`64` chunks) | `166.272` | `20/20` | `345,85 / 352,05` | **`53,02 / 54,14`** | **`6,52×`** | `0` | **`0`** | `36864` | **`0`** | **`0,0038`** |

## Latência de Amostragem + Cópia de 1 Chunk (`32 × 32 m`, `20` execuções)

> Nota metodológica: mede exclusivamente amostragem + ordenação + cópia para a thread principal; a latência ponta a ponta (solicitação → fila → upload GPU → primeira renderização) será medida na **Sprint 10**.

- **Síncrono (P50 / P95):** `4,872 / 5,071 ms`
- **Jobs + Burst paralelo (P50 / P95, `20/20` válidas):** **`0,757 / 0,869 ms`** (**`6,43×`** mais rápido no P50)
