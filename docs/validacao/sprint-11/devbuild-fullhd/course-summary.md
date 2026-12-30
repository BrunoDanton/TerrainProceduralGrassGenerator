# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `314` quadros (`3353,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,87 / 11,78 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,68 / 5,47 ms` (`178/200` amostras válidas)
- Frame Wall p50 / p95: `4,79 / 13,85 ms`
- Folhas desenhadas p50: `569.085` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.067.598` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 41`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,00 / 11,67 | 39 | 4,66 / 5,47 | 4,92 / 16,89 | 569.085 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 5,06 / 17,76 | 36 | 4,74 / 5,97 | 5,09 / 18,00 | 619.008 | 0 | 0 / 13 |
| ChunkBorderCrossing | 40 | 40 | 5,07 / 11,78 | 34 | 4,91 / 6,00 | 5,04 / 13,03 | 576.923 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,65 / 5,49 | 40 | 4,65 / 5,40 | 4,68 / 5,49 | 538.165 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 3,89 / 7,26 | 29 | 1,22 / 4,97 | 3,96 / 6,95 | 519.265 | 0 | 28 / 41 |
