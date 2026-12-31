# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `334` quadros (`3351,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,80 / 12,69 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,42 / 5,31 ms` (`176/200` amostras válidas)
- Frame Wall p50 / p95: `4,67 / 14,09 ms`
- Folhas desenhadas p50: `560.233` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.059.826` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,82 / 5,64 | 39 | 4,30 / 5,18 | 4,80 / 18,78 | 560.233 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 5,06 / 17,88 | 35 | 4,52 / 5,66 | 4,90 / 17,49 | 609.543 | 0 | 1 / 14 |
| ChunkBorderCrossing | 40 | 40 | 4,85 / 13,37 | 35 | 4,61 / 5,39 | 4,78 / 12,97 | 578.458 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,44 / 5,49 | 39 | 4,43 / 5,27 | 4,41 / 5,23 | 538.166 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,17 / 7,73 | 28 | 1,15 / 4,80 | 4,17 / 7,51 | 532.180 | 0 | 27 / 39 |
