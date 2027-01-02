# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `182` quadros (`2437,9 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,57 / 7,89 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,33 / 7,61 ms` (`182/200` amostras válidas)
- Frame Wall p50 / p95: `6,34 / 10,82 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`16` | max_active_tiles=`96/256` | trail_dispatches=`60/200` | trail_recovery_frames=`0` | GC_frame_avg=`8956 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,91 / 7,64 | 36 | 6,00 / 6,99 | 6,45 / 11,00 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 6,75 / 8,16 | 37 | 6,61 / 7,81 | 6,80 / 11,62 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 6,47 / 7,97 | 40 | 6,33 / 7,52 | 6,31 / 9,98 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,57 / 7,55 | 39 | 6,53 / 7,42 | 6,62 / 7,69 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,87 / 7,23 | 30 | 0,88 / 7,20 | 2,62 / 5,76 | 181.862 | 0 | 52 / 89 |
