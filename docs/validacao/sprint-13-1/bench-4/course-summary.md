# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `181` quadros (`3622,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,53 / 7,66 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,40 / 6,46 ms` (`185/200` amostras válidas)
- Frame Wall p50 / p95: `5,39 / 9,82 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`4` | max_compute=`4` | max_active_tiles=`36/256` | trail_dispatches=`53/200` | trail_recovery_frames=`0` | GC_frame_avg=`9008 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,73 / 7,32 | 37 | 5,07 / 5,87 | 5,70 / 9,49 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 5,63 / 8,69 | 38 | 5,52 / 6,72 | 5,67 / 11,13 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 5,53 / 8,06 | 38 | 5,45 / 6,49 | 5,41 / 10,75 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 5,30 / 6,45 | 40 | 5,34 / 6,32 | 5,43 / 6,53 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,33 / 6,30 | 32 | 0,86 / 6,21 | 2,32 / 6,05 | 181.862 | 0 | 51 / 89 |
