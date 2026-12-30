# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `325` quadros (`3461,5 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,84 / 13,16 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,48 / 5,41 ms` (`183/200` amostras válidas)
- Frame Wall p50 / p95: `4,82 / 14,29 ms`
- Folhas desenhadas p50: `565.494` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.065.350` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,88 / 5,64 | 38 | 4,31 / 5,31 | 4,93 / 16,82 | 560.233 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 5,04 / 17,92 | 40 | 4,47 / 5,75 | 5,00 / 17,81 | 609.543 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 5,05 / 13,16 | 35 | 4,77 / 5,77 | 4,88 / 12,88 | 565.494 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,61 / 5,64 | 40 | 4,60 / 5,34 | 4,66 / 5,24 | 541.322 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,17 / 8,67 | 30 | 1,18 / 4,96 | 4,09 / 8,48 | 532.180 | 0 | 28 / 40 |
