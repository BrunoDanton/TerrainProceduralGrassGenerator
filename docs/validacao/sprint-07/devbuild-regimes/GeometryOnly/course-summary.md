# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `GeometryOnly`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `513` quadros (`8443,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `12,59 / 16,83 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `12,51 / 16,80 ms` (`200/200` amostras válidas)
- Frame Wall p50 / p95: `12,51 / 16,85 ms`
- Folhas desenhadas p50: `1.184.190` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.515.006` | Draw Calls p50: `28` | Pico próprio: `9,43 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 14,37 / 17,01 | 40 | 14,16 / 16,96 | 14,17 / 16,98 | 1.525.303 | 0 | 0 / 0 |
| Retreat | 40 | 40 | 14,78 / 17,10 | 40 | 14,78 / 17,05 | 14,97 / 17,08 | 1.525.303 | 0 | 0 / 0 |
| ChunkBorderCrossing | 40 | 40 | 12,09 / 15,74 | 40 | 11,84 / 15,70 | 11,96 / 14,81 | 1.059.490 | 0 | 0 / 0 |
| Turn360 | 40 | 40 | 10,90 / 15,14 | 40 | 11,53 / 15,12 | 11,51 / 15,32 | 780.239 | 0 | 0 / 0 |
| Teleport | 40 | 40 | 3,88 / 14,47 | 40 | 3,80 / 14,36 | 3,85 / 7,60 | 770.097 | 0 | 0 / 0 |
