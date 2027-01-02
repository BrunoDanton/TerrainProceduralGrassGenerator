# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2727,5 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,03 / 7,98 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,83 / 5,68 ms` (`178/200` válidas; rejeitadas=`22` [no_sample=`0`, non_finite=`0`, non_positive=`22`, above_max=`0`])
- Frame Wall p50 / p95: `4,83 / 9,26 ms`
- Folhas desenhadas p50: `591.614` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.263.144` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 91`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`8955 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`52` -> fila_final=`0` | quadros=`54/600` | tempo=`178,7 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,11 / 8,52 | 36 | 4,58 / 5,40 | 4,97 / 9,82 | 608.078 | 0 | 0 / 56 |
| Retreat | 40 | 40 | 5,29 / 9,14 | 38 | 5,10 / 6,20 | 5,28 / 10,64 | 701.629 | 0 | 33 / 56 |
| ChunkBorderCrossing | 40 | 40 | 4,89 / 7,98 | 36 | 4,84 / 5,83 | 4,80 / 9,14 | 576.530 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 4,98 / 6,06 | 39 | 4,94 / 5,68 | 5,06 / 6,30 | 573.716 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 3,08 / 5,80 | 29 | 0,92 / 5,21 | 3,08 / 5,97 | 181.862 | 0 | 52 / 91 |
