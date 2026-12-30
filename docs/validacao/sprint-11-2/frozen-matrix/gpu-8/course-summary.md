# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `333` quadros (`5631,6 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `14,75 / 17,23 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `14,39 / 16,83 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `14,78 / 17,34 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 15,69 / 16,72 | 20 | 15,10 / 16,38 | 15,54 / 16,46 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 14,48 / 16,55 | 20 | 14,18 / 15,84 | 14,69 / 16,84 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 14,77 / 16,89 | 20 | 14,16 / 16,71 | 14,70 / 16,90 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 14,35 / 16,51 | 20 | 13,88 / 16,83 | 14,93 / 16,95 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 14,65 / 17,50 | 20 | 14,39 / 17,02 | 14,65 / 17,45 | 759.685 | 0 | 0 / 0 |
