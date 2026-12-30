# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `333` quadros (`5131,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `12,33 / 15,18 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `12,28 / 15,10 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `12,35 / 15,19 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 12,37 / 15,18 | 20 | 12,51 / 15,10 | 12,59 / 15,19 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 12,34 / 16,26 | 20 | 12,29 / 16,22 | 12,20 / 16,26 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 11,60 / 13,70 | 20 | 11,52 / 13,66 | 11,60 / 13,79 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 11,59 / 14,66 | 20 | 11,56 / 14,47 | 11,62 / 14,65 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 12,69 / 13,97 | 20 | 12,74 / 14,72 | 12,71 / 14,69 | 759.685 | 0 | 0 / 0 |
