# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `334` quadros (`6374,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `17,27 / 20,14 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `16,64 / 19,63 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `17,23 / 20,20 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 17,32 / 20,83 | 20 | 16,88 / 19,27 | 17,29 / 20,85 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 16,52 / 19,49 | 20 | 15,97 / 18,65 | 16,62 / 19,60 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 17,27 / 19,60 | 20 | 16,91 / 19,38 | 17,23 / 18,93 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 17,08 / 20,04 | 20 | 16,31 / 20,04 | 17,09 / 20,05 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 17,45 / 19,86 | 20 | 16,72 / 19,36 | 17,33 / 20,04 | 759.685 | 0 | 0 / 0 |
