# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `85` quadros (`3564,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `5,10 / 22,09 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,66 / 5,48 ms` (`184/200` amostras válidas)
- Frame Wall p50 / p95: `4,96 / 23,70 ms`
- Folhas desenhadas p50: `583.349` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.118.672` | Draw Calls p50: `21` | Pico próprio: `4,95 MiB` | Fila mín./máx.: `0 / 39`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 4,99 / 24,62 | 38 | 4,84 / 5,55 | 5,07 / 25,10 | 589.921 | 0 | 0 / 4 |
| Retreat | 40 | 40 | 5,37 / 30,56 | 39 | 5,02 / 5,88 | 5,17 / 31,67 | 675.145 | 0 | 0 / 3 |
| ChunkBorderCrossing | 40 | 40 | 5,24 / 20,63 | 36 | 4,65 / 5,34 | 4,86 / 23,95 | 552.001 | 0 | 0 / 11 |
| Turn360 | 40 | 40 | 4,68 / 7,46 | 39 | 4,66 / 5,33 | 4,75 / 5,34 | 528.074 | 0 | 0 / 2 |
| Teleport | 40 | 40 | 4,96 / 15,11 | 32 | 1,01 / 4,95 | 4,72 / 15,96 | 181.862 | 0 | 0 / 39 |
