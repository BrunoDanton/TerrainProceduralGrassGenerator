# Resumo do Percurso de Validação
- Cena: `SampleScene` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `56` quadros (`2796,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `3,36 / 6,16 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `1,36 / 1,79 ms` (`159/200` válidas; rejeitadas=`41` [no_sample=`0`, non_finite=`0`, non_positive=`41`, above_max=`0`])
- Frame Wall p50 / p95: `3,31 / 6,25 ms`
- Folhas desenhadas p50: `87.130` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `379.605` | Draw Calls p50: `5` | Pico próprio: `4,65 MiB` | Fila mín./máx.: `0 / 68`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`9764 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`49` -> fila_final=`0` | quadros=`61/600` | tempo=`193,7 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 3,51 / 6,81 | 35 | 1,29 / 1,84 | 3,47 / 6,83 | 78.270 | 0 | 0 / 6 |
| Retreat | 40 | 40 | 3,45 / 4,85 | 32 | 1,32 / 1,67 | 3,42 / 4,72 | 87.130 | 0 | 0 / 4 |
| ChunkBorderCrossing | 40 | 40 | 3,34 / 4,38 | 28 | 1,38 / 1,85 | 3,26 / 4,46 | 93.855 | 0 | 0 / 8 |
| Turn360 | 40 | 40 | 2,92 / 3,56 | 33 | 1,36 / 1,79 | 2,90 / 3,53 | 89.805 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 3,61 / 6,59 | 31 | 1,38 / 1,79 | 3,88 / 6,45 | 80.500 | 0 | 49 / 68 |
