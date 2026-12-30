# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `328` quadros (`3915,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `8,16 / 8,79 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `8,09 / 8,75 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `8,15 / 8,85 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 8,19 / 8,64 | 20 | 8,13 / 8,57 | 8,18 / 8,73 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 8,16 / 8,83 | 20 | 8,06 / 8,77 | 8,15 / 8,80 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 8,12 / 8,81 | 20 | 8,10 / 8,73 | 8,15 / 8,88 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 8,15 / 8,67 | 20 | 8,08 / 8,61 | 8,14 / 8,85 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 8,14 / 8,79 | 20 | 8,08 / 8,75 | 8,10 / 8,78 | 759.685 | 0 | 0 / 0 |
