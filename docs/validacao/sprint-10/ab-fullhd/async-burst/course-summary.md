# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `87` quadros (`1823,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,82 / 7,95 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,54 / 5,35 ms` (`180/200` amostras válidas)
- Frame Wall p50 / p95: `4,63 / 10,14 ms`
- Folhas desenhadas p50: `588.459` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.137.321` | Draw Calls p50: `21` | Pico próprio: `4,95 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,05 / 7,57 | 36 | 4,54 / 5,32 | 4,95 / 9,74 | 589.921 | 0 | 0 / 5 |
| Retreat | 40 | 40 | 5,12 / 9,29 | 38 | 4,72 / 5,65 | 4,81 / 11,65 | 675.145 | 0 | 0 / 3 |
| ChunkBorderCrossing | 40 | 40 | 4,79 / 8,11 | 38 | 4,51 / 5,62 | 4,57 / 10,57 | 558.664 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,52 / 6,10 | 40 | 4,50 / 5,23 | 4,47 / 5,67 | 538.166 | 0 | 0 / 3 |
| Teleport | 40 | 40 | 3,14 / 6,99 | 28 | 0,96 / 4,96 | 2,84 / 7,04 | 211.480 | 0 | 3 / 39 |
