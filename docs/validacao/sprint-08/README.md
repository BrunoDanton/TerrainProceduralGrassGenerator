# Relatório de Validação — Sprint 08 (#12) · Comparar instancing e culling na GPU

- **Módulo:** 4 · Otimização da renderização (encerra Épico [#10](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/10))
- **Issue:** [#12 — Sprint 08 · Comparar instancing e culling na GPU](https://github.com/BrunoDanton/TerrainProceduralGrassGenerator/issues/12)
- **Data:** 30/12/2026 | **Base:** `959d6b7` | **Unity:** `6000.3.9f1` | **URP:** `17.3.0` | **API:** `Direct3D 12`
- **Hardware:** `AMD Ryzen 7 5700X` | `NVIDIA GeForce RTX 5060` | **Resolução do benchmark:** `1920 × 1080` (`TerrainGrassFullHD.exe`)

---

## 1. Arquitetura do protótipo GPU Compute Culling (sem readback CPU)

- **Compute Shader ([GrassGpuCulling.compute](../../../Assets/Resources/GrassGpuCulling.compute)) e controlador ([GrassGpuCullingSystem.cs](../../../Assets/Scripts/GrassGpuCullingSystem.cs)):**
  - `CSClearCommands`: zera contadores por bucket e marca `instanceCount = 0` nos slots de comando indireto.
  - `CSCullAndCompact`: avalia distância (3D/Horizontal XZ), frustum (6 planos + padding), oclusão opcional por relevo (5 pontos superiores do AABB contra o heightmap do terreno em cache único por terreno) e seleção conservadora de LOD com histerese, compactando os comandos visíveis via `InterlockedAdd` diretamente no `CommandBuffer` (`IndirectArguments | Structured`) e `ChunkTransformBuffer` — **zero chamadas `GetData()` / readback pela CPU a cada quadro**.
  - **Fallback automático:** quando `SystemInfo.supportsComputeShaders == false` ou o shader não está disponível (testado via `ForceUnsupportedForTesting`), [GrassIndirectRenderer.cs](../../../Assets/Scripts/GrassIndirectRenderer.cs) reverte transparentemente para o caminho CPU compatível sem perda de desenho nem exceções.

---

## 2. Comparação dos caminhos de renderização — Development Build Full HD (`1920 × 1080`, D3D12, RTX 5060, fila inicial = 0)

| Caminho de Renderização | GPU p50 / p95 (ms) | CPU p50 / p95 (ms) | Wall p50 / p95 (ms) | Idle Wall p95 (`fila = 0`) | Draw Calls p50 | Memória própria |
|---|---:|---:|---:|---:|---:|---:|
| `ChunkMeshes` *(ref. Sprint 01, `SampleScene`, 95 m)* | `1,62 / 2,37` | `1,83 / 2,68` | `1,86 / 2,71` | — | `~105` | `4.100,12 MiB` *(estoura 4 GiB)* |
| **`RenderMeshIndirect` (CPU Culling — padrão)** | **`4,39 / 5,21`** | **`4,76 / 13,36`** | **`4,58 / 13,65`** | **`5,20 ms`** | **`21`** | **`5,44 MiB`** |
| `RenderMeshIndirect` (GPU Compute Culling) | `4,40 / 5,28` | `5,19 / 13,02` | `5,05 / 15,43` | `6,32 ms` | `36` | `5,62 MiB` |
| `RenderMeshIndirect` (GPU Compute + Oclusão relevo) | `4,42 / 5,26` | `5,12 / 12,29` | `5,03 / 14,74` | `7,17 ms` | `36` | `5,62 MiB` |

Relatórios por trecho e CSVs:
- [CPU Culling (`devbuild-cpu-culling`)](devbuild-cpu-culling/course-summary.md) (`181/200` amostras GPU válidas, `0` quadros vazios)
- [GPU Compute Culling (`devbuild-gpu-culling`)](devbuild-gpu-culling/course-summary.md) (`193/200` amostras GPU válidas, `0` quadros vazios)
- [GPU Compute + Oclusão (`devbuild-gpu-culling-occl`)](devbuild-gpu-culling-occl/course-summary.md) (`184/200` amostras GPU válidas, `0` quadros vazios)

---

## 3. Overdraw real por pixel em hardware GPU (`Blend One One`, `ZWrite Off`, `ZTest LEqual` em `ARGBFloat`)

Captura dedicada em hardware na RTX 5060 sobre a cena `CampoMultibioma` (`640 × 360`, vista panorâmica fixa, [gpu-culling-and-overdraw-metrics.md](gpu-culling-and-overdraw-metrics.md)):

| Regime | Pixels vegetados | Camadas médias / pixel | p50 | p95 | Máx. camadas |
|---|---:|---:|---:|---:|---:|
| `ReferenceNoLod` (1 faixa) | `110.270` | `827,43×` | `639×` | `1.917×` | `17.595×` |
| **`Both9Bands` (Smooth ON)** | `99.913` | **`39,48×`** | **`39×`** | **`91×`** | **`195×`** |

- **Redução real medida em hardware de overdraw médio:** **`-95,2%`** (`827,43× → 39,48×`, **21× menos rasterizações por pixel**).

![Mapa de calor logarítmico de overdraw real na GPU: ReferenceNoLod vs Both9Bands](overdraw-real-gpu-comparison.png)

*(Esquerda: `ReferenceNoLod` em vermelho-magenta intenso `~827×`; Direita: `Both9Bands` Smooth ON em verde-amarelo suave `~39×`, escala logarítmica `log2(camadas)`).*

---

## 4. Paridade visual CPU vs. GPU Culling e Oclusão atrás de relevo

![Comparação visual elevada: CPU Culling (esquerda) vs GPU Compute Culling (direita)](cpu-vs-gpu-culling-elevated.png)

- **Teste automatizado em Play Mode (`Sprint08_PlayMode_GpuComputeCulling_MatchesCpuVisualOutput_AndOverdrawCounterWorks`):** `< 0,5%` de perda de pixels visíveis nas poses parada, rápida e elevada (**zero descarte de chunks visíveis**).
- **Atrás de relevo (paredão rochoso de `CampoMultibioma`):** `0,000%` de diferença visual entre GPU Culling com e sem oclusão por relevo — o teste conservador de 5 pontos do topo do AABB protege integralmente a vegetação visível nas cristas, mas em terrenos abertos de `256 × 256 m` poucos chunks ficam 100% atrás do relevo, tornando o ganho líquido da oclusão desprezível (`4,40 → 4,42 ms`).

---

## 5. Decisão por plataforma testada

| Plataforma / API | Caminho padrão recomendado | Estado do GPU Compute Culling | Justificativa medida |
|---|---|---|---|
| **Windows x64 · Direct3D 12 (`RTX 5060`)** | **`RenderMeshIndirect` + CPU Culling** | **Desativado por padrão (`opcional no Inspector`)** | Em terrenos até `512 × 512 m` (`< 256` chunks residentes), a CPU elimina buckets vazios (`21` vs `36` draw calls) e entrega menor latência (`4,39 ms` GPU / `4,76 ms` CPU / `5,20 ms` Idle Wall p95 vs `4,40 / 5,19 / 6,32 ms`). O Compute Culling fica disponível e pronto para mundos abertos (`> 1.000` chunks) ou evolução futura para culling por instância. |
| **WebGL / Mobile / APIs sem Compute Shader** | **`RenderMeshIndirect` (se suportado) ou `ChunkMeshes`** | **Fallback automático validado** | `GrassGpuCullingSystem.IsPlatformSupported()` detecta ausência de suporte e reverte automaticamente para o caminho CPU compatível sem falhas. |

---

## 6. Testes automatizados (CI 100% verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados | XML |
|---|---:|---:|---:|---:|---|
| Edit Mode | 82 | **82** | 0 | 0 | [editmode-results.xml](editmode-results.xml) |
| Play Mode | 17 | **17** | 0 | 0 | [playmode-results.xml](playmode-results.xml) |
| **Total** | **99** | **99** | **0** | **0** | **100% aprovado** |

Novos testes adicionados nesta sprint:
- `Sprint08_GpuComputeCulling_FallbackWhenUnsupported_AndZeroFalseNegativesVsCpu` (Edit Mode)
- `Sprint08_PlayMode_GpuComputeCulling_MatchesCpuVisualOutput_AndOverdrawCounterWorks` (Play Mode)
