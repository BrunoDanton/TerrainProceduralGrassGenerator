# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`3506,5 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `6289` quadros
- CPU FrameTiming p50 / p95: `10,52 / 14,44 ms` (`6289/6289` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `10,45 / 14,33 ms` (`5952/6289` válidas; rejeitadas=`337` [no_sample=`0`, non_finite=`0`, non_positive=`337`, above_max=`0`])
- Frame Wall p50 / p95: `10,28 / 16,69 ms`
- Folhas desenhadas p50: `585.875` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.108.736` | Draw Calls p50: `27` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 93`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/6289` | GC_frame_avg=`8372 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`73` -> fila_final=`0` | quadros=`79/1200` | tempo=`433,1 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 1280 | 1280 | 10,07 / 13,18 | 1236 | 9,67 / 13,06 | 9,90 / 17,00 | 591.827 | 0 | 0 / 55 |
| Retreat | 1280 | 1280 | 11,63 / 15,14 | 1268 | 11,64 / 15,23 | 11,75 / 17,83 | 676.816 | 0 | 4 / 93 |
| ChunkBorderCrossing | 1249 | 1249 | 11,62 / 14,92 | 1240 | 11,25 / 14,38 | 11,12 / 16,18 | 575.186 | 0 | 43 / 90 |
| Turn360 | 1240 | 1240 | 10,84 / 15,02 | 1210 | 10,93 / 14,76 | 11,26 / 16,60 | 552.732 | 0 | 12 / 61 |
| Teleport | 1240 | 1240 | 3,23 / 12,80 | 998 | 2,00 / 11,78 | 3,08 / 7,80 | 181.862 | 0 | 48 / 91 |
