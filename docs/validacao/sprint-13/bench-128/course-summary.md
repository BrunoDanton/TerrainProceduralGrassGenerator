# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2552,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `7,23 / 8,93 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `7,08 / 8,61 ms` (`181/200` amostras válidas)
- Frame Wall p50 / p95: `7,07 / 11,54 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_active_tiles=`255/256` | trail_dispatches=`61/200` | trail_recovery_frames=`0` | GC_frame_avg=`8902 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 7,23 / 8,28 | 37 | 6,51 / 7,94 | 6,86 / 11,44 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 7,35 / 9,43 | 38 | 7,18 / 9,25 | 7,34 / 12,20 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 7,43 / 8,83 | 38 | 7,28 / 8,60 | 7,08 / 11,46 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 7,40 / 8,45 | 39 | 7,50 / 8,42 | 7,35 / 8,98 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,74 / 8,22 | 29 | 0,86 / 8,02 | 2,59 / 5,62 | 181.862 | 0 | 51 / 89 |
