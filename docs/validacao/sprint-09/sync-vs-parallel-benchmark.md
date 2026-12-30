# Benchmark Controlado Síncrono vs. Jobs + Burst — Sprint 09

- **Cena:** `CampoMultibioma.unity` (`256 × 256 m`, `4` espécies com habitats compilados, `ProgressiveV2`, `WorldMeters`, seed `42`).
- **Protocolo:** aquecimento prévio do Burst + **`5` execuções independentes** por área (mediana registrada).
- **Tolerância de posição documentada antes do teste:** `5,0 mm` (`0,0050 m`).
- **Snapshot nativo (`TerrainNativeSnapshot`):** extração inicial em `121,91 ms` (`0,57 MiB`); atualização regional `16 × 16 m` (`HeightSculpt`, `4` chunk(s)) em **`1,690 ms`** (`0` realocações).

## Comparação Síncrono vs. Paralelo (Mediana de 5 execuções)

| Região (chunks 32×32 m) | Amostras | Síncrono (ms) | Burst Paralelo (ms) | Speedup | GC Síncrono (KiB) | GC Paralelo (KiB) | Divergências (célula/espécie) | Erro máx. posição (mm) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `64 × 64 m` (`4` chunks) | `13.150` | `31,33` | **`17,00`** | **`1,84×`** | `7040,0` | `1324,0` | **`0`** | **`0,0000`** |
| `128 × 128 m` (`16` chunks) | `49.835` | `98,67` | **`14,97`** | **`6,59×`** | `0,0` | `0,0` | **`0`** | **`0,0010`** |
| `256 × 256 m` (`64` chunks) | `166.272` | `349,07` | **`53,54`** | **`6,52×`** | `0,0` | `0,0` | **`0`** | **`0,0038`** |

## Latência até 1 Chunk (`32 × 32 m`) Ficar Pronto para Visibilidade

- **Síncrono (mediana de 5):** `4,926 ms`
- **Jobs + Burst paralelo (mediana de 5):** **`0,770 ms`** (`6,39×` mais rápido)
