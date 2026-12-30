# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `336` quadros (`5236,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `12,08 / 14,81 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `11,20 / 14,11 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `12,04 / 14,85 ms`
- Folhas desenhadas p50: `739.531` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.451.253` | Draw Calls p50: `36` | Pico próprio: `5,62 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 12,11 / 14,32 | 20 | 11,47 / 14,39 | 12,04 / 14,62 | 739.531 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 11,92 / 14,26 | 20 | 10,78 / 13,74 | 11,80 / 13,98 | 739.531 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 11,06 / 14,26 | 20 | 10,68 / 13,25 | 12,00 / 14,85 | 739.531 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 11,79 / 15,51 | 20 | 10,74 / 14,60 | 11,73 / 14,90 | 739.531 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 12,39 / 14,23 | 20 | 11,96 / 13,72 | 12,22 / 14,19 | 739.531 | 0 | 0 / 0 |
