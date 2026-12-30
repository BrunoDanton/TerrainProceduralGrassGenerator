# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `324` quadros (`3394,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,12 / 12,29 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,42 / 5,26 ms` (`184/200` amostras válidas)
- Frame Wall p50 / p95: `5,03 / 14,74 ms`
- Folhas desenhadas p50: `1.220.886` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `0` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,29 / 8,53 | 39 | 4,35 / 5,45 | 5,40 / 18,18 | 1.209.399 | 0 | 0 / 15 |
| Retreat | 40 | 40 | 6,99 / 18,54 | 40 | 4,43 / 5,36 | 6,32 / 21,29 | 1.267.814 | 0 | 0 / 14 |
| ChunkBorderCrossing | 40 | 40 | 6,46 / 12,29 | 35 | 4,62 / 5,39 | 5,11 / 14,74 | 1.212.062 | 0 | 0 / 10 |
| Turn360 | 40 | 40 | 4,71 / 8,64 | 39 | 4,50 / 5,10 | 4,75 / 7,62 | 1.233.847 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,24 / 7,29 | 31 | 0,58 / 4,71 | 4,21 / 7,44 | 1.140.663 | 0 | 27 / 39 |
