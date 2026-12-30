# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `321` quadros (`4908,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `9,89 / 15,53 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `9,71 / 12,66 ms` (`185/200` amostras válidas)
- Frame Wall p50 / p95: `9,69 / 20,25 ms`
- Folhas desenhadas p50: `516.473` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.955.347` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 9,85 / 19,09 | 40 | 9,33 / 10,82 | 9,72 / 24,12 | 500.561 | 0 | 0 / 23 |
| Retreat | 40 | 40 | 10,54 / 22,72 | 39 | 10,24 / 12,78 | 10,67 / 28,11 | 547.624 | 0 | 0 / 23 |
| ChunkBorderCrossing | 40 | 40 | 11,03 / 15,53 | 37 | 10,57 / 14,01 | 10,58 / 20,25 | 552.033 | 0 | 0 / 9 |
| Turn360 | 40 | 40 | 10,29 / 13,65 | 38 | 10,29 / 13,32 | 10,11 / 13,68 | 523.064 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,50 / 10,58 | 31 | 2,20 / 10,03 | 4,51 / 8,39 | 512.602 | 0 | 27 / 39 |
