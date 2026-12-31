# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2290,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,04 / 7,47 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,77 / 5,71 ms` (`182/200` amostras válidas)
- Frame Wall p50 / p95: `4,82 / 9,40 ms`
- Folhas desenhadas p50: `591.614` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.263.144` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 90`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 5,25 / 7,85 | 37 | 4,57 / 5,56 | 4,92 / 9,71 | 608.078 | 0 | 0 / 56 |
| Retreat | 40 | 40 | 5,31 / 7,47 | 37 | 5,03 / 6,14 | 5,24 / 10,28 | 701.629 | 0 | 34 / 56 |
| ChunkBorderCrossing | 40 | 40 | 4,98 / 7,15 | 36 | 4,80 / 5,86 | 4,82 / 9,08 | 576.559 | 0 | 41 / 78 |
| Turn360 | 40 | 40 | 4,80 / 6,05 | 39 | 5,00 / 5,56 | 4,96 / 6,19 | 573.716 | 0 | 10 / 49 |
| Teleport | 40 | 40 | 3,58 / 6,21 | 33 | 0,85 / 5,26 | 3,36 / 6,15 | 181.862 | 0 | 51 / 90 |
