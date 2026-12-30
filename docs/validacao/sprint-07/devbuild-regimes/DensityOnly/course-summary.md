# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `DensityOnly`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `300` quadros (fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `12,15 / 16,98 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `11,64 / 15,46 ms` (`196/200` amostras válidas)
- Frame Wall p50 / p95: `11,52 / 23,93 ms`
- Folhas desenhadas p50: `516.473` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `3.282.300` | Draw Calls p50: `21` | Pico próprio: `5,37 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 12,97 / 18,55 | 40 | 12,14 / 15,64 | 12,17 / 26,06 | 499.940 | 0 | 0 / 24 |
| Retreat | 40 | 40 | 13,29 / 18,45 | 39 | 12,92 / 16,93 | 13,21 / 25,95 | 553.931 | 0 | 0 / 24 |
| ChunkBorderCrossing | 40 | 40 | 12,85 / 17,68 | 39 | 12,11 / 15,70 | 11,29 / 20,88 | 545.517 | 0 | 0 / 9 |
| Turn360 | 40 | 40 | 11,49 / 15,10 | 39 | 11,50 / 15,33 | 11,52 / 15,51 | 523.064 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 10,08 / 15,14 | 39 | 10,02 / 15,13 | 9,48 / 13,29 | 512.602 | 0 | 27 / 40 |
