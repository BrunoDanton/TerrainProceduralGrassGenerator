# Relatório de Validação — Sprint 08 / 08.1 (#12) · Instancing, Culling na GPU e Instrumentação Auditada

- **Módulo:** 4 · Otimização da renderização (encerra Épico [#10](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/10))
- **Issue:** [#12 — Sprint 08 · Comparar instancing e culling na GPU](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/12)
- **Data:** 30/12/2026 | **Base:** `519cd5a` | **Unity:** `6000.3.9f1` | **URP:** `17.3.0` | **API:** `Direct3D 12`
- **Hardware:** `AMD Ryzen 7 5700X` | `NVIDIA GeForce RTX 5060` | **Resolução do benchmark:** `1920 × 1080` (`TerrainGrassFullHD.exe`)

---

## 1. Arquitetura do GPU Compute Culling + Telemetria Assíncrona (Sprint 08.1)

- **Compute Shader ([GrassGpuCulling.compute](../../../Assets/Resources/GrassGpuCulling.compute)) e controlador ([GrassGpuCullingSystem.cs](../../../Assets/Scripts/GrassGpuCullingSystem.cs)):**
  - `CSClearCommands` + `CSCullAndCompact`: filtra distância (3D/XZ), frustum (6 planos + padding), oclusão opcional por relevo e seleção conservadora de LOD com histerese, compactando comandos visíveis via `InterlockedAdd` diretamente em `CommandBuffer` (`IndirectArguments | Structured`) e `ChunkTransformBuffer` — **zero readback síncrono por quadro**.
  - **Telemetria assíncrona via `AsyncGPUReadback` (`36 B`, 9 `uint`s):** separa `VisibleChunkCount`, `VisibleSliceCount`, `DrawnInstanceCount`, `EstimatedBlades` (por espécie real em `MeshArgs.w`), `SubmittedTriangleCount`, `ActiveCommands` e `TelemetryAgeFrames`, mantendo **`ResidentInstanceCount` estritamente separado de `LastDrawnInstanceCount`** em [GrassIndirectRenderer.cs](../../../Assets/Scripts/GrassIndirectRenderer.cs).
  - **Fallback automático:** validado para plataformas sem Compute Shaders (`ForceUnsupportedForTesting`).

---

## 2. Benchmark Full HD reexecutado com a nova telemetria (`1920 × 1080`, D3D12, RTX 5060, fila inicial = 0)

| Caminho de Renderização | GPU p50 / p95 (ms) | CPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Idle Wall p95 (`fila = 0`) | Folhas p50 | Triângulos p50 | Draw Calls p50 | Memória própria |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `ChunkMeshes` *(ref. Sprint 01, 95 m)* | `1,62 / 2,37` | `1,83 / 2,68` | `1,86 / 2,71` | — | `295.090` | `1.475.450` | `~105` | `4.100,12 MiB` |
| **`RenderMeshIndirect` (CPU Culling — padrão)** | **`3,67 / 4,61`** | **`4,20 / 13,70`** | **`4,16 / 13,67`** | **`4,53 ms`** | **`569.085`** | **`2.063.255`** | **`21`** | **`5,44 MiB`** |
| `RenderMeshIndirect` (GPU Compute Culling) | `3,70 / 4,54` | `4,67 / 12,68` | `4,64 / 14,20` | `5,37 ms` | **`569.085`** | **`2.063.255`** | `36` | `5,62 MiB` |
| `RenderMeshIndirect` (GPU Compute + Oclusão)* | `3,67 / 4,48` | `4,67 / 12,03` | `4,58 / 14,88` | `5,43 ms` | `565.528` | `2.063.255` | `36` | `5,62 MiB` |

> **Paridade numérica confirmada nos CSVs de Development Build:** `CPU Culling` e `GPU Compute Culling` reportam exatamente as mesmas **`569.085` folhas p50** e **`2.063.255` triângulos p50** (`0` quadros vazios). *A oclusão por heightmap registrou 35 quadros com 0 folhas reportadas em pontos atrás do relevo e permanece experimental/desativada.

- CSVs e resumos: [CPU Culling](devbuild-cpu-culling/course-summary.md) | [GPU Compute Culling](devbuild-gpu-culling/course-summary.md) | [GPU Compute + Oclusão](devbuild-gpu-culling-occl/course-summary.md)

---

## 3. Overdraw real isolado em hardware GPU (`CommandBuffer` explícito · EXATAMENTE 1 submissão)

A correção do `SettleStreamingOnly()` + `Graphics.ExecuteCommandBuffer()` eliminou o acúmulo de `Graphics.RenderMeshIndirect` do Editor e revelou os números reais de overdraw por pixel ([gpu-culling-and-overdraw-metrics.md](gpu-culling-and-overdraw-metrics.md)):

| Regime | Modo de Profundidade | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. | Pixels > 4× | Pixels > 8× |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | Potencial (sem terreno) | `95.014` | `4,58×` | `3×` | `12×` | `59×` | `37,0%` | `12,1%` |
| `Both9Bands` (Smooth ON) | Potencial (sem terreno) | `84.931` | **`3,64×`** (`-20,4%`) | **`3×`** | **`9×`** (`-25%`) | **`29×`** (`-50,8%`) | **`28,4%`** | **`6,1%`** (`-49,6%`) |
| `ReferenceNoLod` | **Com depth do terreno** | `95.014` | `4,58×` | `3×` | `12×` | `59×` | `37,0%` | `12,1%` |
| **`Both9Bands` (Smooth ON)** | **Com depth do terreno** | `84.931` | **`3,64×`** (**`-20,4%`**) | **`3×`** | **`9×`** | **`29×`** | **`28,4%`** | **`6,1%`** |

![Mapa de calor logarítmico de overdraw isolado (1 submissão): ReferenceNoLod vs Both9Bands](overdraw-real-gpu-comparison.png)

---

## 4. Paridade exata por identidade CPU vs. GPU Compute Culling (`0,000%` de divergência!)

Comparação sobre conjunto congelado de chunks residentes por **identidade exata `(Block, Layer, Species, LodBand, StartInstance, InstanceCount)`** e máscaras binárias de pixels:

| Cenário | `MissingVisiblePixels` | `ExtraVisiblePixels` | `ColorDifference` | `MissingByIdentity` | `ExtraByIdentity` | `LodBandMismatch` | `InstanceDelta` | `Active / Slots` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Câmera parada (campo aberto) | **`0,000%`** | **`0,000%`** | **`0,000%`** | **`0`** | **`0`** | **`0`** | **`0`** | `69 / 1.242` |
| Câmera rápida (deslocamento) | **`0,000%`** | **`0,000%`** | **`0,000%`** | **`0`** | **`0`** | **`0`** | **`0`** | `57 / 1.260` |
| Câmera elevada (`y + 28 m`) | **`0,000%`** | **`0,000%`** | **`0,000%`** | **`0`** | **`0`** | **`0`** | **`0`** | `87 / 1.242` |
| Atrás de relevo (paredão) | **`0,000%`** | **`0,000%`** | **`0,000%`** | **`0`** | **`0`** | **`0`** | **`0`** | `99 / 1.269` |

![Paridade pixel-a-pixel CPU vs GPU Culling em câmera elevada](cpu-vs-gpu-culling-elevated.png)

---

## 5. Escalabilidade: visibilidade fixa vs. visibilidade crescente (`256 / 1.024 / 4.096` chunks)

| Chunks residentes | Alcance (visibilidade) | CPU Culling (ms/q) | GPU Dispatch + Submit (ms/q) | Comandos ativos / Slots | Ganho CPU-side |
|---:|---:|---:|---:|---:|---|
| `256` | `250 m` (fixa) | `0,083 ms` | `0,018 ms` | `60 / 2.304` | **4,61×** |
| `1.024` | `250 m` (fixa) | `0,129 ms` | `0,022 ms` | `58 / 9.216` | **5,97×** |
| `4.096` | `250 m` (fixa) | `0,299 ms` | `0,026 ms` | `60 / 36.864` | **11,63×** |
| `256` | `250 m` (crescente) | `0,081 ms` | `0,039 ms` | `60 / 2.304` | **2,09×** |
| `1.024` | `500 m` (crescente) | `0,301 ms` | `0,020 ms` | `198 / 9.216` | **15,27×** |
| `4.096` | `1.000 m` (crescente) | `1,007 ms` | `0,036 ms` | `716 / 36.864` | **28,04×** |

---

## 6. Decisão por plataforma e Testes CI (**101 / 101** aprovados)

- **Windows x64 · Direct3D 12 (`RTX 5060`, até `512 × 512 m`):** manter **`RenderMeshIndirect` + CPU Culling como padrão** (`3,67 ms` GPU, `4,20 ms` CPU, `21` draw calls, `5,44 MiB`) e **`_useGpuComputeCulling = false` (opcional)**, recomendando ativar o GPU Compute Culling em mundos abertos com `> 1.000` chunks residentes (ganho de **`15,3×–28,0×`** no lado CPU).
- **WebGL / Mobile / APIs sem Compute Shader:** fallback automático validado para o caminho CPU compatível.

| Suíte | Executados | Aprovados | Falhas | Ignorados | XML |
|---|---:|---:|---:|---:|---|
| Edit Mode | 84 | **84** | 0 | 0 | [editmode-results.xml](editmode-results.xml) |
| Play Mode | 17 | **17** | 0 | 0 | [playmode-results.xml](playmode-results.xml) |
| **Total** | **101** | **101** | **0** | **0** | **100% aprovado** |
