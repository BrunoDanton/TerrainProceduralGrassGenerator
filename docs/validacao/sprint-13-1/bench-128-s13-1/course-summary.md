# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `182` quadros (`2428,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,63 / 7,81 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,38 / 7,60 ms` (`183/200` amostras válidas)
- Frame Wall p50 / p95: `6,36 / 10,81 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_active_tiles=`233/256` | trail_dispatches=`59/200` | trail_recovery_frames=`0` | GC_frame_avg=`8928 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,80 / 7,76 | 37 | 6,40 / 7,54 | 6,68 / 11,06 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 6,85 / 7,81 | 36 | 6,65 / 7,71 | 6,77 / 10,64 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 6,78 / 7,90 | 39 | 6,60 / 7,11 | 6,60 / 10,98 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,43 / 7,75 | 39 | 6,43 / 7,64 | 6,59 / 8,04 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,97 / 7,17 | 32 | 0,86 / 7,08 | 2,52 / 6,66 | 181.862 | 0 | 52 / 89 |
