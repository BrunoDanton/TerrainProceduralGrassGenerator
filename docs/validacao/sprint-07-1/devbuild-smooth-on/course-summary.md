# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `319` quadros (`4554,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `9,69 / 14,04 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `9,32 / 12,33 ms` (`196/200` amostras válidas)
- Frame Wall p50 / p95: `9,21 / 18,99 ms`
- Folhas desenhadas p50: `516.473` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.955.347` | Draw Calls p50: `22` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 9,57 / 12,04 | 40 | 8,88 / 11,12 | 9,11 / 24,31 | 500.561 | 0 | 0 / 23 |
| Retreat | 40 | 40 | 10,30 / 21,00 | 40 | 10,17 / 12,91 | 10,14 / 28,42 | 547.624 | 0 | 0 / 23 |
| ChunkBorderCrossing | 40 | 40 | 10,85 / 14,04 | 39 | 10,16 / 12,58 | 10,22 / 18,99 | 552.033 | 0 | 0 / 9 |
| Turn360 | 40 | 40 | 9,45 / 13,46 | 40 | 9,53 / 12,84 | 9,48 / 14,36 | 523.064 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,53 / 11,35 | 37 | 2,25 / 7,31 | 4,59 / 8,02 | 512.602 | 0 | 27 / 39 |
