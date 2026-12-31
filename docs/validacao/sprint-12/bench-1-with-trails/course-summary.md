# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2287,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,00 / 7,55 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,77 / 5,71 ms` (`182/200` amostras válidas)
- Frame Wall p50 / p95: `4,81 / 9,29 ms`
- Folhas desenhadas p50: `591.614` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.263.144` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,21 / 7,57 | 38 | 4,68 / 5,61 | 4,86 / 9,52 | 608.078 | 0 | 0 / 56 |
| Retreat | 40 | 40 | 5,34 / 9,20 | 39 | 5,23 / 5,99 | 5,30 / 10,96 | 701.629 | 0 | 34 / 56 |
| ChunkBorderCrossing | 40 | 40 | 4,94 / 7,23 | 39 | 4,79 / 5,82 | 4,78 / 8,84 | 576.559 | 0 | 41 / 78 |
| Turn360 | 40 | 40 | 4,79 / 6,22 | 40 | 4,80 / 5,46 | 4,85 / 6,45 | 573.716 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 2,81 / 5,70 | 26 | 0,90 / 4,79 | 2,52 / 5,51 | 181.862 | 0 | 52 / 89 |
