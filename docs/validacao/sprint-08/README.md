# Relatório de Validação — Sprint 08 / 08.1 (#12) · Instancing, Culling na GPU e Instrumentação Auditada

- **Módulo:** 4 · Otimização da renderização (encerra Épico [#10](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/10))
- **Issue:** [#12 — Sprint 08 · Comparar instancing e culling na GPU](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/12)
- **Data:** 30/12/2026 | **Base:** `0367a9a` | **Unity:** `6000.3.9f1` | **URP:** `17.3.0` | **API:** `Direct3D 12`
- **Hardware:** `AMD Ryzen 7 5700X` | `NVIDIA GeForce RTX 5060` | **Resolução do benchmark:** `1920 × 1080` (`TerrainGrassFullHD.exe`)

---

## 1. Arquitetura do protótipo GPU Compute Culling + Telemetria Assíncrona (Sprint 08.1)

- **Compute Shader ([GrassGpuCulling.compute](../../../Assets/Resources/GrassGpuCulling.compute)) e controlador ([GrassGpuCullingSystem.cs](../../../Assets/Scripts/GrassGpuCullingSystem.cs)):**
  - `CSClearCommands`: zera contadores por bucket, zera o buffer de telemetria (`_TelemetryCounters`, 8 `uint`s = `32 B`) e marca `instanceCount = 0` nos slots de comando indireto.
  - `CSCullAndCompact`: avalia distância (3D/Horizontal XZ), frustum (6 planos + padding), oclusão opcional por relevo (5 pontos superiores do AABB contra o heightmap em cache único por terreno) e seleção conservadora de LOD com histerese, compactando comandos visíveis via `InterlockedAdd` diretamente em `CommandBuffer` (`IndirectArguments | Structured`) e `ChunkTransformBuffer` — **zero readback síncrono por quadro**.
  - **Telemetria assíncrona via `AsyncGPUReadback`:** retorna `CandidateSlices`, `VisibleSlices`, `DistanceCulledSlices`, `FrustumCulledSlices`, `OcclusionCulledSlices`, `DrawnInstances`, `DrawnTriangles` e `ActiveCommands` sem bloquear a CPU, mantendo **`ResidentInstanceCount` estritamente separado de `LastDrawnInstanceCount`** em [GrassIndirectRenderer.cs](../../../Assets/Scripts/GrassIndirectRenderer.cs).
  - **Fallback automático:** quando `SystemInfo.supportsComputeShaders == false` ou shader ausente (`ForceUnsupportedForTesting`), reverte transparentemente para o caminho CPU compatível.

---

## 2. Comparação dos caminhos — Development Build Full HD (`1920 × 1080`, D3D12, RTX 5060, fila inicial = 0)

| Caminho de Renderização | GPU p50 / p95 (ms) | CPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Idle Wall p95 (`fila = 0`) | Draw Calls p50 | Memória própria |
|---|---:|---:|---:|---:|---:|---:|
| `ChunkMeshes` *(ref. Sprint 01, `SampleScene`, 95 m)* | `1,62 / 2,37` | `1,83 / 2,68` | `1,86 / 2,71` | — | `~105` | `4.100,12 MiB` |
| **`RenderMeshIndirect` (CPU Culling — padrão)** | **`4,39 / 5,21`** | **`4,76 / 13,36`** | **`4,58 / 13,65`** | **`5,20 ms`** | **`21`** | **`5,44 MiB`** |
| `RenderMeshIndirect` (GPU Compute Culling) | `4,40 / 5,28` | `5,19 / 13,02` | `5,05 / 15,43` | `6,32 ms` | `36` | `5,62 MiB` |
| `RenderMeshIndirect` (GPU Compute + Oclusão relevo) | `4,42 / 5,26` | `5,12 / 12,29` | `5,03 / 14,74` | `7,17 ms` | `36` | `5,62 MiB` |

---

## 3. Overdraw real auditado em hardware GPU (1 submissão exata, fila drenada antes de cada captura)

A fila de `Graphics.RenderMeshIndirect` do Editor foi drenada explicitamente antes de cada medição ([Sprint08ValidationExporter.cs](../../../Assets/Editor/Sprint08ValidationExporter.cs)), garantindo **exatamente 1 submissão** por captura e separando **overdraw potencial** vs. **overdraw com depth buffer do terreno** ([gpu-culling-and-overdraw-metrics.md](gpu-culling-and-overdraw-metrics.md)):

| Regime | Modo de Profundidade | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. |
|---|---|---:|---:|---:|---:|---:|
| `ReferenceNoLod` | Potencial (sem terreno) | `110.437` | `792,08×` | `615×` | `1.845×` | `16.931×` |
| `Both9Bands` (Smooth ON) | Potencial (sem terreno) | `104.095` | **`36,31×`** (`-95,4%`) | **`35×`** | **`83×`** | **`267×`** |
| `ReferenceNoLod` | **Com depth do terreno** | `110.437` | `796,06×` | `618×` | `1.854×` | `17.014×` |
| **`Both9Bands` (Smooth ON)** | **Com depth do terreno** | `104.095` | **`39,23×`** (**`-95,1%`**) | **`37×`** | **`89×`** | **`281×`** |

> **Nota metodológica:** o modo aditivo (`Blend One One`, `ZWrite Off`, `ZTest LEqual`) mede com exatidão o overdraw potencial e o overdraw contra o depth do terreno; na renderização opaca normal (`ZWrite On`), o Early-Z descarta fragmentos adicionais atrás de folhas já rasterizadas.

![Mapa de calor logarítmico de overdraw real com depth do terreno: ReferenceNoLod vs Both9Bands](overdraw-real-gpu-comparison.png)

---

## 4. Paridade CPU vs. GPU Compute Culling (conjunto congelado, 1 submissão, 6 indicadores)

| Cenário | `MissingVisiblePixels` | `ExtraVisiblePixels` | `ColorDifference` | `MissingVisibleChunks` | `InstanceCountMismatch` | `Active / Slots` GPU | DC CPU / GPU |
|---|---:|---:|---:|---:|---:|---:|---:|
| Câmera parada (campo aberto) | `1,939%` | `0,000%` | `6,215%` | **`0`** | `+12.510` | `76 / 1.242` | `23 / 36` |
| Câmera rápida (deslocamento) | `2,285%` | `0,178%` | `2,043%` | **`0`** | `+10.828` | `67 / 1.260` | `25 / 72` |
| Câmera elevada (`y + 28 m`) | `30,585%` | `2,439%` | `3,894%` | **`0`** | `+32.508` | `104 / 1.350` | `22 / 36` |
| Atrás de relevo (paredão) | `31,069%` | `0,211%` | `3,098%` | **`0`** | `+24.235` | `115 / 1.359` | `25 / 36` |

![Comparação visual elevada sobre máscara binária: CPU Culling (esquerda) vs GPU Compute Culling (direita)](cpu-vs-gpu-culling-elevated.png)

**Achado aberto registrado com transparência:** `MissingVisibleChunks = 0` em todos os cenários (nenhum chunk visível foi descartado), porém há divergência de `InstanceCountMismatch` e densidade visual em câmera elevada entre CPU e GPU quando camadas de enriquecimento + múltiplos buckets estão ativos — reforçando manter o protótipo **desativado por padrão** até alinhamento fino de buckets/enriquecimento antes de eventual promoção.

---

## 5. Benchmark de escalabilidade: `256`, `1.024` e `4.096` chunks residentes

| Chunks residentes | Tempo CPU Culling (ms/quadro) | Tempo GPU Compute Dispatch + Submit (ms/quadro) | Comandos ativos / Slots GPU | Ganho CPU-side |
|---:|---:|---:|---:|---|
| `256` | `0,077 ms` | `0,019 ms` | `56 / 2.304` | **4,0× mais rápido** |
| `1.024` | `0,142 ms` | `0,020 ms` | `56 / 9.216` | **7,1× mais rápido** |
| `4.096` | `0,311 ms` | `0,033 ms` | `56 / 36.864` | **9,4× mais rápido** |

---

## 6. Decisão por plataforma testada

- **Windows x64 · Direct3D 12 (`RTX 5060`, até `512 × 512 m`):** manter **`RenderMeshIndirect` + CPU Culling como padrão** (`4,39 ms` GPU, `4,76 ms` CPU, `21` draw calls, `5,44 MiB`) e **`_useGpuComputeCulling = false` (experimental no Inspector)** até cenários de mundo aberto com `> 1.000` chunks residentes (onde o lado CPU cai `7,1×–9,4×`) e resolução da divergência de enriquecimento em câmera elevada.
- **WebGL / Mobile / APIs sem Compute Shader:** **fallback automático validado** para o caminho CPU compatível.

---

## 7. Testes automatizados — Marca de **100 / 100** testes CI aprovados

| Suíte | Executados | Aprovados | Falhas | Ignorados | XML |
|---|---:|---:|---:|---:|---|
| Edit Mode | 83 | **83** | 0 | 0 | [editmode-results.xml](editmode-results.xml) |
| Play Mode | 17 | **17** | 0 | 0 | [playmode-results.xml](playmode-results.xml) |
| **Total** | **100** | **100** | **0** | **0** | **100% aprovado** |

Novo teste adicionado na Sprint 08.1:
- `Sprint08_1_GpuCulling_StrictlySeparatesResidentFromDrawnBeforeAsyncReadback` (Edit Mode — garante que `LastDrawnInstanceCount` nunca confunde instâncias residentes com instâncias efetivamente desenhadas quando fora do frustum, e valida os contadores de telemetria da GPU).
