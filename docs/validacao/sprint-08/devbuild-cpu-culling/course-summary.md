# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `322` quadros (`4174,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,20 / 13,70 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `3,67 / 4,61 ms` (`173/200` amostras válidas)
- Frame Wall p50 / p95: `4,16 / 13,67 ms`
- Folhas desenhadas p50: `569.085` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.063.255` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 41`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,35 / 11,93 | 33 | 3,44 / 4,35 | 4,30 / 17,10 | 569.085 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 4,30 / 20,11 | 34 | 3,71 / 4,73 | 4,39 / 19,62 | 619.008 | 0 | 0 / 13 |
| ChunkBorderCrossing | 40 | 40 | 4,44 / 11,93 | 35 | 3,93 / 4,75 | 4,33 / 12,35 | 576.923 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,08 / 4,48 | 40 | 3,95 / 4,41 | 3,98 / 4,53 | 538.165 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 3,73 / 7,36 | 31 | 1,08 / 4,15 | 3,72 / 7,46 | 519.265 | 0 | 28 / 41 |
