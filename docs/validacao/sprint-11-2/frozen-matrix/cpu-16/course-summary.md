# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `330` quadros (`3602,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `6,36 / 6,97 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,32 / 6,94 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `6,35 / 6,98 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 6,33 / 6,86 | 20 | 6,31 / 6,85 | 6,30 / 6,84 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 6,36 / 6,86 | 20 | 6,32 / 6,82 | 6,36 / 6,89 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 6,35 / 6,97 | 20 | 6,32 / 6,94 | 6,36 / 6,97 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 6,35 / 7,00 | 20 | 6,34 / 6,98 | 6,35 / 7,06 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 6,37 / 6,81 | 20 | 6,29 / 6,80 | 6,34 / 6,78 | 759.685 | 0 | 0 / 0 |
