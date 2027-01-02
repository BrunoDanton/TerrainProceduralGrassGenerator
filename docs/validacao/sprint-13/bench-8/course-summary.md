# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2361,2 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,20 / 7,69 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,02 / 7,30 ms` (`180/200` amostras válidas)
- Frame Wall p50 / p95: `6,11 / 10,43 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`8` | max_compute=`8` | max_active_tiles=`192/256` | trail_dispatches=`60/200` | trail_recovery_frames=`0` | GC_frame_avg=`8956 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,41 / 7,33 | 35 | 5,58 / 6,98 | 6,31 / 10,43 | 612.090 | 0 | 0 / 54 |
| Retreat | 40 | 40 | 6,12 / 7,96 | 37 | 6,04 / 7,60 | 6,14 / 11,11 | 705.145 | 0 | 33 / 54 |
| ChunkBorderCrossing | 40 | 40 | 6,30 / 7,32 | 38 | 6,16 / 7,07 | 6,15 / 10,38 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,21 / 7,52 | 40 | 6,19 / 7,26 | 6,27 / 7,48 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,76 / 7,21 | 30 | 0,86 / 6,93 | 2,54 / 6,83 | 181.862 | 0 | 51 / 89 |
