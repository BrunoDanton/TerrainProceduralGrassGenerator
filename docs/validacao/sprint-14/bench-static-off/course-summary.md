# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2871,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `12,22 / 15,60 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `12,22 / 15,45 ms` (`200/200` válidas; rejeitadas=`0` [no_sample=`0`, non_finite=`0`, non_positive=`0`, above_max=`0`])
- Frame Wall p50 / p95: `12,27 / 15,84 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/200` | GC_frame_avg=`8135 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 11,60 / 13,53 | 40 | 11,22 / 13,47 | 11,12 / 13,65 | 790.896 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 12,13 / 16,76 | 40 | 12,10 / 16,76 | 12,35 / 17,75 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 11,80 / 16,65 | 40 | 11,98 / 16,64 | 11,95 / 16,34 | 790.896 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 12,46 / 15,18 | 40 | 12,44 / 14,77 | 12,60 / 15,11 | 790.896 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 12,68 / 15,02 | 40 | 12,63 / 14,99 | 12,40 / 14,97 | 790.896 | 0 | 0 / 0 |
