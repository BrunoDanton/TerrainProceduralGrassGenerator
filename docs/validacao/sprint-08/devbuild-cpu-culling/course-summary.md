# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `318` quadros (`3292,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,76 / 13,36 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,39 / 5,21 ms` (`181/200` amostras válidas)
- Frame Wall p50 / p95: `4,58 / 13,65 ms`
- Folhas desenhadas p50: `569.085` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.063.255` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 41`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,83 / 12,58 | 38 | 4,15 / 5,17 | 4,66 / 18,86 | 569.085 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 5,03 / 18,09 | 35 | 4,48 / 6,01 | 5,11 / 16,90 | 619.008 | 0 | 0 / 13 |
| ChunkBorderCrossing | 40 | 40 | 4,90 / 13,42 | 36 | 4,59 / 5,55 | 4,66 / 13,65 | 576.923 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,45 / 5,51 | 39 | 4,44 / 5,21 | 4,46 / 5,20 | 538.165 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 3,96 / 8,16 | 33 | 1,12 / 4,94 | 3,90 / 8,28 | 519.265 | 0 | 28 / 41 |
