# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `183` quadros (`2440,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `10141` quadros
- CPU FrameTiming p50 / p95: `6,34 / 8,60 ms` (`10141/10141` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,18 / 7,37 ms` (`8901/10141` válidas; rejeitadas=`1240` [no_sample=`0`, non_finite=`0`, non_positive=`1239`, above_max=`1`])
- Frame Wall p50 / p95: `6,21 / 10,97 ms`
- Folhas desenhadas p50: `594.510` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.227.050` | Draw Calls p50: `27` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 97`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_unique_proc=`128` | max_per_tile=`17` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`239/256` | trail_dispatches=`2998/10141` | GC_frame_avg=`8280 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`39` -> fila_final=`0` | quadros=`41/1200` | tempo=`260,9 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 2040 | 2040 | 6,03 / 9,15 | 1552 | 5,62 / 6,13 | 5,84 / 11,48 | 602.516 | 0 | 0 / 97 |
| Retreat | 2040 | 2040 | 6,57 / 8,43 | 1849 | 6,33 / 7,43 | 6,55 / 11,44 | 683.481 | 0 | 4 / 95 |
| ChunkBorderCrossing | 2040 | 2040 | 6,55 / 7,60 | 1966 | 6,43 / 7,27 | 6,39 / 10,96 | 594.796 | 0 | 41 / 88 |
| Turn360 | 2021 | 2021 | 6,36 / 7,86 | 1933 | 6,32 / 7,38 | 6,58 / 10,50 | 557.754 | 0 | 10 / 57 |
| Teleport | 2000 | 2000 | 2,65 / 7,30 | 1601 | 0,85 / 7,29 | 2,38 / 5,99 | 181.862 | 0 | 48 / 91 |
