# Protocolo de 1 Volta de Aquecimento + 5 Voltas Medidas — Sprint 10

- **Cena:** `CampoMultibioma.unity` (`Both9Bands`, `Streaming Assíncrono Jobs + Burst = True`, `Orçamento = 256 MiB`, `Limite CPU = 2,0 ms/quadro`, `Upload = 4,0 MiB/quadro`).
- **Percurso fechado determinístico:** `(48, 48) → (192, 48) → (192, 192) → (48, 192) → (48, 48)` (`96` passos de deslocamento + drenagem completa da fila em `(48, 48)` ao final de cada volta).

## Resultados por Volta

| Volta | Tipo | Fila máx. | Passos p/ drenar | Chunks residentes | Subcélulas | Memória própria (MiB) | Blocos GPU | Jobs Burst | Obsoletos descartados | Latência ponta a ponta P50 / P95 (ms) | Build CPU P95 (ms) |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `0` | Aquecimento | `64` | `69` | `56` | `0` | **`4,95`** | `1` | `79` | `0` | **`287,28 / 440,12`** | `6,63` |
| `1` | Medida #1 | `55` | `25` | `56` | `0` | **`8,96`** | `2` | `47` | `0` | **`96,97 / 173,75`** | `6,40` |
| `2` | Medida #2 | `55` | `32` | `56` | `0` | **`8,96`** | `2` | `56` | `0` | **`122,15 / 406,83`** | `5,81` |
| `3` | Medida #3 | `55` | `52` | `56` | `0` | **`8,96`** | `2` | `93` | `0` | **`159,11 / 646,72`** | `4,33` |
| `4` | Medida #4 | `54` | `50` | `56` | `0` | **`8,96`** | `2` | `95` | `0` | **`101,71 / 222,93`** | `4,04` |
| `5` | Medida #5 | `53` | `51` | `56` | `0` | **`8,96`** | `2` | `95` | `0` | **`110,22 / 233,06`** | `4,15` |

## Estabilidade de Memória e Latência por Volta

```text
Volta          Memória própria (MiB)               Latência ponta a ponta P95 (ms)
0 (Warmup)    ██████████                4,95 MiB   ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ 440,12 ms  (fila máx: 64)
1 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ 173,75 ms  (fila máx: 55)
2 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ 406,83 ms  (fila máx: 55)
3 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ 646,72 ms  (fila máx: 55)
4 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ 222,93 ms  (fila máx: 54)
5 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ 233,06 ms  (fila máx: 53)
```
