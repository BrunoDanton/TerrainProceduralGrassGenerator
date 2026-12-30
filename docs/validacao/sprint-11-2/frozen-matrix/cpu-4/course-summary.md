# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `332` quadros (`3350,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,31 / 5,95 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,28 / 5,92 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,28 / 5,96 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,32 / 5,62 | 20 | 5,30 / 5,59 | 5,22 / 5,64 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,30 / 5,79 | 20 | 5,29 / 5,77 | 5,22 / 5,90 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,30 / 5,99 | 20 | 5,28 / 5,99 | 5,25 / 6,01 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,21 / 5,95 | 20 | 5,24 / 5,93 | 5,28 / 5,99 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,31 / 5,92 | 20 | 5,28 / 5,64 | 5,29 / 5,68 | 759.685 | 0 | 0 / 0 |
