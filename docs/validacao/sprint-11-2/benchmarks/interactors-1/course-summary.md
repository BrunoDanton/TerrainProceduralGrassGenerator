# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `322` quadros (`3226,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,93 / 12,65 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,62 / 5,74 ms` (`183/200` amostras válidas)
- Frame Wall p50 / p95: `4,83 / 13,41 ms`
- Folhas desenhadas p50: `569.067` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.124.164` | Draw Calls p50: `18` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,12 / 17,88 | 39 | 4,43 / 5,52 | 5,16 / 18,32 | 569.067 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 4,99 / 18,30 | 36 | 4,72 / 6,01 | 5,23 / 18,79 | 609.543 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 5,07 / 13,89 | 37 | 4,84 / 5,91 | 4,95 / 13,30 | 595.245 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,72 / 6,03 | 40 | 4,72 / 5,46 | 4,73 / 5,49 | 538.166 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 3,93 / 8,87 | 31 | 1,13 / 4,97 | 3,91 / 7,92 | 519.216 | 0 | 28 / 40 |
