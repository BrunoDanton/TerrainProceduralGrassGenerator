# Resumo do Percurso de Validação
- Cena: `SampleScene`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1280x720` | Estabilização inicial: `0` quadros (fila ao iniciar: `0`) | Aquecimento: `30` quadros | Medidos: `300` quadros
- CPU FrameTiming p50 / p95: `1,83 / 2,50 ms` (`300/300` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `1,62 / 2,37 ms` (`263/300` amostras válidas)
- Frame Wall p50 / p95: `1,81 / 2,48 ms`
- Folhas desenhadas p50: `295.090` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `1.475.450` | Pico próprio: `4100,12 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 60 | 60 | 1,84 / 2,51 | 53 | 1,62 / 2,47 | 1,82 / 2,48 | 295.090 | 0 | 0 / 0 |
| Retreat | 60 | 60 | 1,82 / 2,21 | 52 | 1,62 / 2,37 | 1,84 / 2,44 | 295.090 | 0 | 0 / 0 |
| ChunkBorderCrossing | 60 | 60 | 2,19 / 2,53 | 51 | 2,20 / 2,54 | 2,06 / 2,51 | 441.145 | 0 | 0 / 0 |
| Turn360 | 60 | 60 | 2,01 / 2,46 | 49 | 2,00 / 2,26 | 2,05 / 2,49 | 392.000 | 0 | 0 / 0 |
| Teleport | 60 | 60 | 1,29 / 2,28 | 58 | 0,65 / 1,72 | 1,30 / 1,75 | 97.965 | 0 | 0 / 0 |
