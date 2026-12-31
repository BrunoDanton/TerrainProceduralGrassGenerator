# Validação — Sprint 10 e Sprint 10.1: Streaming Assíncrono com Jobs + Burst e Substituição Atômica (`#15`)

> **Objetivo:** Integrar os resultados assíncronos de `GrassParallelSampler` + `TerrainNativeSnapshot` ao `GrassStreamingManager` usando o token de geração existente, descartando respostas obsoletas após teletransporte ou edição, mantendo o chunk anterior visível até o substituto estar pronto, eliminando picos de CPU P95 na thread principal (`0/200` quadros > `16,67 ms`), validando edição no centro/borda/canto de 4 chunks e executando o protocolo de **1 volta de aquecimento + 5 voltas medidas** + **benchmark A/B Síncrono vs. Assíncrono em Full HD**.

---

## 1. Implementação e Consolidação (Sprint 10 + Sprint 10.1)

### 1.1. Pool persistente + ordenação Burst nas worker threads ([`GrassNativeSamplingJob.cs`](../../../Assets/Scripts/GrassNativeSamplingJob.cs))
- `GrassAsyncSampleRequest`: `readonly struct` com `Slot` interno versionado por `ulong Revision` (proteção contra cancelamento duplicado, cancelamento pós-conclusão e referências antigas após reuso).
- **Pool de buffers nativos `Allocator.Persistent`** (`MaxPooledOutputBuffers = 8`): elimina a expiração de 4 frames do `Allocator.TempJob`, eliminando cancelamentos forçados, bloqueios de sincronização e retrabalho quando a etapa de upload está ocupada.
- **`GrassSortBySpeciesAndLodJob` (`[BurstCompile]`):** move a ordenação por `(BladeTypeIndex, LodPriority01)` para as worker threads, removendo o sort da thread principal.

### 1.2. Streaming assíncrono estabilizado ([`GrassStreamingManager.cs`](../../../Assets/Scripts/GrassStreamingManager.cs), [`GrassGenerationController.cs`](../../../Assets/Scripts/GrassGenerationController.cs))
- **Orçamento de CPU rigoroso:** adoção limitada a `1` chunk concluído por quadro respeitando `maxMs`, com cálculo dinâmico de tamanho via `UnsafeUtility.SizeOf<NativeGrassBladeSample>()`.
- **Preservação de jobs válidos em edições regionais:** `UpdateStreaming` valida apenas `GenerationToken` e `ProfileVersion` global; `InvalidateRegion` cancela espacialmente apenas jobs que intersectam a região editada (expandida por `LeafDispersion` para chunks e por halo de `2` texels para atualização do `TerrainNativeSnapshot`), preservando jobs em regiões distantes.
- **Substituição atômica + correção de `sub.NeedsRefresh = false`:** chunks/subcélulas residentes permanecem visíveis até o commit atômico do substituto; subcélulas que ficam `ConfirmedEmpty` limpam `NeedsRefresh = false`, impedindo regeneração infinita.
- **Buffer circular fixo (`4.096` amostras = `16 KiB`) + 4 estágios de latência:** `Queue` (descoberta → agendamento), `Sampling` (agendamento → conclusão), `Upload` (adoção → commit GPU) e `Visibility` (descoberta → pronto para renderização).

---

## 2. Benchmark Controlado A/B em Development Build Full HD (`1920 × 1080`, `CampoMultibioma`, `Both9Bands`, RTX 5060, D3D12)

Dados brutos: [`ab-fullhd/sync/course-summary.md`](./ab-fullhd/sync/course-summary.md) | [`ab-fullhd/async-burst/course-summary.md`](./ab-fullhd/async-burst/course-summary.md)

| Indicador | Meta Sprint 10.1 | Sprint 10 (antes) | A/B Síncrono (`-asyncStreaming 0`) | **A/B Assíncrono Jobs + Burst (`-asyncStreaming 1`)** | Ganho vs. Síncrono |
|---|---:|---:|---:|---:|---:|
| Estabilização inicial (`fila = 0`) | — | `85` q (`3.564 ms`) | `334` q (`3.352 ms`) | **`87` q (`1.823 ms`)** | **`1,84×` mais rápido** (`3,84×` menos quadros) |
| **CPU P50 / P95** | `≤ 12 ms` | `5,10 / 22,09 ms` | `4,80 / 12,69 ms` | **`4,82 / 7,95 ms`** | **`-37,4%` no P95** (`-64,0%` vs. Sprint 10) |
| **GPU P50 / P95** | `≤ 6 ms` | `4,66 / 5,48 ms` | `4,42 / 5,31 ms` | **`4,54 / 5,35 ms`** | Empate (`+0,04 ms`) |
| **Frame Wall P50 / P95** | `≤ 16,67 ms` | `4,96 / 23,70 ms` | `4,67 / 14,09 ms` | **`4,63 / 10,14 ms`** | **`-28,0%` no P95** (`-57,2%` vs. Sprint 10) |
| **Quadros > `16,67 ms` (60 FPS)** | `≤ 5%` | `22/200` (`11,0%`) | `9/200` (`4,5%`) | **`0/200` (`0,0%`)** | **`100%` dos quadros dentro de 60 FPS** |
| Folhas desenhadas P50 | — | `583.349` | `560.233` | **`588.459`** | `+5,0%` |
| Quadros sem vegetação | `0` | `0` | `0` | **`0`** | `0` |
| Pico de memória própria | — | `4,95 MiB` | `5,44 MiB` | **`4,95 MiB`** | `-9,0%` |

---

## 3. Protocolo de 1 Volta de Aquecimento + 5 Voltas Medidas (`CampoMultibioma`)

Relatório completo e CSV bruto (com `queue_p95_ms`, `sampling_p95_ms`, `upload_p95_ms` e `e2e_p95_ms`): [`multi-lap-report.md`](./multi-lap-report.md) | [`multi-lap-streaming.csv`](./multi-lap-streaming.csv)

| Volta | Tipo | Fila máx. | Chunks residentes | Memória própria (MiB) | Blocos GPU | Build CPU P95 (ms) |
|---:|---|---:|---:|---:|---:|---:|
| `0` | Aquecimento | `64` | `56` | `4,95` | `1` | `6,63` |
| `1` | Medida #1 | `55` | **`56`** | **`8,96`** | `2` | `6,40` |
| `2` | Medida #2 | `55` | **`56`** | **`8,96`** | `2` | `5,81` |
| `3` | Medida #3 | `55` | **`56`** | **`8,96`** | `2` | `4,33` |
| `4` | Medida #4 | `54` | **`56`** | **`8,96`** | `2` | `4,04` |
| `5` | Medida #5 | `53` | **`56`** | **`8,96`** | `2` | `4,15` |

- **Memória 100% estabilizada** nas 5 voltas medidas (`8,96 MiB` constantes, **`0,00 MiB` de variação**, dentro do orçamento de `256 MiB`).
- **`Build CPU P95`** reduzido em **65%** no Editor (`12,26 → 4,04–4,33 ms`), e **`CPU P95 = 7,95 ms`** na Development Build com Burst AOT.

---

## 4. Testes Automatizados (CI 100% Verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados |
|---|---:|---:|---:|---:|
| EditMode (com GPU) | 94 | **94** | 0 | 0 |
| PlayMode | 21 | **21** | 0 | 0 |
| **Total** | **115** | **115** | **0** | **0** |

Novos testes adicionados na Sprint 10 + 10.1:
- `Sprint09_RequestPool_DuplicateCancel_CancelAfterComplete_AndStaleReferenceGuard` (`EditMode`)
- `Sprint10_AsyncStreaming_EditCenterBorderCorner_NoDuplicates_NoStale_AtomicSwap` (`EditMode`)
- `Sprint10_1_EmptySubcellNoInfiniteLoop_DistantJobsPreserved_LimitedUploadAndConsecutiveTeleports` (`EditMode`): valida `sub.NeedsRefresh = false` em 120 quadros parados após esvaziamento, preservação de jobs distantes durante edição regional, upload limitado (`64 KiB/quadro`), teletransportes consecutivos e buffer circular de `4.096` amostras.
- `Sprint10_PlayMode_AsyncStreaming_TeleportDiscard_AndMultiLapStability` (`PlayMode`)
