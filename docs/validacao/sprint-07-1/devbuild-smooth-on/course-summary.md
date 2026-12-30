# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `326` quadros (`3341,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `4,72 / 12,84 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,46 / 5,33 ms` (`177/200` amostras válidas)
- Frame Wall p50 / p95: `4,62 / 13,92 ms`
- Folhas desenhadas p50: `569.085` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.063.255` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 40`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,72 / 12,29 | 36 | 4,25 / 5,19 | 4,64 / 17,30 | 569.085 | 0 | 0 / 14 |
| Retreat | 40 | 40 | 4,90 / 18,29 | 35 | 4,48 / 5,65 | 4,83 / 18,92 | 619.008 | 0 | 1 / 13 |
| ChunkBorderCrossing | 40 | 40 | 4,86 / 12,84 | 37 | 4,67 / 5,46 | 4,77 / 13,46 | 578.489 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,44 / 5,67 | 39 | 4,47 / 5,33 | 4,43 / 5,17 | 538.165 | 0 | 0 / 1 |
| Teleport | 40 | 40 | 4,04 / 7,58 | 30 | 1,19 / 4,81 | 3,92 / 8,31 | 532.226 | 0 | 28 / 40 |
