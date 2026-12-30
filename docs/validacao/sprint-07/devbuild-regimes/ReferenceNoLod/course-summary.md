# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `ReferenceNoLod`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `517` quadros (`13579,5 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `22,30 / 33,14 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `21,58 / 32,44 ms` (`200/200` amostras válidas)
- Frame Wall p50 / p95: `21,55 / 32,20 ms`
- Folhas desenhadas p50: `1.184.190` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `6.766.116` | Draw Calls p50: `7` | Pico próprio: `9,36 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 29,74 / 34,61 | 40 | 29,56 / 34,42 | 29,55 / 34,15 | 1.525.303 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 28,96 / 31,20 | 40 | 28,94 / 31,88 | 29,27 / 32,20 | 1.525.303 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 20,34 / 33,69 | 40 | 20,08 / 29,86 | 19,98 / 24,87 | 1.059.490 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 15,87 / 29,23 | 40 | 15,86 / 30,10 | 16,10 / 30,07 | 780.239 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 13,69 / 28,99 | 40 | 13,62 / 26,53 | 13,61 / 16,55 | 770.097 | 0 | 0 / 0 |
