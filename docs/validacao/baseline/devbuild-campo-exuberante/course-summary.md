# Resumo do Percurso de Validação
- Cena: `CampoExuberante`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1280x720` | Estabilização inicial: `450` quadros (fila ao iniciar: `0`) | Aquecimento: `30` quadros | Medidos: `300` quadros
- CPU FrameTiming p50 / p95: `3,84 / 9,72 ms` (`300/300` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `2,73 / 3,30 ms` (`264/300` amostras válidas)
- Frame Wall p50 / p95: `3,87 / 9,60 ms`
- Folhas desenhadas p50: `556.590` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.715.830` | Pico próprio: `8,96 MiB` | Fila mín./máx.: `0 / 195`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 60 | 60 | 3,76 / 4,60 | 53 | 2,59 / 2,96 | 3,86 / 5,03 | 506.075 | 0 | 0 / 83 |
| Retreat | 60 | 60 | 3,84 / 4,84 | 50 | 2,83 / 3,48 | 3,80 / 4,60 | 556.590 | 0 | 12 / 83 |
| ChunkBorderCrossing | 60 | 60 | 3,93 / 5,48 | 47 | 2,82 / 3,30 | 3,87 / 6,00 | 623.300 | 0 | 0 / 69 |
| Turn360 | 60 | 60 | 3,16 / 4,12 | 55 | 2,89 / 3,50 | 3,07 / 4,13 | 591.560 | 0 | 0 / 28 |
| Teleport | 60 | 60 | 6,74 / 10,55 | 59 | 2,17 / 3,03 | 6,94 / 10,32 | 432.590 | 0 | 169 / 195 |
