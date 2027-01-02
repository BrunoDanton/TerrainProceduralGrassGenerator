# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2447,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `6871` quadros
- CPU FrameTiming p50 / p95: `6,78 / 25,28 ms` (`6871/6871` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,92 / 7,03 ms` (`5617/6871` amostras válidas)
- Frame Wall p50 / p95: `6,27 / 25,04 ms`
- Folhas desenhadas p50: `582.034` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.185.213` | Draw Calls p50: `24` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_unique_proc=`128` | max_per_tile=`17` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`239/256` | trail_dispatches=`2662/6871` | GC_frame_avg=`8794 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 1400 | 1400 | 10,37 / 29,07 | 1049 | 4,98 / 6,11 | 11,21 / 29,00 | 582.034 | 0 | 0 / 53 |
| Retreat | 1391 | 1391 | 10,43 / 29,51 | 1026 | 6,18 / 7,05 | 11,62 / 29,42 | 670.843 | 0 | 3 / 53 |
| ChunkBorderCrossing | 1360 | 1360 | 6,99 / 14,32 | 1120 | 6,04 / 6,94 | 6,27 / 17,74 | 594.796 | 0 | 0 / 87 |
| Turn360 | 1360 | 1360 | 6,15 / 7,31 | 1336 | 6,19 / 7,09 | 6,33 / 8,55 | 554.873 | 0 | 10 / 79 |
| Teleport | 1360 | 1360 | 2,64 / 7,27 | 1086 | 0,84 / 7,16 | 2,39 / 5,42 | 181.862 | 0 | 48 / 89 |
