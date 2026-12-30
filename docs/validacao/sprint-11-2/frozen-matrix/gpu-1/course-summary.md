# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `336` quadros (`5328,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `13,46 / 16,12 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `13,28 / 16,03 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `13,50 / 16,25 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 14,03 / 17,13 | 20 | 14,05 / 17,06 | 14,03 / 16,96 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 13,13 / 14,78 | 20 | 12,48 / 14,05 | 13,21 / 14,93 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 13,71 / 14,54 | 20 | 13,66 / 14,30 | 13,62 / 14,42 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 12,77 / 16,23 | 20 | 12,59 / 16,07 | 12,68 / 16,22 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 12,99 / 14,74 | 20 | 12,69 / 15,55 | 13,06 / 16,52 | 759.685 | 0 | 0 / 0 |
