# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2617,5 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,63 / 5,91 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,61 / 5,86 ms` (`200/200` válidas; rejeitadas=`0` [no_sample=`0`, non_finite=`0`, non_positive=`0`, above_max=`0`])
- Frame Wall p50 / p95: `5,56 / 5,99 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`7903 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,64 / 6,16 | 40 | 5,62 / 6,14 | 5,52 / 6,09 | 790.896 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 5,62 / 5,79 | 40 | 5,61 / 5,77 | 5,52 / 5,82 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 5,63 / 6,13 | 40 | 5,63 / 6,13 | 5,62 / 6,09 | 790.896 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 5,58 / 5,78 | 40 | 5,61 / 5,73 | 5,55 / 5,81 | 790.896 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 5,61 / 5,74 | 40 | 5,61 / 5,73 | 5,54 / 5,79 | 790.896 | 0 | 0 / 0 |
