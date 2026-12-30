# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `300` quadros (fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `9,63 / 14,09 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `8,99 / 11,79 ms` (`190/200` amostras válidas)
- Frame Wall p50 / p95: `9,16 / 19,70 ms`
- Folhas desenhadas p50: `516.473` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.955.347` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 9,72 / 21,71 | 39 | 8,99 / 11,36 | 9,42 / 25,17 | 500.561 | 0 | 0 / 23 |
| Retreat | 40 | 40 | 10,15 / 20,05 | 39 | 9,80 / 11,45 | 9,64 / 25,01 | 558.816 | 0 | 0 / 23 |
| ChunkBorderCrossing | 40 | 40 | 9,96 / 13,97 | 38 | 9,45 / 13,15 | 9,92 / 19,18 | 552.033 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 9,54 / 12,02 | 39 | 9,52 / 12,35 | 9,70 / 12,63 | 523.064 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,22 / 11,82 | 35 | 2,19 / 8,60 | 4,19 / 8,31 | 512.602 | 0 | 26 / 39 |
