# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2193,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `12899` quadros
- CPU FrameTiming p50 / p95: `4,67 / 8,27 ms` (`12899/12899` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,42 / 5,40 ms` (`11048/12899` amostras válidas)
- Frame Wall p50 / p95: `4,53 / 9,53 ms`
- Folhas desenhadas p50: `588.468` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.116.581` | Draw Calls p50: `27` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 97`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/12899` | GC_frame_avg=`8124 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 2600 | 2600 | 4,67 / 8,82 | 1885 | 4,10 / 4,37 | 4,47 / 10,08 | 591.123 | 0 | 0 / 97 |
| Retreat | 2600 | 2600 | 4,87 / 8,04 | 2317 | 4,69 / 5,55 | 4,82 / 9,86 | 679.997 | 0 | 4 / 95 |
| ChunkBorderCrossing | 2579 | 2579 | 4,68 / 6,90 | 2386 | 4,62 / 5,50 | 4,62 / 9,21 | 575.450 | 0 | 41 / 88 |
| Turn360 | 2560 | 2560 | 4,60 / 7,06 | 2421 | 4,52 / 5,25 | 4,71 / 8,43 | 555.282 | 0 | 10 / 58 |
| Teleport | 2560 | 2560 | 2,39 / 5,22 | 2039 | 0,84 / 5,03 | 2,15 / 5,25 | 181.862 | 0 | 48 / 91 |
