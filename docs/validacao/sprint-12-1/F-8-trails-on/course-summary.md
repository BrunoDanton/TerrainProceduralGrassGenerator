# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2427,4 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `6,25 / 6,44 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,22 / 6,40 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `6,19 / 6,52 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_interactors=`8` | trail_dispatches=`37/100` | trail_recovery_frames=`0` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 6,26 / 6,47 | 20 | 6,22 / 6,40 | 6,19 / 6,55 | 790.896 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 6,25 / 6,44 | 20 | 6,20 / 6,39 | 6,23 / 6,56 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 6,28 / 6,41 | 20 | 6,26 / 6,39 | 6,19 / 6,40 | 790.896 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 6,25 / 6,41 | 20 | 6,22 / 6,35 | 6,11 / 6,42 | 790.896 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 6,24 / 6,37 | 20 | 6,21 / 6,28 | 6,13 / 6,45 | 790.896 | 0 | 0 / 0 |
