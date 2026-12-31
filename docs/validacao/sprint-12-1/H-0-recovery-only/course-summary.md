# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2338,3 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,59 / 5,85 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,57 / 5,84 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,53 / 5,94 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_interactors=`1` | trail_dispatches=`33/100` | trail_recovery_frames=`99` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,60 / 5,82 | 20 | 5,56 / 5,79 | 5,54 / 5,90 | 790.896 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,53 / 5,93 | 20 | 5,51 / 5,90 | 5,58 / 5,94 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,59 / 5,76 | 20 | 5,57 / 5,76 | 5,51 / 5,82 | 790.896 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,60 / 5,84 | 20 | 5,57 / 5,84 | 5,52 / 5,90 | 790.896 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,53 / 5,82 | 20 | 5,58 / 5,78 | 5,51 / 5,98 | 790.896 | 0 | 0 / 0 |
