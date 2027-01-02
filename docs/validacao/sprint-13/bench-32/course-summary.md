# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2523,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `7,21 / 8,84 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `7,03 / 8,57 ms` (`181/200` amostras válidas)
- Frame Wall p50 / p95: `7,00 / 11,20 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`32` | max_active_tiles=`224/256` | trail_dispatches=`62/200` | trail_recovery_frames=`0` | GC_frame_avg=`8957 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 7,21 / 8,02 | 37 | 6,49 / 8,01 | 6,87 / 10,73 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 7,32 / 9,14 | 36 | 6,99 / 9,09 | 7,17 / 12,25 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 7,35 / 8,84 | 39 | 7,24 / 8,38 | 7,21 / 10,93 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 7,35 / 8,64 | 39 | 7,33 / 8,57 | 7,45 / 9,53 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,78 / 8,10 | 30 | 0,83 / 8,01 | 2,52 / 6,87 | 181.862 | 0 | 51 / 89 |
