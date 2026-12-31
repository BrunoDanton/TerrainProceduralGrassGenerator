# Validação — Sprint 10: Streaming Assíncrono com Jobs + Burst e Substituição Atômica (`#15`)

> **Objetivo:** Integrar os resultados assíncronos de `GrassParallelSampler` + `TerrainNativeSnapshot` ao `GrassStreamingManager` usando o token de geração existente, descartando respostas obsoletas após teletransporte ou edição, mantendo o chunk anterior visível até o substituto estar pronto, validando edição no centro/borda/canto de 4 chunks durante carregamento e executando o protocolo de **1 volta de aquecimento + 5 voltas medidas**.

---

## 1. Implementação e Correções de Regressão

### 1.1. Proteção definitiva contra devolução duplicada ao pool (fechamento da Sprint 09)
- [`GrassNativeSamplingJob.cs`](../../../Assets/Scripts/GrassNativeSamplingJob.cs): `GrassAsyncSampleRequest` convertido em `readonly struct` com `Slot` interno versionado por `ulong Revision` (`IsDisposed => State == null || State.Revision != _revision || State.Owner == null`) e remoção verificada em `_inFlight` antes do `Push` ao `_requestPool`.
- Coberto pelo novo teste `Sprint09_RequestPool_DuplicateCancel_CancelAfterComplete_AndStaleReferenceGuard` (cancelamento duplicado, cancelamento após conclusão, conclusão após cancelamento, reutilização simultânea e referência antiga após reuso).

### 1.2. Streaming assíncrono não bloqueante e substituição atômica ([`GrassStreamingManager.cs`](../../../Assets/Scripts/GrassStreamingManager.cs), [`GrassGenerationController.cs`](../../../Assets/Scripts/GrassGenerationController.cs))
- **Pipeline assíncrono:** `ConfigureAsyncBurst(bladeTypes, enableAsyncBurst, maxConcurrentJobs = 4, maxTempNativeBudgetBytes = 8 MiB)` agenda até `4` jobs Burst simultâneos respeitando orçamento nativo temporário e limite de vida `MaxTempJobAgeFrames = 2` (sempre `< 4` frames do `Allocator.TempJob`).
- **Descarte imediato de obsoletos:** a cada quadro, jobs em voo são validados contra `GenerationToken` (teletransporte/reset), `TerrainNativeSnapshot.DataVersion` (edições regionais) e `unloadRadius`; qualquer job obsoleto é cancelado via `CancelRequestSafely` (`DiscardedStaleJobCount++`).
- **Substituição atômica sem lacuna visual:** `InvalidateRegion(worldBounds)` atualiza regionalmente o `TerrainNativeSnapshot`, cancela jobs obsoletos que intersectam a região e marca `NeedsRefresh = true` nos chunks/subcélulas residentes — **mantendo o chunk anterior visível** até que o substituto conclua o upload e faça a troca atômica em `StepIncrementalUpload`.
- **Telemetria ponta a ponta:** mede `Stopwatch` da solicitação até o `CommitReservedChunk` (`GetEndToEndLatencyPercentiles(out p50, out p95)`).
- **Fallback síncrono preservado:** `_useAsyncBurstStreaming` configurável no Inspector ([`TerrainGrassGeneratorEditor.cs`](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs)); se desligado ou indisponível, o caminho incremental síncrono permanece 100% funcional.

---

## 2. Protocolo de 1 Volta de Aquecimento + 5 Voltas Medidas (`CampoMultibioma`)

Relatório completo e CSV bruto: [`multi-lap-report.md`](./multi-lap-report.md) | [`multi-lap-streaming.csv`](./multi-lap-streaming.csv)

| Volta | Tipo | Fila máx. | Passos p/ drenar | Chunks residentes | Memória própria (MiB) | Blocos GPU | Jobs Burst | Latência ponta a ponta P50 / P95 (ms) |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| `0` | Aquecimento | `63` | `34` | **`56`** | **`8,94`** | `2` | `98` | `14,91 / 20,80` |
| `1` | Medida #1 | `53` | `27` | **`56`** | **`8,94`** | `2` | `93` | `11,81 / 20,38` |
| `2` | Medida #2 | `48` | `24` | **`56`** | **`8,94`** | `2` | `84` | `13,46 / 19,58` |
| `3` | Medida #3 | `51` | `34` | **`56`** | **`8,94`** | `2` | `94` | `14,61 / 20,48` |
| `4` | Medida #4 | `50` | `30` | **`56`** | **`8,96`** | `2` | `89` | `13,75 / 19,52` |
| `5` | Medida #5 | `52` | `25` | **`56`** | **`8,96`** | `2` | `88` | `13,80 / 20,27` |

- **Memória estabilizada** após aquecimento (`8,94–8,96 MiB`, variação de `0,02 MiB`, dentro do orçamento de `256 MiB`).
- **Zero duplicatas** (`56` chunks residentes e `2` blocos GPU reutilizados em todas as 6 voltas).

---

## 3. Benchmark Development Build Full HD (`1920 × 1080`, `CampoMultibioma`, `Both9Bands`, RTX 5060)

Relatório completo: [`devbuild-fullhd/course-summary.md`](./devbuild-fullhd/course-summary.md)

| Métrica | Resultado Sprint 10 |
|---|---:|
| Estabilização inicial (`fila = 0`) | **`85` quadros** (`3.564 ms`, `3,9×` menos quadros que `332` anteriores) |
| GPU p50 / p95 | **`4,66 / 5,48 ms`** (`184/200` válidas) |
| CPU p50 / p95 | `5,10 / 22,09 ms` (`200/200` válidas) |
| Frame Wall p50 / p95 (Turn360 / Teleport) | **`4,75 / 5,34 ms`** (Turn360) · **`4,72 / 15,96 ms`** (Teleport) |
| Folhas desenhadas p50 | `583.349` (`0` quadros vazios) |
| Draw Calls p50 | `21` |
| Pico de memória própria | **`4,95 MiB`** |

> **Observação registrada:** nos trechos `Approach` e `Retreat`, a adoção/ordenação de múltiplos jobs concluídos no mesmo quadro elevou o `CPU p95` pontual para `22–30 ms` (embora `p50` permaneça em `5,10 ms` e `Teleport p95` em `15,96 ms`). Limitar a adoção a `1` job concluído por quadro (ou mover `SortSamplesBySpeciesAndLodPriority` para o Burst job) é um refinamento direto para reduzir esse pico abaixo de `16,67 ms`.

---

## 4. Testes Automatizados (CI 100% Verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados |
|---|---:|---:|---:|---:|
| EditMode (com GPU) | 93 | **93** | 0 | 0 |
| PlayMode | 21 | **21** | 0 | 0 |
| **Total** | **114** | **114** | **0** | **0** |

Novos testes adicionados:
- `Sprint09_RequestPool_DuplicateCancel_CancelAfterComplete_AndStaleReferenceGuard` (`EditMode`)
- `Sprint10_AsyncStreaming_EditCenterBorderCorner_NoDuplicates_NoStale_AtomicSwap` (`EditMode`): edição no centro (`1` chunk), borda (`2` chunks) e canto de `4` chunks durante carregamento, provando substituição atômica sem buraco, zero duplicatas, zero regeneração fora da área e descarte de jobs obsoletos.
- `Sprint10_PlayMode_AsyncStreaming_TeleportDiscard_AndMultiLapStability` (`PlayMode`): teletransporte descartando token antigo + estabilidade de memória multi-volta em runtime.
