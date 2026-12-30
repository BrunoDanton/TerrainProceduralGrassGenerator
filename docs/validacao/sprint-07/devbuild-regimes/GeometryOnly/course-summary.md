# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `GeometryOnly`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `300` quadros (fila ao iniciar: `28`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `12,81 / 27,07 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `12,02 / 15,81 ms` (`190/200` amostras válidas)
- Frame Wall p50 / p95: `12,12 / 34,82 ms`
- Folhas desenhadas p50: `1.075.776` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.475.041` | Draw Calls p50: `27` | Pico próprio: `9,43 MiB` | Fila mín./máx.: `0 / 28`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 13,63 / 27,35 | 38 | 13,24 / 16,43 | 13,59 / 35,88 | 1.525.303 | 0 | 23 / 28 |
| Retreat | 40 | 40 | 14,79 / 27,79 | 38 | 14,32 / 16,33 | 14,87 / 37,47 | 1.525.303 | 0 | 19 / 23 |
| ChunkBorderCrossing | 40 | 40 | 12,99 / 16,59 | 38 | 12,11 / 14,51 | 12,60 / 22,95 | 1.051.184 | 0 | 10 / 19 |
| Turn360 | 40 | 40 | 10,89 / 26,76 | 37 | 10,87 / 15,91 | 10,98 / 34,82 | 641.506 | 0 | 5 / 10 |
| Teleport | 40 | 40 | 3,98 / 14,47 | 39 | 3,94 / 11,77 | 3,97 / 5,39 | 770.097 | 0 | 0 / 0 |
