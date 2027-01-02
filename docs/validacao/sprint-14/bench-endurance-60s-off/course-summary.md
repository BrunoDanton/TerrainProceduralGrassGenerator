# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`3448,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `6244` quadros
- CPU FrameTiming p50 / p95: `10,47 / 14,12 ms` (`6244/6244` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `10,36 / 14,00 ms` (`5963/6244` válidas; rejeitadas=`281` [no_sample=`0`, non_finite=`0`, non_positive=`281`, above_max=`0`])
- Frame Wall p50 / p95: `10,39 / 16,53 ms`
- Folhas desenhadas p50: `585.875` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.106.193` | Draw Calls p50: `27` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 97`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/6244` | GC_frame_avg=`8310 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`6` -> fila_final=`0` | quadros=`98/1200` | tempo=`1171,4 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 1280 | 1280 | 9,97 / 12,90 | 1235 | 9,62 / 12,66 | 10,06 / 17,13 | 591.123 | 0 | 0 / 97 |
| Retreat | 1244 | 1244 | 11,16 / 14,08 | 1237 | 11,20 / 14,09 | 11,37 / 17,00 | 676.816 | 0 | 4 / 95 |
| ChunkBorderCrossing | 1240 | 1240 | 11,62 / 14,54 | 1236 | 11,24 / 14,29 | 11,20 / 16,30 | 575.089 | 0 | 39 / 90 |
| Turn360 | 1240 | 1240 | 11,15 / 14,69 | 1221 | 11,24 / 14,58 | 11,55 / 16,73 | 552.982 | 0 | 10 / 60 |
| Teleport | 1240 | 1240 | 3,30 / 13,28 | 1034 | 2,09 / 12,37 | 3,14 / 7,89 | 181.862 | 0 | 48 / 91 |
