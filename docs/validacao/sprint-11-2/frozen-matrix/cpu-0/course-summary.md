# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `336` quadros (`4834,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `11,02 / 13,35 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `10,98 / 13,60 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `11,24 / 13,60 ms`
- Folhas desenhadas p50: `739.531` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.451.253` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 11,54 / 12,94 | 20 | 11,53 / 12,93 | 11,46 / 12,91 | 739.531 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 10,45 / 13,63 | 20 | 10,41 / 13,60 | 10,72 / 13,60 | 739.531 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 11,17 / 13,12 | 20 | 10,80 / 13,02 | 10,66 / 13,29 | 739.531 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 10,81 / 12,44 | 20 | 10,80 / 12,39 | 11,48 / 12,53 | 739.531 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 11,25 / 13,35 | 20 | 11,45 / 13,93 | 11,31 / 13,79 | 739.531 | 0 | 0 / 0 |
