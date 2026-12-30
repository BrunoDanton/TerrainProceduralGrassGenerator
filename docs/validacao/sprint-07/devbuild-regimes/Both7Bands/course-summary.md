# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both7Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `300` quadros (fila ao iniciar: `12`) | Aquecimento: `20` quadros | Medidos: `200` quadros
- CPU FrameTiming p50 / p95: `10,09 / 18,65 ms` (`200/200` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `9,53 / 12,18 ms` (`184/200` amostras válidas)
- Frame Wall p50 / p95: `9,79 / 22,84 ms`
- Folhas desenhadas p50: `646.932` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.133.370` | Draw Calls p50: `20` | Pico próprio: `5,41 MiB` | Fila mín./máx.: `0 / 37`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 40 | 40 | 10,46 / 18,65 | 37 | 9,94 / 12,29 | 10,46 / 22,84 | 646.932 | 0 | 11 / 31 |
| Retreat | 40 | 40 | 10,61 / 25,52 | 37 | 10,48 / 12,18 | 10,90 / 27,63 | 680.759 | 0 | 12 / 31 |
| ChunkBorderCrossing | 40 | 40 | 10,94 / 19,79 | 39 | 10,65 / 12,66 | 10,71 / 17,84 | 626.779 | 0 | 5 / 16 |
| Turn360 | 40 | 40 | 9,52 / 13,83 | 37 | 9,19 / 11,24 | 9,40 / 18,12 | 559.200 | 0 | 0 / 7 |
| Teleport | 40 | 40 | 4,38 / 12,40 | 34 | 2,15 / 9,75 | 4,43 / 7,62 | 512.526 | 0 | 26 / 37 |
