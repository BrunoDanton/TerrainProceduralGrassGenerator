# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `183` quadros (`2433,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,91 / 7,40 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,67 / 5,62 ms` (`178/200` amostras válidas)
- Frame Wall p50 / p95: `4,77 / 9,11 ms`
- Folhas desenhadas p50: `591.614` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.263.144` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | trail_recovery_frames=`0` | GC_frame_avg=`9010 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,08 / 7,45 | 35 | 4,45 / 5,23 | 4,83 / 9,47 | 608.078 | 0 | 0 / 56 |
| Retreat | 40 | 40 | 5,09 / 7,76 | 37 | 4,96 / 5,81 | 5,07 / 10,38 | 701.629 | 0 | 33 / 56 |
| ChunkBorderCrossing | 40 | 40 | 4,91 / 6,99 | 39 | 4,70 / 5,96 | 4,79 / 9,11 | 576.530 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 4,71 / 5,69 | 40 | 4,68 / 5,46 | 4,85 / 5,72 | 573.716 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,71 / 5,79 | 27 | 0,84 / 4,50 | 2,50 / 5,78 | 181.862 | 0 | 52 / 89 |
