# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2480,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,46 / 7,71 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,22 / 6,43 ms` (`187/200` amostras válidas)
- Frame Wall p50 / p95: `5,36 / 10,10 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`1` | max_compute=`1` | max_active_tiles=`144/256` | trail_dispatches=`55/200` | trail_recovery_frames=`0` | GC_frame_avg=`8953 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,65 / 8,16 | 36 | 4,84 / 6,11 | 5,67 / 10,33 | 612.090 | 0 | 0 / 54 |
| Retreat | 40 | 40 | 5,43 / 9,47 | 38 | 5,20 / 6,69 | 5,35 / 10,82 | 705.145 | 0 | 33 / 54 |
| ChunkBorderCrossing | 40 | 40 | 5,59 / 7,03 | 40 | 5,41 / 6,33 | 5,43 / 9,30 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 5,61 / 6,84 | 40 | 5,56 / 6,55 | 5,50 / 7,01 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,97 / 6,62 | 33 | 0,85 / 6,31 | 2,66 / 6,36 | 181.862 | 0 | 52 / 89 |
