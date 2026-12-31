# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2575,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `100` quadros
- CPU FrameTiming p50 / p95: `7,53 / 7,75 ms` (`100/100` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `7,49 / 7,67 ms` (`100/100` amostras válidas)
- Frame Wall p50 / p95: `7,52 / 7,83 ms`
- Folhas desenhadas p50: `790.896` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.665.769` | Draw Calls p50: `30` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 0`
- Interação & Rastros: max_interactors=`16` | trail_dispatches=`45/100` | trail_recovery_frames=`0` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 20 | 20 | 7,54 / 7,74 | 20 | 7,49 / 7,68 | 7,50 / 7,83 | 790.896 | 0 | 0 / 0 |
| Retreat | 20 | 20 | 7,52 / 7,73 | 20 | 7,50 / 7,64 | 7,54 / 7,72 | 790.896 | 0 | 0 / 0 |
| ChunkBorderCrossing | 20 | 20 | 7,56 / 7,72 | 20 | 7,50 / 7,66 | 7,54 / 7,71 | 790.896 | 0 | 0 / 0 |
| Turn360 | 20 | 20 | 7,53 / 7,73 | 20 | 7,47 / 7,65 | 7,50 / 7,83 | 790.896 | 0 | 0 / 0 |
| Teleport | 20 | 20 | 7,52 / 7,75 | 20 | 7,48 / 7,67 | 7,52 / 7,67 | 790.896 | 0 | 0 / 0 |
