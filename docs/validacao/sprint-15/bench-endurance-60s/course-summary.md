# Resumo do Percurso de Validação
- Cena: `CampoMultibioma` | Regime LOD: `SceneDefault`
- Unity: `6000.3.9f1` | Build: `Development` | API: `Direct3D12`
- GPU: `NVIDIA GeForce RTX 5060` | Resolução: `1920x1080` | Estabilização inicial: `184` quadros (`2385,0 ms`, fila ao iniciar: `0`) | Aquecimento: `20` quadros | Medidos: `11353` quadros
- CPU FrameTiming p50 / p95: `5,41 / 8,85 ms` (`11353/11353` amostras válidas)
- GPU FrameTiming p50 / p95 (sem ReadPixels): `5,17 / 6,23 ms` (`9982/11353` válidas; rejeitadas=`1371` [no_sample=`0`, non_finite=`0`, non_positive=`1370`, above_max=`1`])
- Frame Wall p50 / p95: `5,27 / 10,41 ms`
- Folhas desenhadas p50: `588.468` | Quadros com 0 folhas: `0` | Triângulos estimados p50: `2.116.581` | Draw Calls p50: `27` | Pico próprio: `9,00 MiB` | Fila mín./máx.: `0 / 97`
- Interação & Rastros: max_live=`0` | max_compute=`0` | max_unique_proc=`0` | max_per_tile=`0` | overflow_tiles=`0` | discarded_refs=`0` | max_active_tiles=`0/256` | trail_dispatches=`0/11353` | GC_frame_avg=`8200 B/frame` | validação=`VÁLIDA`
- Drenagem estacionária pós-percurso: fila_inicial=`24` -> fila_final=`0` | quadros=`24/1200` | tempo=`125,2 ms` | concluída=`SIM`

## Quebra por trecho
| Trecho | Quadros | CPU válidas | CPU p50 / p95 (ms) | GPU válidas | GPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Folhas p50 | Quadros 0 folhas | Fila mín./máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Approach | 2280 | 2280 | 5,35 / 9,49 | 1813 | 4,80 / 5,22 | 5,20 / 11,20 | 591.123 | 0 | 0 / 97 |
| Retreat | 2280 | 2280 | 5,68 / 8,68 | 2109 | 5,47 / 6,45 | 5,58 / 10,85 | 679.341 | 0 | 4 / 95 |
| ChunkBorderCrossing | 2280 | 2280 | 5,53 / 7,55 | 2171 | 5,37 / 6,31 | 5,39 / 10,06 | 575.371 | 0 | 41 / 89 |
| Turn360 | 2273 | 2273 | 5,38 / 7,70 | 2183 | 5,32 / 6,27 | 5,50 / 9,40 | 554.282 | 0 | 10 / 59 |
| Teleport | 2240 | 2240 | 2,55 / 6,01 | 1706 | 0,87 / 5,97 | 2,36 / 5,77 | 181.862 | 0 | 48 / 91 |
