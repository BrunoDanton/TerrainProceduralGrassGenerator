# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2439,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,52 / 7,62 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,34 / 7,40 ms` (`180/200` amostras válidas)
- Frame Wall p50 / p95: `6,41 / 10,61 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`32` | max_active_tiles=`97/256` | trail_dispatches=`61/200` | trail_recovery_frames=`0` | GC_frame_avg=`9039 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,60 / 7,65 | 36 | 5,95 / 7,23 | 6,44 / 10,59 | 612.309 | 0 | 0 / 53 |
| Retreat | 40 | 40 | 6,57 / 7,60 | 37 | 6,42 / 7,47 | 6,52 / 10,95 | 705.310 | 0 | 32 / 53 |
| ChunkBorderCrossing | 40 | 40 | 6,71 / 7,54 | 40 | 6,46 / 7,40 | 6,49 / 10,61 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,49 / 7,50 | 39 | 6,55 / 7,41 | 6,50 / 7,81 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,62 / 7,23 | 28 | 0,85 / 5,38 | 2,37 / 6,79 | 181.862 | 0 | 51 / 89 |
