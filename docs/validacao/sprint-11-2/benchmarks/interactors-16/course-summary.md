# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `324` quadros (`3525,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `6,05 / 13,50 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,94 / 7,36 ms` (`186/200` amostras válidas)
- Frame Wall p50 / p95: `5,98 / 16,24 ms`
- Folhas desenhadas p50: `569.067` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.124.164` | Draw Calls p50: `18` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,96 / 7,45 | 40 | 5,67 / 7,18 | 5,96 / 19,44 | 569.067 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 6,00 / 18,77 | 38 | 5,89 / 7,85 | 5,99 / 20,46 | 609.543 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 6,46 / 12,98 | 37 | 6,35 / 7,33 | 6,31 / 16,24 | 595.245 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 6,05 / 7,06 | 40 | 6,02 / 6,92 | 6,10 / 7,31 | 541.322 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,00 / 7,83 | 31 | 1,17 / 6,63 | 3,99 / 7,69 | 532.180 | 0 | 28 / 40 |
