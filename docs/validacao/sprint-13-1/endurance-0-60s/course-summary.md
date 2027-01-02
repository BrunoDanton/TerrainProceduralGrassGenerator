# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2189,1 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `12876` quadros
- CPU FrameTiming p50 / p95: `4,68 / 8,21 ms` (`12876/12876` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `4,43 / 5,40 ms` (`11084/12876` válidas; rejeitadas=`1792` [no_sample=`0`, non_finite=`0`, non_positive=`1791`, above_max=`1`])
- Frame Wall p50 / p95: `4,54 / 9,54 ms`
- Folhas desenhadas p50: `589.070` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.116.657` | Draw Calls p50: `28` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 97`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/12876` | GC_frame_avg=`8154 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`76` -> fila_final=`0` | quadros=`79/1200` | tempo=`457,7 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 2600 | 2600 | 4,73 / 8,76 | 1924 | 4,13 / 4,33 | 4,48 / 10,40 | 591.123 | 0 | 0 / 97 |
| Retreat | 2596 | 2596 | 4,82 / 8,14 | 2321 | 4,71 / 5,61 | 4,81 / 9,94 | 680.757 | 0 | 4 / 95 |
| ChunkBorderCrossing | 2560 | 2560 | 4,70 / 6,96 | 2391 | 4,63 / 5,56 | 4,63 / 9,32 | 575.450 | 0 | 41 / 88 |
| Turn360 | 2560 | 2560 | 4,62 / 6,58 | 2433 | 4,54 / 5,29 | 4,73 / 8,28 | 555.282 | 0 | 10 / 58 |
| Teleport | 2560 | 2560 | 2,33 / 5,26 | 2015 | 0,86 / 5,06 | 2,16 / 5,31 | 181.862 | 0 | 48 / 91 |
