# Resumo do Percurso de Validação
- Cena: `SampleScene` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `0` quadros (`0,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `2,44 / 3,06 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `2,14 / 2,81 ms` (`174/200` válidas; rejeitadas=`26` [no_sample=`0`, non_finite=`0`, non_positive=`26`, above_max=`0`])
- Frame Wall p50 / p95: `2,43 / 2,99 ms`
- Folhas desenhadas p50: `295.090` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.475.450` | Draw Calls p50: `6` | Pico próprio: `4100,12 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`10791 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`0` -> fila_final=`0` | quadros=`1/300` | tempo=`6,7 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 2,62 / 3,29 | 34 | 2,15 / 3,01 | 2,58 / 3,18 | 295.090 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 2,44 / 2,80 | 37 | 2,14 / 2,73 | 2,51 / 2,91 | 295.090 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 2,67 / 3,03 | 36 | 2,61 / 3,01 | 2,63 / 2,99 | 441.145 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 2,35 / 2,76 | 37 | 2,28 / 2,75 | 2,46 / 2,80 | 392.000 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 2,06 / 2,86 | 30 | 0,95 / 2,79 | 2,05 / 2,77 | 97.965 | 0 | 0 / 0 |
