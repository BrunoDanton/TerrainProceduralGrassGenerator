# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `DensityOnly`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `316` quadros (`5480,5 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `12,93 / 18,35 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `12,48 / 17,02 ms` (`199/200` amostras válidas)
- Frame Wall p50 / p95: `12,38 / 24,16 ms`
- Folhas desenhadas p50: `516.473` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `3.282.300` | Draw Calls p50: `21` | Pico próprio: `5,37 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 13,33 / 18,23 | 40 | 12,52 / 18,00 | 12,95 / 25,60 | 500.561 | 0 | 0 / 23 |
| Retreat | 40 | 40 | 14,63 / 18,68 | 40 | 13,52 / 17,59 | 14,01 / 31,01 | 547.624 | 0 | 0 / 23 |
| ChunkBorderCrossing | 40 | 40 | 14,69 / 18,92 | 39 | 14,34 / 17,26 | 13,65 / 26,23 | 552.033 | 0 | 0 / 9 |
| Turn360 | 40 | 40 | 11,73 / 16,18 | 40 | 12,17 / 15,75 | 11,75 / 18,31 | 523.064 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 10,02 / 14,25 | 40 | 10,00 / 14,13 | 10,19 / 13,34 | 512.602 | 0 | 26 / 39 |
