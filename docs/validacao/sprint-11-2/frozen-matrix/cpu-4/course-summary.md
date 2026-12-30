# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `335` quadros (`5048,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `11,52 / 14,19 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `11,50 / 14,22 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `11,46 / 14,38 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 11,23 / 13,28 | 20 | 11,15 / 13,24 | 11,24 / 14,12 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 11,42 / 14,19 | 20 | 11,38 / 13,22 | 11,50 / 13,08 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 11,28 / 12,68 | 20 | 11,25 / 12,64 | 11,34 / 12,66 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 12,31 / 13,52 | 20 | 12,26 / 13,49 | 12,29 / 13,73 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 11,13 / 14,27 | 20 | 11,24 / 14,43 | 11,23 / 14,50 | 759.685 | 0 | 0 / 0 |
