# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `322` quadros (`3338,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,37 / 13,58 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,15 / 6,28 ms` (`190/200` amostras válidas)
- Frame Wall p50 / p95: `5,23 / 14,45 ms`
- Folhas desenhadas p50: `578.458` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.124.164` | Draw Calls p50: `19` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,40 / 6,12 | 40 | 4,93 / 5,99 | 5,18 / 17,91 | 569.067 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 5,49 / 18,51 | 39 | 5,07 / 6,65 | 5,47 / 21,12 | 609.543 | 0 | 1 / 14 |
| ChunkBorderCrossing | 40 | 40 | 5,62 / 14,67 | 39 | 5,49 / 6,28 | 5,53 / 14,45 | 608.209 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 5,15 / 6,16 | 40 | 5,17 / 6,11 | 5,18 / 6,17 | 538.166 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,18 / 8,54 | 32 | 1,16 / 5,74 | 4,18 / 8,24 | 532.180 | 0 | 27 / 39 |
