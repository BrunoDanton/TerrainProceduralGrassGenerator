# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `332` quadros (`4840,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `10,57 / 15,44 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `10,34 / 13,74 ms` (`191/200` amostras válidas)
- Frame Wall p50 / p95: `10,35 / 18,36 ms`
- Folhas desenhadas p50: `560.251` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.059.856` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 11,05 / 14,88 | 40 | 10,55 / 13,44 | 10,75 / 19,66 | 560.251 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 10,96 / 19,57 | 38 | 10,67 / 14,63 | 10,45 / 24,93 | 609.547 | 0 | 1 / 14 |
| ChunkBorderCrossing | 40 | 40 | 11,15 / 17,01 | 39 | 10,84 / 15,11 | 10,98 / 16,92 | 578.489 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 10,43 / 13,23 | 40 | 10,34 / 13,29 | 10,82 / 13,76 | 547.461 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,68 / 12,28 | 34 | 2,62 / 10,48 | 4,57 / 8,77 | 538.331 | 0 | 28 / 40 |
