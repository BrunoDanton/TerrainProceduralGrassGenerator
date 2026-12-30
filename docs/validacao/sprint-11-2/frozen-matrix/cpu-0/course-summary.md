# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `330` quadros (`3401,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,26 / 5,78 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,26 / 5,76 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,20 / 5,82 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,28 / 5,71 | 20 | 5,27 / 5,68 | 5,12 / 5,71 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,26 / 5,64 | 20 | 5,22 / 5,62 | 5,25 / 5,76 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,30 / 5,60 | 20 | 5,27 / 5,60 | 5,19 / 5,76 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,23 / 5,73 | 20 | 5,25 / 5,87 | 5,24 / 5,95 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,26 / 5,89 | 20 | 5,25 / 5,82 | 5,20 / 5,82 | 759.685 | 0 | 0 / 0 |
