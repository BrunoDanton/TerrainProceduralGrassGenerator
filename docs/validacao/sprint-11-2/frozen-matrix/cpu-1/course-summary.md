# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `Both9Bands`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `330` quadros (`3307,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,15 / 5,85 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,15 / 5,81 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,10 / 5,91 ms`
- Folhas desenhadas p50: `759.685` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.468.041` | Draw Calls p50: `21` | Pico próprio: `5,44 MiB` | Fila mín./máx.: `0 / 0`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,15 / 5,41 | 20 | 5,15 / 5,40 | 5,14 / 5,69 | 759.685 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,16 / 5,77 | 20 | 5,15 / 5,50 | 5,07 / 5,90 | 759.685 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,10 / 5,85 | 20 | 5,07 / 5,83 | 5,09 / 5,71 | 759.685 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,09 / 5,85 | 20 | 5,04 / 5,83 | 5,08 / 5,92 | 759.685 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,10 / 5,87 | 20 | 5,16 / 5,80 | 5,09 / 5,77 | 759.685 | 0 | 0 / 0 |
