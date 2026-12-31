# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2313,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,42 / 5,66 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,41 / 5,62 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,35 / 5,78 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_interactors=`0` | trail_dispatches=`0/100` | trail_recovery_frames=`0` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,44 / 5,79 | 20 | 5,42 / 5,62 | 5,41 / 5,68 | 790.896 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,38 / 5,62 | 20 | 5,36 / 5,59 | 5,35 / 5,65 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,27 / 5,76 | 20 | 5,17 / 5,74 | 5,34 / 5,78 | 790.896 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,38 / 5,62 | 20 | 5,30 / 5,62 | 5,31 / 5,57 | 790.896 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,36 / 5,62 | 20 | 5,41 / 5,61 | 5,32 / 5,70 | 790.896 | 0 | 0 / 0 |
