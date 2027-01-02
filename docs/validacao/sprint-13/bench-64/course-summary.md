# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2543,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `7,15 / 8,70 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `7,01 / 8,30 ms` (`179/200` amostras válidas)
- Frame Wall p50 / p95: `7,02 / 11,69 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`64` | max_active_tiles=`240/256` | trail_dispatches=`62/200` | trail_recovery_frames=`0` | GC_frame_avg=`8847 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 7,21 / 8,01 | 36 | 6,65 / 7,94 | 6,98 / 11,26 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 7,17 / 9,11 | 36 | 6,97 / 9,07 | 7,14 / 12,07 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 7,44 / 8,28 | 39 | 7,22 / 8,15 | 7,23 / 10,96 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 7,21 / 8,24 | 39 | 7,21 / 8,24 | 7,39 / 8,42 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,69 / 8,28 | 29 | 0,85 / 8,04 | 2,55 / 5,69 | 181.862 | 0 | 52 / 89 |
