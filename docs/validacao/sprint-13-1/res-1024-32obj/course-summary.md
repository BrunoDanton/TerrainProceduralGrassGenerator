# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `183` quadros (`2407,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,59 / 7,71 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,43 / 7,50 ms` (`182/200` amostras válidas)
- Frame Wall p50 / p95: `6,46 / 10,64 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`32` | max_active_tiles=`95/256` | trail_dispatches=`59/200` | trail_recovery_frames=`0` | GC_frame_avg=`8956 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,83 / 7,54 | 36 | 6,20 / 7,44 | 6,46 / 10,64 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 6,66 / 8,70 | 36 | 6,54 / 7,54 | 6,75 / 11,70 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 6,69 / 7,60 | 40 | 6,52 / 7,45 | 6,51 / 10,82 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,54 / 7,80 | 39 | 6,57 / 7,60 | 6,68 / 7,92 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,60 / 7,27 | 31 | 0,93 / 7,17 | 2,25 / 6,47 | 181.862 | 0 | 51 / 89 |
