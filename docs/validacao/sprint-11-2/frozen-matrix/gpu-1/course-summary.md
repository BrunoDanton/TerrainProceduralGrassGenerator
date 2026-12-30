# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `329` quadros (`3487,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,68 / 6,37 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,63 / 6,13 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,67 / 6,32 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,65 / 6,39 | 20 | 5,62 / 5,83 | 5,66 / 6,17 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,65 / 5,91 | 20 | 5,60 / 5,67 | 5,65 / 5,91 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,71 / 6,24 | 20 | 5,66 / 6,18 | 5,68 / 6,33 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,69 / 6,37 | 20 | 5,67 / 6,15 | 5,70 / 6,31 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,83 / 6,13 | 20 | 5,65 / 6,08 | 5,80 / 6,12 | 759.685 | 0 | 0 / 0 |
