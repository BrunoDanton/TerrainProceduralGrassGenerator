# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`3655,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `12,84 / 15,89 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `12,79 / 15,81 ms` (`200/200` válidas; rejeitadas=`0` [no_sample=`0`, non_finite=`0`, non_positive=`0`, above_max=`0`])
- Frame Wall p50 / p95: `12,90 / 15,96 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`7865 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 12,24 / 15,07 | 40 | 12,39 / 15,31 | 12,43 / 15,56 | 790.896 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 12,86 / 16,39 | 40 | 12,77 / 15,15 | 12,70 / 16,64 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 12,95 / 15,01 | 40 | 12,95 / 14,99 | 12,99 / 15,06 | 790.896 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 12,84 / 16,18 | 40 | 13,06 / 16,15 | 13,09 / 16,14 | 790.896 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 13,60 / 15,93 | 40 | 13,56 / 15,87 | 13,77 / 15,77 | 790.896 | 0 | 0 / 0 |
