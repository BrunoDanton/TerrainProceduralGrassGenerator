# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `185` quadros (`2493,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,33 / 8,03 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,16 / 6,05 ms` (`185/200` válidas; rejeitadas=`15` [no_sample=`0`, non_finite=`0`, non_positive=`15`, above_max=`0`])
- Frame Wall p50 / p95: `5,18 / 9,95 ms`
- Folhas desenhadas p50: `591.614` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.263.144` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 91`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`9120 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`52` -> fila_final=`0` | quadros=`54/600` | tempo=`190,9 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,39 / 8,17 | 37 | 5,18 / 5,66 | 5,20 / 10,02 | 608.078 | 0 | 0 / 56 |
| Retreat | 40 | 40 | 5,75 / 9,56 | 39 | 5,52 / 6,44 | 5,66 / 11,33 | 701.629 | 0 | 34 / 56 |
| ChunkBorderCrossing | 40 | 40 | 5,19 / 7,58 | 37 | 5,12 / 6,29 | 5,17 / 7,91 | 576.559 | 0 | 41 / 78 |
| Turn360 | 40 | 40 | 5,21 / 6,76 | 39 | 5,18 / 6,03 | 5,22 / 6,83 | 573.716 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 3,58 / 5,95 | 33 | 0,89 / 5,66 | 3,23 / 6,05 | 181.862 | 0 | 52 / 91 |
