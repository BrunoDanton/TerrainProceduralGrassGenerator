# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `182` quadros (`2392,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,57 / 7,70 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,40 / 7,47 ms` (`180/200` amostras válidas)
- Frame Wall p50 / p95: `6,43 / 10,75 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`32` | max_active_tiles=`95/256` | trail_dispatches=`60/200` | trail_recovery_frames=`0` | GC_frame_avg=`9094 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,76 / 7,62 | 37 | 6,23 / 7,39 | 6,51 / 10,75 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 6,62 / 8,28 | 39 | 6,52 / 7,54 | 6,71 / 11,21 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 6,70 / 7,56 | 38 | 6,52 / 7,47 | 6,54 / 10,73 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,51 / 7,70 | 39 | 6,51 / 7,68 | 6,59 / 7,96 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,85 / 7,34 | 27 | 0,91 / 5,42 | 2,39 / 6,26 | 181.862 | 0 | 52 / 89 |
