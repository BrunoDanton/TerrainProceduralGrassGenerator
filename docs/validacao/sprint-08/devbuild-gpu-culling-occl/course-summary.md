# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `321` quadros (`3209,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,67 / 12,03 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `3,67 / 4,48 ms` (`175/200` amostras válidas)
- Frame Wall p50 / p95: `4,58 / 14,88 ms`
- Folhas desenhadas p50: `565.528` | Quadros com 0 folhas: `35` | Triângulos estimados p50: `2.063.255` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,97 / 8,14 | 39 | 3,58 / 4,49 | 5,24 / 16,51 | 556.124 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 6,50 / 17,63 | 35 | 3,76 / 4,73 | 5,76 / 20,28 | 609.547 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 5,15 / 12,03 | 34 | 4,04 / 4,75 | 4,87 / 14,88 | 621.315 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,35 / 6,49 | 39 | 3,79 / 4,45 | 4,26 / 5,46 | 451.833 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 3,94 / 7,46 | 28 | 0,57 / 3,97 | 3,93 / 7,47 | 0 | 35 | 28 / 40 |
