# Resumo do Percurso de Validação
- Cena: `CampoExuberante`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1280x720` | Estabilização inicial: `448` quadros (fila ao iniciar: `0`) | Aquecimento: `30` quadros | Medidos: `300` quadros
- CPU FrameTiming p50 / p95: `3,94 / 9,93 ms` (`300/300` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `3,02 / 3,69 ms` (`257/300` amostras válidas)
- Frame Wall p50 / p95: `3,93 / 9,91 ms`
- Folhas desenhadas p50: `598.165` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.890.378` | Pico próprio: `8,96 MiB` | Fila mín./máx.: `0 / 195`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 60 | 60 | 3,87 / 4,61 | 54 | 2,78 / 3,62 | 3,93 / 5,42 | 546.660 | 0 | 0 / 82 |
| Retreat | 60 | 60 | 4,02 / 5,17 | 49 | 3,06 / 3,95 | 4,00 / 5,23 | 591.850 | 0 | 14 / 82 |
| ChunkBorderCrossing | 60 | 60 | 3,88 / 4,47 | 42 | 3,22 / 3,70 | 3,77 / 4,69 | 674.600 | 0 | 0 / 73 |
| Turn360 | 60 | 60 | 3,46 / 4,33 | 53 | 3,19 / 3,58 | 3,36 / 4,39 | 644.490 | 0 | 0 / 28 |
| Teleport | 60 | 60 | 6,93 / 10,30 | 59 | 2,59 / 3,54 | 7,10 / 10,32 | 494.150 | 0 | 165 / 195 |
