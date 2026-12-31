# Protocolo de 1 Volta de Aquecimento + 5 Voltas Medidas — Sprint 10

- **Cena:** `CampoMultibioma.unity` (`Both9Bands`, `Streaming Assíncrono Jobs + Burst = True`, `Orçamento = 256 MiB`, `Limite CPU = 2,0 ms/quadro`, `Upload = 4,0 MiB/quadro`).
- **Percurso fechado determinístico:** `(48, 48) → (192, 48) → (192, 192) → (48, 192) → (48, 48)` (`96` passos de deslocamento + drenagem completa da fila em `(48, 48)` ao final de cada volta).

## Resultados por Volta

| Volta | Tipo | Fila máx. | Passos p/ drenar | Chunks residentes | Subcélulas | Memória própria (MiB) | Blocos GPU | Jobs Burst | Obsoletos descartados | Latência ponta a ponta P50 / P95 (ms) | Build CPU P95 (ms) |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `0` | Aquecimento | `63` | `34` | `56` | `0` | **`8,94`** | `2` | `98` | `0` | **`14,91 / 20,80`** | `12,74` |
| `1` | Medida #1 | `53` | `27` | `56` | `0` | **`8,94`** | `2` | `93` | `0` | **`11,81 / 20,38`** | `12,26` |
| `2` | Medida #2 | `48` | `24` | `56` | `0` | **`8,94`** | `2` | `84` | `0` | **`13,46 / 19,58`** | `11,38` |
| `3` | Medida #3 | `51` | `34` | `56` | `0` | **`8,94`** | `2` | `94` | `0` | **`14,61 / 20,48`** | `11,43` |
| `4` | Medida #4 | `50` | `30` | `56` | `0` | **`8,96`** | `2` | `89` | `0` | **`13,75 / 19,52`** | `11,81` |
| `5` | Medida #5 | `52` | `25` | `56` | `0` | **`8,96`** | `2` | `88` | `0` | **`13,80 / 20,27`** | `12,11` |

## Estabilidade de Memória e Latência por Volta

```text
Volta          Memória própria (MiB)               Latência ponta a ponta P95 (ms)
0 (Warmup)    ██████████████████        8,94 MiB   ▓▓▓▓▓▓▓▓▓▓                20,80 ms  (fila máx: 63)
1 (Medida)    ██████████████████        8,94 MiB   ▓▓▓▓▓▓▓▓▓▓                20,38 ms  (fila máx: 53)
2 (Medida)    ██████████████████        8,94 MiB   ▓▓▓▓▓▓▓▓▓▓                19,58 ms  (fila máx: 48)
3 (Medida)    ██████████████████        8,94 MiB   ▓▓▓▓▓▓▓▓▓▓                20,48 ms  (fila máx: 51)
4 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓                19,52 ms  (fila máx: 50)
5 (Medida)    ██████████████████        8,96 MiB   ▓▓▓▓▓▓▓▓▓▓                20,27 ms  (fila máx: 52)
```
