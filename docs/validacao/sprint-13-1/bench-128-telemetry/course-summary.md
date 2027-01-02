# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2456,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,72 / 8,13 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,55 / 7,70 ms` (`185/200` amostras válidas)
- Frame Wall p50 / p95: `6,53 / 11,07 ms`
- Folhas desenhadas p50: `608.527` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.307.563` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_unique_proc=`128` | max_per_tile=`17` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`233/256` | trail_dispatches=`60/200` | GC_frame_avg=`8956 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 6,69 / 7,78 | 35 | 6,26 / 7,18 | 6,54 / 11,14 | 612.090 | 0 | 0 / 54 |
| Retreat | 40 | 40 | 7,29 / 9,97 | 39 | 6,89 / 8,19 | 7,31 / 11,85 | 705.145 | 0 | 33 / 54 |
| ChunkBorderCrossing | 40 | 40 | 6,72 / 7,77 | 39 | 6,62 / 7,48 | 6,51 / 10,14 | 594.796 | 0 | 41 / 77 |
| Turn360 | 40 | 40 | 6,66 / 7,94 | 39 | 6,68 / 7,76 | 6,75 / 8,16 | 576.188 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 3,00 / 7,81 | 33 | 0,89 / 7,36 | 2,77 / 6,75 | 181.862 | 0 | 51 / 89 |
