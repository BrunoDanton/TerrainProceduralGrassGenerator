# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `335` quadros (`5459,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `14,28 / 17,21 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `14,17 / 17,09 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `14,27 / 17,29 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 14,28 / 16,20 | 20 | 14,21 / 16,08 | 14,35 / 16,27 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 13,93 / 16,30 | 20 | 13,76 / 17,09 | 13,76 / 17,22 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 14,24 / 17,50 | 20 | 13,82 / 15,72 | 14,25 / 15,75 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 13,85 / 16,69 | 20 | 13,75 / 16,73 | 13,89 / 16,76 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 14,48 / 17,85 | 20 | 14,42 / 18,55 | 14,48 / 18,69 | 759.685 | 0 | 0 / 0 |
