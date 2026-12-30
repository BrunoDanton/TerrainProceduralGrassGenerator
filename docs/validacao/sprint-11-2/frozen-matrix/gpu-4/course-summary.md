# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `330` quadros (`3542,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `6,00 / 6,69 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,95 / 6,60 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,99 / 6,74 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 6,01 / 6,77 | 20 | 5,96 / 6,34 | 5,98 / 6,74 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,99 / 6,31 | 20 | 5,94 / 6,64 | 5,95 / 6,77 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 6,00 / 6,69 | 20 | 5,95 / 6,61 | 6,01 / 6,75 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,99 / 6,63 | 20 | 5,95 / 6,47 | 5,98 / 6,38 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,99 / 6,60 | 20 | 5,96 / 6,55 | 6,01 / 6,63 | 759.685 | 0 | 0 / 0 |
