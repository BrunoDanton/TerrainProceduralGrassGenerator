# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `ReferenceNoLod`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `300` quadros (fila ao iniciar: `29`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `22,46 / 31,16 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `20,86 / 31,05 ms` (`193/200` amostras válidas)
- Frame Wall p50 / p95: `20,13 / 41,27 ms`
- Folhas desenhadas p50: `1.097.688` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `6.248.121` | Draw Calls p50: `6` | Pico próprio: `9,36 MiB` | Fila mín./máx.: `0 / 29`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 28,47 / 32,24 | 37 | 28,05 / 30,22 | 28,35 / 52,52 | 1.525.303 | 0 | 24 / 29 |
| Retreat | 40 | 40 | 27,84 / 31,05 | 39 | 28,19 / 33,28 | 27,79 / 51,18 | 1.525.303 | 0 | 20 / 24 |
| ChunkBorderCrossing | 40 | 40 | 19,18 / 32,48 | 40 | 18,69 / 28,13 | 18,92 / 31,89 | 1.059.490 | 0 | 11 / 20 |
| Turn360 | 40 | 40 | 14,24 / 29,37 | 37 | 13,49 / 31,45 | 14,42 / 34,54 | 641.506 | 0 | 5 / 10 |
| Teleport | 40 | 40 | 12,72 / 28,76 | 40 | 12,51 / 25,90 | 12,64 / 15,76 | 770.097 | 0 | 0 / 0 |
