# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `324` quadros (`3560,9 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,19 / 13,02 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,40 / 5,28 ms` (`193/200` amostras válidas)
- Frame Wall p50 / p95: `5,05 / 15,43 ms`
- Folhas desenhadas p50: `1.213.149` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `0` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,38 / 7,65 | 40 | 4,30 / 5,28 | 5,60 / 18,14 | 1.209.399 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 6,43 / 17,66 | 40 | 4,44 / 5,35 | 6,32 / 17,75 | 1.267.814 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 5,96 / 13,51 | 39 | 4,59 / 5,17 | 5,62 / 15,43 | 1.225.023 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,89 / 7,55 | 40 | 4,33 / 5,00 | 4,85 / 5,85 | 1.213.149 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,23 / 8,43 | 34 | 1,11 / 4,39 | 4,22 / 9,25 | 1.137.163 | 0 | 28 / 40 |
