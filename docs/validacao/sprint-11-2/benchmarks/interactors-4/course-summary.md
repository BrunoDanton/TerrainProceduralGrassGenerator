# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `322` quadros (`3272,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,03 / 13,41 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,81 / 5,97 ms` (`182/200` amostras válidas)
- Frame Wall p50 / p95: `4,90 / 14,14 ms`
- Folhas desenhadas p50: `569.067` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.124.164` | Draw Calls p50: `18` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,10 / 18,31 | 38 | 4,52 / 5,69 | 5,11 / 18,95 | 569.067 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 5,13 / 16,95 | 39 | 4,81 / 6,19 | 5,11 / 17,60 | 609.543 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 5,18 / 13,41 | 38 | 5,03 / 6,27 | 5,13 / 14,11 | 595.245 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,92 / 5,65 | 39 | 4,91 / 5,85 | 4,89 / 5,62 | 538.166 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,06 / 7,79 | 28 | 1,13 / 5,39 | 4,00 / 7,69 | 519.216 | 0 | 28 / 40 |
