# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `332` quadros (`3665,2 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `6,61 / 7,22 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,58 / 7,18 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `6,59 / 7,34 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 6,59 / 7,14 | 20 | 6,57 / 7,12 | 6,57 / 7,19 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 6,61 / 7,13 | 20 | 6,59 / 7,28 | 6,60 / 7,36 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 6,63 / 7,20 | 20 | 6,57 / 6,95 | 6,61 / 7,13 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 6,56 / 7,20 | 20 | 6,59 / 7,16 | 6,51 / 7,29 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 6,60 / 7,32 | 20 | 6,58 / 7,30 | 6,56 / 7,36 | 759.685 | 0 | 0 / 0 |
