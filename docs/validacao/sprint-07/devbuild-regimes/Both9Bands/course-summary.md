# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `315` quadros (`4469,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `9,52 / 15,98 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `9,21 / 12,59 ms` (`184/200` amostras válidas)
- Frame Wall p50 / p95: `9,03 / 19,03 ms`
- Folhas desenhadas p50: `516.473` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.954.379` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 9,40 / 12,02 | 39 | 9,34 / 12,00 | 9,35 / 19,97 | 500.561 | 0 | 0 / 23 |
| Retreat | 40 | 40 | 10,01 / 19,78 | 37 | 9,85 / 12,57 | 10,00 / 23,82 | 547.624 | 0 | 0 / 23 |
| ChunkBorderCrossing | 40 | 40 | 10,81 / 16,01 | 39 | 10,17 / 14,98 | 10,17 / 20,06 | 552.033 | 0 | 0 / 9 |
| Turn360 | 40 | 40 | 9,55 / 13,18 | 39 | 9,54 / 12,59 | 9,50 / 13,78 | 523.064 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,40 / 10,50 | 30 | 2,17 / 9,70 | 4,38 / 7,21 | 512.602 | 0 | 26 / 39 |
