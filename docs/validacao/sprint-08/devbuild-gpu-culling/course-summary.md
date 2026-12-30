# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `321` quadros (`3334,2 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,67 / 12,68 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `3,70 / 4,54 ms` (`178/200` amostras válidas)
- Frame Wall p50 / p95: `4,64 / 14,20 ms`
- Folhas desenhadas p50: `569.085` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.063.255` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 41`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,82 / 16,91 | 37 | 3,61 / 4,49 | 4,74 / 17,07 | 556.124 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 6,30 / 16,50 | 34 | 3,76 / 4,75 | 6,02 / 17,74 | 609.547 | 0 | 1 / 14 |
| ChunkBorderCrossing | 40 | 40 | 4,99 / 12,69 | 36 | 4,08 / 4,82 | 4,68 / 14,20 | 632.710 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,40 / 6,97 | 40 | 3,79 / 4,35 | 4,38 / 5,37 | 451.833 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,14 / 7,78 | 31 | 1,03 / 4,28 | 4,04 / 9,07 | 523.863 | 0 | 29 / 41 |
