# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `183` quadros (`2483,2 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `10086` quadros
- CPU FrameTiming p50 / p95: `6,35 / 8,71 ms` (`10086/10086` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,18 / 7,38 ms` (`8906/10086` amostras válidas)
- Frame Wall p50 / p95: `6,22 / 11,06 ms`
- Folhas desenhadas p50: `594.510` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.227.050` | Draw Calls p50: `27` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 97`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_unique_proc=`128` | max_per_tile=`17` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`239/256` | trail_dispatches=`2988/10086` | GC_frame_avg=`8233 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 2040 | 2040 | 6,07 / 9,33 | 1553 | 5,63 / 6,13 | 5,82 / 11,74 | 602.516 | 0 | 0 / 97 |
| Retreat | 2040 | 2040 | 6,62 / 8,55 | 1882 | 6,35 / 7,45 | 6,54 / 11,60 | 683.481 | 0 | 4 / 95 |
| ChunkBorderCrossing | 2006 | 2006 | 6,54 / 7,64 | 1933 | 6,42 / 7,37 | 6,40 / 11,14 | 603.199 | 0 | 41 / 88 |
| Turn360 | 2000 | 2000 | 6,37 / 7,96 | 1921 | 6,33 / 7,38 | 6,61 / 10,51 | 557.754 | 0 | 10 / 57 |
| Teleport | 2000 | 2000 | 2,67 / 7,28 | 1617 | 0,84 / 7,30 | 2,45 / 6,07 | 181.862 | 0 | 48 / 91 |
