# Validação — Sprint 09: Geração Assíncrona com Jobs + Burst e Snapshot Versionado (`#14`)

> **Objetivo:** Extrair de `TerrainDataProcessor` um snapshot nativo versionado com invalidação regional exata, prototipar o amostrador paralelo determinístico em Unity Jobs + Burst mantendo acesso a objetos Unity e upload GPU na thread principal com liberação segura de buffers, e comparar síncrono vs. paralelo por seed, espécie, posição, tempo, alocações GC e latência até visibilidade.

---

## 1. Arquitetura Implementada

### 1.1. Snapshot nativo versionado e invalidação regional ([`TerrainNativeSnapshot.cs`](../../../Assets/Scripts/TerrainNativeSnapshot.cs), [`TerrainDataProcessor.cs`](../../../Assets/Scripts/TerrainDataProcessor.cs))
- `TerrainNativeSnapshot` (`IDisposable`): extrai na thread principal `Heights`, `Normals`, `Alphamaps`, `AllowedLayerFlags`, `DensityMaskR` (canal único R) e `CellNoisePassMask` em `NativeArray` persistentes (`0,57 MiB` em `CampoMultibioma 256 × 256 m`).
- **Proteção explícita de concorrência:** `RegisterReaderDependency(JobHandle)` + `CompleteActiveReaders()` garantem que nenhuma escrita regional, realocação ou `Dispose()` ocorra enquanto houver jobs leitores em execução.
- Versionamento monotônico independente: `DataVersion` (avança em **todos** os tipos de edição, inclusive `DensityMaskEdit`), `HeightVersion`, `AlphamapVersion`, `DensityMaskVersion` e `ProfileVersion`.
- Invalidação regional com halo exato (`ComputeInvalidatedRegion` + `RefreshNativeSnapshotRegion`):
  - `HeightSculpt`: halo de `2` texels de heightmap (preserva normais por diferenças centrais nas bordas), patch regional `16 × 16 m` em **`1,828 ms`** com **`0` realocações**.
  - `AlphamapPaint`: halo de `1` texel bilinear.
  - `DensityMaskEdit`: atualização pontual apenas nos pixels alterados da máscara + incremento de `DensityMaskVersion` e `DataVersion`.
  - `GlobalProfileChange`: marca `IsGlobal = true` e invalida toda a grade de chunks.

### 1.2. Amostrador paralelo com Jobs + Burst ([`GrassNativeSamplingJob.cs`](../../../Assets/Scripts/GrassNativeSamplingJob.cs))
- `GrassCellSampleParallelJob` (`[BurstCompile(FloatPrecision.Standard, FloatMode.Default)]`, `IJobParallelFor`) + `GrassSortNativeSamplesJob` (ordenação canônica em Burst por `(SourceCellX, SourceCellZ, SourceAttemptIndex)` independente da ordem das worker threads).
- `GrassParallelSampler` (`IDisposable`):
  - Compila regras de espécie, afinidade de camadas e LUTs de altitude/inclinação (65 amostras) em `NativeArray` blittables.
  - Registra cada job leitor no `TerrainNativeSnapshot` via `RegisterReaderDependency(sortHandle)`.
  - Mantém acesso a objetos Unity e envio à GPU estritamente na thread principal.
  - **Prevenção estrita de vazamentos:** `CancelRequestSafely` e `Dispose()` sempre invocam `JobHandle.Complete()` antes de liberar qualquer `NativeList`/`NativeArray`.
  - **Fallback síncrono preservado:** se `UseBurstParallel == false`, snapshot indisponível ou exceção, delega automaticamente para `GrassDistributionSampler.AppendCellRangeProgressive`.

---

## 2. Benchmark Controlado Síncrono vs. Jobs + Burst (`CampoMultibioma`, `20` Execuções em Ordem Alternada)

Relatório completo e dados brutos: [`sync-vs-parallel-benchmark.md`](./sync-vs-parallel-benchmark.md) | [`sync-vs-parallel-raw.csv`](./sync-vs-parallel-raw.csv)

- **Protocolo:** buffers gerenciados pré-dimensionados (`220.000` slots), aquecimento completo em `256 × 256 m`, **`20` execuções independentes** em ordem alternada, validação explícita de `out bool usedBurst` (`20/20` válidas sem fallback silencioso) e medição real de alocações gerenciadas via `GC.GetAllocatedBytesForCurrentThread()`.
- **Tolerância de posição documentada antes do teste:** `5,0 mm` (`0,0050 m`).

| Região (chunks `32×32 m`) | Amostras | Burst válidas | Síncrono P50 / P95 (ms) | Burst P50 / P95 (ms) | Speedup (P50) | GC Alloc Burst (B) | Native Temp (KiB) | Divergências | Erro máx. |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `64 × 64 m` (`4` chunks) | `13.150` | `20/20` | `25,05 / 26,52` | **`4,01 / 4,56`** | **`6,25×`** | **`0 B`** | `2.304` | **`0`** | **`0,0005 mm`** |
| `128 × 128 m` (`16` chunks) | `49.835` | `20/20` | `96,88 / 98,81` | **`15,36 / 16,01`** | **`6,31×`** | **`0 B`** | `9.216` | **`0`** | **`0,0010 mm`** |
| `256 × 256 m` (`64` chunks) | `166.272` | `20/20` | `345,85 / 352,05` | **`53,02 / 54,14`** | **`6,52×`** | **`0 B`** | `36.864` | **`0`** | **`0,0038 mm`** |

- **Latência de amostragem + cópia de 1 chunk (`32 × 32 m`):** `4,872 / 5,071 ms` (síncrono P50/P95) → **`0,757 / 0,869 ms`** (Jobs + Burst P50/P95, **`6,43×` mais rápido**; latência ponta a ponta até a primeira renderização será medida na Sprint 10).
- **Paridade exata:** **`0` divergências em `166.272` amostras** (`0,0038 mm` de erro máximo, **1.300× abaixo** da tolerância documentada de `5,0 mm`).

---

## 3. Testes Automatizados (CI 100% Verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados |
|---|---:|---:|---:|---:|
| EditMode (com GPU) | 89 | **89** | 0 | 0 |
| PlayMode | 20 | **20** | 0 | 0 |
| **Total** | **109** | **109** | **0** | **0** |

Novos testes adicionados na Sprint 09:
- `Sprint09_TerrainNativeSnapshot_VersioningRegionalInvalidationAndZeroLeaks` (`EditMode`): valida versionamento, escultura regional, pintura, máscara de densidade, alteração global e `Dispose()` sem vazamentos.
- `Sprint09_BurstParallelSampler_ExactParityWithSync_MultiSeedHabitatAndFallback` (`EditMode`): valida 3 seeds (`42, 1337, 9001`), habitats de altitude/inclinação, `WorldMeters`, mapa de densidade, fallback síncrono explícito e cancelamento seguro em voo.
- `Sprint09_PlayMode_AsyncBurstJobs_ChunkVisibilityLatencyAndSafeDisposal` (`PlayMode`): valida agendamento assíncrono em worker threads entre quadros, latência de conclusão e `Dispose()` seguro de jobs em voo.
