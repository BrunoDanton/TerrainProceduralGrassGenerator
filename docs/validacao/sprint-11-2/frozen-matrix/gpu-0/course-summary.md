# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `333` quadros (`3474,9 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,28 / 5,81 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,21 / 5,63 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,29 / 5,98 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,28 / 5,79 | 20 | 5,20 / 5,50 | 5,23 / 5,75 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,25 / 6,15 | 20 | 5,21 / 5,42 | 5,22 / 6,14 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,34 / 5,56 | 20 | 5,21 / 5,39 | 5,27 / 5,53 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,27 / 5,90 | 20 | 5,21 / 5,79 | 5,35 / 5,98 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,31 / 5,65 | 20 | 5,21 / 5,42 | 5,26 / 5,65 | 759.685 | 0 | 0 / 0 |
