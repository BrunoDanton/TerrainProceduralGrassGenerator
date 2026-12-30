# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both7Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `380` quadros (`5560,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `10,30 / 15,27 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `9,90 / 12,93 ms` (`182/200` amostras válidas)
- Frame Wall p50 / p95: `9,96 / 19,43 ms`
- Folhas desenhadas p50: `657.276` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.142.075` | Draw Calls p50: `20` | Pico próprio: `5,41 MiB` | Fila mín./máx.: `0 / 36`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 11,13 / 13,63 | 39 | 10,61 / 13,60 | 10,78 / 16,00 | 657.276 | 0 | 0 / 19 |
| Retreat | 40 | 40 | 10,82 / 27,87 | 38 | 10,74 / 13,20 | 10,90 / 25,74 | 691.103 | 0 | 1 / 19 |
| ChunkBorderCrossing | 40 | 40 | 10,97 / 21,02 | 37 | 10,46 / 12,65 | 10,31 / 29,94 | 644.474 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 10,19 / 12,97 | 38 | 9,90 / 11,92 | 9,95 / 13,37 | 570.377 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,49 / 10,50 | 30 | 2,13 / 9,55 | 4,42 / 8,31 | 512.526 | 0 | 25 / 36 |
