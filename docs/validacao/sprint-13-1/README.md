# Relatório de Validação — Sprint 13.1 · Integridade Espacial e Escalabilidade (`#20`)

## 1. Resumo das Correções da Sprint 13.1

| Pendência da revisão | Solução implementada | Resultado |
|---|---|---|
| Limite de 16 interatores/tile com descarte silencioso | Lista compacta dinâmica via prefix sum 2-pass (`TileIndexBufferCapacity = 16.384`, `64 KiB` GPU) + telemetria (`OverflowTileCount`, `DiscardedTileInteractorReferences`, `MaxInteractorsInSingleTile`, `UniqueProcessedInteractorCount`) | **`0` descartes silenciosos** com 128 objetos concentrados em 1 único tile ou em 4 tiles |
| Histórico compartilhado entre múltiplos terrenos | `_perMapHistory` independente por `GrassTrailMapSystem` (indexado por `GetInstanceID()`) | Travessias nos dois sentidos e ordem invertida idênticas (`0` descontinuidades) |
| Rastros retroativos após desativação / saída da seleção | Pruning automático de interatores ausentes + `ResetPositionHistory()` em `ClearTrails()` e `SetInteractionTrailsEnabled(false)` | **`0` rastros retroativos** após deslocar 8 m inativo |
| Máscaras individuais por chunk (CPU + GPU Compute Culling) | `_GrassChunkInteractorMasks` (`GraphicsBuffer` 1:1 por comando) preenchido na CPU e em `GrassGpuCulling.compute`, lido por `GetCommandID(0)` em `GrassIndirectURP.shader` com bit 21 (`NoInteraction`) e bit 20 (`TrailOnly`) | Paridade CPU/GPU + redução de **`-0,70 ms` GPU p50** com 128 objetos (`7,08 → 6,38 ms`) |
| Expansão artificial de tiles em oscilações sub-tile | Expiração em coordenadas mundiais fixas (`WorldTileKey`) projetadas para a grade local 16×16 | `4` objetos reduziram pico de tiles para `36/256`; oscilações sub-tile mantêm tiles estáveis |
| Versionamento específico `HeightVersion` | `GrassStreamingManager.CurrentHeightmapVersion` (`_nativeSnapshot.HeightVersion`) + `InvalidateTerrainRegion(bounds, kind)` | Pinturas de alphamap/densidade não reconstroem heightmap (`0` rebuilds extras) |
| Testes automatizados | `+7` novos testes Edit Mode (`113` Edit Mode + `23` Play Mode) | **`136/136` aprovados** (`0` falhas, `0` ignorados) |

---

## 2. Benchmarks Full HD — Completude (`4`, `16`, `128`), Resoluções (`256²/512²/1024²`) e Teste Prolongado (`600` quadros)

Executados na Development Build `Builds/DevBuild/TerrainGrassFullHD.exe` em `CampoMultibioma` (`1920 × 1080`, Direct3D 12, NVIDIA GeForce RTX 5060, streaming Async Burst, `0` quadros com `0` folhas em todas as rodadas):

### 2.1 Escala de objetos (`4`, `16`, `128` objetos na arquitetura Sprint 13.1)

| Cenário | Quadros | Objetos (`live`/`compute`) | `max_active_tiles` | `CPU p50 / p95` | `GPU p50 / p95` | `Wall p95 / p99` | `> 16,67 ms` | Memória própria | GC médio/frame |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **4 objetos** ([CSV](bench-4/course-frames.csv)) | 200 | `4 / 4` | `36 / 256` | `5,53 / 7,66 ms` | `5,40 / 6,46 ms` | `9,82 / 11,64 ms` | `0` (`0,0%`) | `4,99 → 4,99 MiB` | `9.008 B` |
| **16 objetos** ([CSV](bench-16/course-frames.csv)) | 200 | `16 / 16` | `96 / 256` | `6,57 / 7,89 ms` | `6,33 / 7,61 ms` | `10,82 / 12,65 ms` | `0` (`0,0%`) | `4,99 → 4,99 MiB` | `8.956 B` |
| **128 objetos (S13.1)** ([CSV](bench-128-s13-1/course-frames.csv)) | 200 | `16 / 128` | `233 / 256` | `6,63 / 7,81 ms` | **`6,38 / 7,60 ms`** | **`10,81 / 12,79 ms`** | **`0` (`0,0%`)** | `4,99 → 4,99 MiB` | `8.928 B` |

### 2.2 Comparativo de resoluções do mapa GPU (`32` objetos móveis, `128 m × 128 m`)

| Resolução | Texturas ping-pong (+ buffers) | `max_active_tiles` | `CPU p50 / p95` | `GPU p50 / p95` | `Wall p95 / p99` | `> 16,67 ms` |
|---|---:|---:|---:|---:|---:|---:|
| **`256 × 256`** ([CSV](res-256-32obj/course-frames.csv)) | `1,00 MiB` (`+75 KiB`) | `97 / 256` | `6,52 / 7,62 ms` | `6,34 / 7,40 ms` | `10,61 / 12,96 ms` | `1` (`0,5%`) |
| **`512 × 512`** ([CSV](res-512-32obj/course-frames.csv)) | `4,00 MiB` (`+75 KiB`) | `95 / 256` | `6,57 / 7,70 ms` | `6,40 / 7,47 ms` | `10,75 / 12,77 ms` | `1` (`0,5%`) |
| **`1024 × 1024`** ([CSV](res-1024-32obj/course-frames.csv)) | `16,00 MiB` (`+75 KiB`) | `95 / 256` | `6,59 / 7,71 ms` | `6,43 / 7,50 ms` | `10,64 / 13,08 ms` | `0` (`0,0%`) |

### 2.3 Teste prolongado (`600` quadros com `128` objetos móveis)

| Indicador | Resultado ([CSV](prolonged-128-600f/course-frames.csv)) | Meta |
|---|---:|---:|
| Quadros medidos | `600` (`567` amostras GPU válidas) | — |
| `CPU p50 / p95` | `6,71 / 7,83 ms` | ≤ `16,67 ms` |
| `GPU p50 / p95` | `6,63 / 7,55 ms` | ≤ `16,67 ms` |
| `Frame Wall p95 / p99` | **`8,31 / 12,98 ms`** | ≤ `16,67 ms` |
| Quadros acima de `16,67 ms` | **`1 / 600` (`0,17%`)** | ≤ `1%` |
| Memória própria (início → fim) | **`4,99 MiB → 4,99 MiB` (`0,00 MiB` crescimento)** | `0` crescimento |
| Quadros com 0 folhas | **`0 / 600`** | `0` |

---

## 3. Novos Testes Automatizados (`136/136` aprovados)

- `Sprint13_1_Concentrated128Interactors_SingleTileAndFourTiles_ZeroSilentDiscard`
- `Sprint13_1_MultiTerrainIndependentHistory_BothDirectionsAndReversedOrder`
- `Sprint13_1_DeactivationAnd8mMove_ZeroRetroactiveTrail`
- `Sprint13_1_HeightVersionOnly_DensityAndAlphamapPaintDoNotRebuildHeightmap`
- `Sprint13_1_SubTileCameraOscillation_NoArtificialTileExpansion`
- `Sprint13_1_MovingTrajectory_90And165FpsAndVariableDt`
- `Sprint13_1_PerChunkInteractorMask_CpuVsGpuComputeEquivalence`
