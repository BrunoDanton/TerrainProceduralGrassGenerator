# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `335` quadros (`5037,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `11,12 / 13,99 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `11,11 / 13,71 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `11,16 / 14,06 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 10,32 / 13,33 | 20 | 10,26 / 13,29 | 10,88 / 14,06 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 11,48 / 14,22 | 20 | 11,46 / 13,19 | 11,16 / 12,62 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 11,14 / 13,21 | 20 | 11,16 / 13,17 | 11,34 / 13,57 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 11,07 / 13,60 | 20 | 10,80 / 13,55 | 11,01 / 12,97 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 11,23 / 15,93 | 20 | 11,40 / 15,91 | 11,36 / 15,98 | 759.685 | 0 | 0 / 0 |
