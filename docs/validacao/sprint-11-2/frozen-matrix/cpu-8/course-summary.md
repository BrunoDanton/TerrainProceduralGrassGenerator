# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `332` quadros (`3437,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,62 / 6,22 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,60 / 6,17 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,59 / 6,23 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,61 / 6,31 | 20 | 5,49 / 6,27 | 5,49 / 6,35 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,62 / 6,07 | 20 | 5,59 / 6,01 | 5,63 / 6,15 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,60 / 6,12 | 20 | 5,59 / 6,11 | 5,56 / 6,13 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,57 / 6,03 | 20 | 5,61 / 6,13 | 5,57 / 6,23 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,63 / 6,22 | 20 | 5,61 / 6,17 | 5,62 / 6,23 | 759.685 | 0 | 0 / 0 |
