# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2362,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,73 / 6,03 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,72 / 5,95 ms` (`200/200` válidas; rejeitadas=`0` [no_sample=`0`, non_finite=`0`, non_positive=`0`, above_max=`0`])
- Frame Wall p50 / p95: `5,66 / 6,05 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`7875 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,73 / 6,26 | 40 | 5,72 / 6,23 | 5,69 / 6,25 | 790.896 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 5,72 / 5,86 | 40 | 5,71 / 5,85 | 5,62 / 5,87 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 5,73 / 6,30 | 40 | 5,74 / 6,27 | 5,69 / 6,22 | 790.896 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 5,73 / 5,87 | 40 | 5,72 / 5,86 | 5,58 / 5,94 | 790.896 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 5,72 / 5,88 | 40 | 5,70 / 5,84 | 5,61 / 5,95 | 790.896 | 0 | 0 / 0 |
