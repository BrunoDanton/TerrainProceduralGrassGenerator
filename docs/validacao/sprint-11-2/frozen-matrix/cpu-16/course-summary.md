# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `335` quadros (`5539,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `13,92 / 16,81 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `13,87 / 16,87 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `13,84 / 16,90 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 13,30 / 14,64 | 20 | 13,28 / 16,31 | 13,28 / 16,36 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 13,54 / 16,36 | 20 | 13,50 / 16,25 | 13,81 / 16,33 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 13,91 / 16,63 | 20 | 13,88 / 16,65 | 13,81 / 16,40 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 14,23 / 15,74 | 20 | 14,23 / 15,72 | 14,37 / 15,79 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 14,28 / 17,06 | 20 | 13,39 / 17,02 | 13,82 / 17,12 | 759.685 | 0 | 0 / 0 |
