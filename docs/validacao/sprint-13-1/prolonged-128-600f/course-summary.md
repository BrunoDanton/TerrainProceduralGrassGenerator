# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `183` quadros (`2432,8 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `600` quadros
- CPU FrameTiming p50 / p95: `6,71 / 7,83 ms` (`600/600` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `6,63 / 7,55 ms` (`567/600` amostras válidas)
- Frame Wall p50 / p95: `6,60 / 8,31 ms`
- Folhas desenhadas p50: `616.622` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.351.609` | Draw Calls p50: `29` | Pico próprio: `4,99 MiB` | Fila mín./máx.: `0 / 89`
- Interação & Rastros: max_live=`16` | max_compute=`128` | max_active_tiles=`248/256` | trail_dispatches=`180/600` | trail_recovery_frames=`0` | GC_frame_avg=`9176 B/frame` | validação=`VÁLIDA`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 120 | 120 | 6,85 / 7,89 | 115 | 6,67 / 7,27 | 6,69 / 11,11 | 663.195 | 0 | 0 / 15 |
| Retreat | 120 | 120 | 7,31 / 8,18 | 117 | 7,13 / 7,79 | 7,24 / 11,22 | 709.182 | 0 | 0 / 14 |
| ChunkBorderCrossing | 120 | 120 | 6,71 / 7,67 | 118 | 6,64 / 6,92 | 6,65 / 8,08 | 608.027 | 0 | 0 / 52 |
| Turn360 | 120 | 120 | 6,54 / 7,71 | 119 | 6,51 / 7,64 | 6,72 / 7,82 | 570.208 | 0 | 0 / 30 |
| Teleport | 120 | 120 | 2,50 / 7,22 | 98 | 0,90 / 1,18 | 2,48 / 5,33 | 181.862 | 0 | 0 / 89 |
