# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2297,7 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `5,42 / 5,70 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,42 / 5,62 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `5,39 / 5,83 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_interactors=`0` | trail_dispatches=`0/100` | trail_recovery_frames=`0` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 5,42 / 5,82 | 20 | 5,40 / 5,76 | 5,44 / 5,87 | 790.896 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 5,43 / 5,62 | 20 | 5,41 / 5,58 | 5,40 / 5,56 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 5,41 / 5,82 | 20 | 5,43 / 5,78 | 5,39 / 5,83 | 790.896 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 5,41 / 5,53 | 20 | 5,42 / 5,53 | 5,31 / 5,60 | 790.896 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 5,35 / 5,61 | 20 | 5,37 / 5,62 | 5,36 / 5,78 | 790.896 | 0 | 0 / 0 |
