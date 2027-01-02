# Relatório de Validação — Sprint 13 · Otimização e Validação de Interações na GPU (`#20`)

## 1. Resumo Executivo

A Sprint 13 concluiu o **Módulo 6 (Épico #17)** otimizando as interações e rastros na GPU com particionamento espacial em tiles (`16 × 16 = 256` tiles), suporte a até **128 objetos simultâneos** em Compute Shader via `GraphicsBuffer` reutilizados, **LOD de interação** com transições suaves, diagnóstico ao vivo com preview do mapa GPU no Inspector e benchmark completo de **0, 1, 8, 32, 64 e 128 objetos simultâneos** em Development Build Full HD no mesmo percurso dinâmico.

- **Testes automatizados:** **129/129 aprovados** (`106` Edit Mode + `23` Play Mode, `0` falhas, `0` ignorados).
- **Escalabilidade `32 → 128` objetos simultâneos (Full HD, `CampoMultibioma`, percurso em movimento):** custo GPU praticamente plano (`7,03 ms` → `7,01 ms` → **`7,08 ms`**, `+0,05 ms`), `Wall p95 = 11,54 ms` com **128 objetos**, `0` quadros com `0` folhas.
- **Alocações GC do sistema de interação:** **`0 B/frame` adicionais** de `0` até `128` objetos simultâneos (medido por `ProfilerRecorder("GC Allocated In Frame")` na Development Build: `9.010 B/frame` na referência sem interação vs `8.902 B/frame` com 128 objetos).

---

## 2. Arquitetura Implementada

| Componente | Arquivo | Responsabilidade |
|---|---|---|
| Compute Shader em tiles | `Assets/Resources/GrassTrailSimulation.compute` | Kernels `ClearTrailMap`, `ScrollTrailMap` (despachado apenas no scroll) e `StepActiveTilesInPlace` (`Dispatch(tileTexels/8, tileTexels/8, activeTileCount)`) lendo `StructuredBuffer<GrassGpuInteractorData>` (até 128 objetos) filtrado por lista compacta por tile |
| Gerenciador particionado | `Assets/Scripts/GrassTrailMapSystem.cs` | Grade `16 × 16` (`256` tiles) com expiração individual por tile, 4 `GraphicsBuffer` pré-alocados e reutilizados (`27 KiB` extras sobre os `4,00 MiB` ping-pong), e consulta espacial O(1) `IntersectsAnyActiveTile(Bounds)` |
| Seleção multi-interator | `Assets/Scripts/GrassInteractionManager.cs` | Top-16 para contato 3D imediato no vertex shader + `FillComputeInteractorBuffers` até **128** interatores para o Compute Shader (`0 B` GC/frame) |
| LOD de interação | `Assets/Shaders/GrassIndirectURP.shader`, `GrassIndirectRenderer.cs`, `GrassGenerationController.cs` | Faixas suaves `_InteractionLodParams` (`FullDist = 35 m`, `TrailOnlyDist = 75 m`, `MaxDist = 110 m`, `FadeWidth = 10 m`); chunks além de `MaxDist` ou sem interseção em tiles ativos ficam fora da variante `_GRASS_INTERACTION_ON` |
| Diagnóstico no Inspector | `Assets/Editor/TerrainGrassGeneratorEditor.cs` | Painel **Diagnóstico de Interação e Rastros (GPU)** com objetos registrados/compute/contato, tiles ativos (contato vs recuperação), área ativa (`m²`), chunks/slices/buckets afetados, memória e preview visual ao vivo do mapa GPU |

---

## 3. Benchmark Full HD — `0, 1, 8, 32, 64 e 128` Objetos Simultâneos

Executado na Development Build `Builds/DevBuild/TerrainGrassFullHD.exe` no mesmo percurso dinâmico de 5 trechos em `CampoMultibioma` (`1920 × 1080`, Direct3D 12, NVIDIA GeForce RTX 5060, streaming Async Burst, `200` quadros medidos por cenário após estabilização completa com fila zerada):

| Cenário | Objetos (`live` / `compute`) | `max_active_tiles` | `CPU p50 / p95` | `GPU p50 / p95` | `Wall p50 / p95` | Folhas p50 | Quadros 0 folhas | Memória própria (+ mapa GPU) | GC médio/frame (Build total) | Validação |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| **Referência (0)** ([CSV](bench-0-ref/course-frames.csv)) | `0 / 0` | `0 / 256` | `4,91 / 7,40 ms` | `4,67 / 5,62 ms` | `4,77 / 9,11 ms` | `591.614` | `0` | `4,99 MiB` (`+0`) | `9.010 B` | VÁLIDA |
| **1 objeto** ([CSV](bench-1/course-frames.csv)) | `1 / 1` | `144 / 256` | `5,46 / 7,71 ms` | `5,22 / 6,43 ms` | `5,36 / 10,10 ms` | `608.527` | `0` | `4,99 MiB` (`+4,03 MiB`) | `8.953 B` (`+0 B`) | VÁLIDA |
| **8 objetos** ([CSV](bench-8/course-frames.csv)) | `8 / 8` | `192 / 256` | `6,20 / 7,69 ms` | `6,02 / 7,30 ms` | `6,11 / 10,43 ms` | `608.527` | `0` | `4,99 MiB` (`+4,03 MiB`) | `8.956 B` (`+0 B`) | VÁLIDA |
| **32 objetos** ([CSV](bench-32/course-frames.csv)) | `16 / 32` | `224 / 256` | `7,21 / 8,84 ms` | `7,03 / 8,57 ms` | `7,00 / 11,20 ms` | `608.527` | `0` | `4,99 MiB` (`+4,03 MiB`) | `8.957 B` (`+0 B`) | VÁLIDA |
| **64 objetos** ([CSV](bench-64/course-frames.csv)) | `16 / 64` | `240 / 256` | `7,15 / 8,70 ms` | `7,01 / 8,30 ms` | `7,02 / 11,69 ms` | `608.527` | `0` | `4,99 MiB` (`+4,03 MiB`) | `8.847 B` (`+0 B`) | VÁLIDA |
| **128 objetos** ([CSV](bench-128/course-frames.csv)) | `16 / 128` | `255 / 256` | `7,23 / 8,93 ms` | `7,08 / 8,61 ms` | `7,07 / 11,54 ms` | `608.527` | `0` | `4,99 MiB` (`+4,03 MiB`) | `8.902 B` (`+0 B`) | VÁLIDA |

*Nota metodológica:* `GC médio/frame` mede a alocação gerenciada total do engine/URP/streaming durante o percurso móvel via `ProfilerRecorder("GC Allocated In Frame")`; a diferença entre `0` e `128` objetos é nula (`-108 B`, dentro do ruído de amostragem), comprovando ausência de alocações gerenciadas do sistema de interação/rastros.

---

## 4. Evidências Visuais (`CampoMultibioma`)

- [01-no-interactors-ref.png](01-no-interactors-ref.png) — Referência sem interação (`1280 × 720`, vento desligado).
- [02-128-interactors-active.png](02-128-interactors-active.png) — 128 interatores invisíveis ativos distribuídos de `6 m` a `66 m` (atravessando as faixas de LOD de interação).
- [03-trail-map-gpu-128.png](03-trail-map-gpu-128.png) — Mapa GPU de rastros (`512 × 512`, `R16G16B16A16_SFloat`) mostrando os rastros direcionais dos 128 objetos e os tiles inativos completamente zerados.

![Mapa GPU 128 objetos](03-trail-map-gpu-128.png)

---

## 5. Novos Testes Automatizados (`129/129` aprovados)

- `Sprint13_TilePartitioning_128SimultaneousInteractors_ActiveTilesOnlyAndBufferReuse`
- `Sprint13_InteractionLod_ParametersAndDistanceCutoff`
- `CustomInspector_AllControllerSerializedFieldsAreCovered` (todos os novos campos de LOD de interação cobertos)
