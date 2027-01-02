# Relatório de Validação — Issue #28 · Migração da `SampleScene` para Streaming e Preservação de Compatibilidade

**Ambiente de medição:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, NVIDIA GeForce RTX 5060, `1920 × 1080` (Development Build `Builds/DevBuild/TerrainGrassFullHD.exe`), mesma câmera, luz, terreno (`1000 × 600 × 1000 m`), paleta, alcance (`95 m`, fade `50–90 m`) e seed (`1337`).

---

## 1. Mudanças Deliberadas de Configuração

| Parâmetro | Antes (`ChunkMeshesCompatibility.unity`) | Depois (`SampleScene.unity`) | Motivo |
|---|---|---|---|
| `RenderingMode` | `ChunkMeshes` (`0`) | **`IndirectInstanced` (`1`)** | Elimina estouro de memória (`4.100 MiB`) e aborto em `X = 448 m` |
| `InstanceFormat` | `Standard32Bytes` (`0`) | **`Compact16Bytes` (`1`)** | Reduz footprint por instância em `50%` |
| `DistributionVersion` | `Legacy` (`0`) | **`ProgressiveV2` (`1`)** | Habilita streaming determinístico e LOD contínuo |
| `ChunkSize` | `64 m` | **`32 m`** | Granularidade de culling e streaming padronizada com `CampoExuberante`/`CampoMultibioma` |
| `EnableProximityStreaming` | `false` | **`true`** (`Preload = 128 m`, `Unload = 160 m`) | Cobertura sob demanda em 100% do terreno (`1000 × 1000 m`) |
| `UseAsyncBurstStreaming` | `false` | **`true`** | Amostragem e ordenação fora da thread principal |
| `MemoryBudgetMiB` | `4096 MiB` | **`512 MiB`** | Orçamento realista nunca excedido (`4,65 MiB` efetivos) |
| `EnableInteractionTrails` | `false` | **`true`** | Alinha a `SampleScene` ao restante da demonstração interativa |
| Câmera, luz, terreno, seed (`1337`), espécie, paleta, `M_Grass`, mapas | Preservados | **Preservados integralmente** | Mantém identidade visual e alternativa compatível (`ChunkMeshes`) |
| Tamanho do arquivo `.unity` | `28,5 KiB` | `28,5 KiB` | Sem malhas geradas serializadas no controle de versão |

---

## 2. Comparativo de Desempenho — Full HD `1920 × 1080` (Antes vs. Depois)

Medições obtidas no mesmo percurso repetível (`Approach`, `Retreat`, `ChunkBorderCrossing`, `Turn360`, `Teleport`, `20` quadros de aquecimento + `200` quadros medidos + fase estacionária de drenagem):

| Métrica | Antes — `ChunkMeshes` ([CSV](before-chunkmeshes/course-frames.csv)) | Depois — `IndirectInstanced + Streaming` ([CSV](after-streaming/course-frames.csv)) | Variação |
|---|---:|---:|---:|
| **Geração / Estabilização inicial** | `45.628,5 ms` (`45,6 s`, bloqueante) | **`2.796,0 ms` (`56` quadros, assíncrono)** | **`16,3×` mais rápido** |
| **Aborto por orçamento** | 🔴 **Sim** — chunk `(6,9)`, `X = 448 m` (`4.096 MiB`) | 🟢 **Não (`false`)** | **Resolvido** |
| **Memória própria (medição interna)** | `4.100,12 MiB` | **`4,65 MiB`** | **`-99,89%` (`881×` menor)** |
| **CPU FrameTiming p50 / p95** *(medido)* | `2,44 / 3,06 ms` | `3,36 / 6,16 ms` | Inclui streaming ativo `< 6,2 ms` |
| **GPU FrameTiming p50 / p95** *(medido)* | `2,14 / 2,81 ms` | **`1,36 / 1,79 ms`** | **`-36,4%` GPU p50 / `-36,3%` GPU p95** |
| **Frame Wall p50 / p95** *(medido)* | `2,43 / 2,99 ms` | `3,31 / 6,25 ms` | Amplamente abaixo de `16,67 ms` (`60 FPS`) |
| **Folhas desenhadas p50** *(medido)* | `295.090` | `87.130` *(com LOD de densidade)* | Redução controlada por LOD |
| **Triângulos estimados p50** *(estimado)* | `1.475.450` | **`379.605`** | **`-74,3%`** |
| **Draw Calls p50** *(medido)* | `6` | **`5`** | `-1` |
| **Quadros com 0 folhas** *(medido)* | `0 / 200` | **`0 / 200`** | `0` |
| **Cobertura em `X = 520 m` (> `448 m`)** | 🔴 **`0` folhas** (terreno vazio) | 🟢 **`72.005` folhas** (`4,66 MiB`) | **100% do terreno coberto** |
| **Drenagem estacionária pós-percurso** | `0 → 0` (`1` f) | **`49 → 0` em `61` quadros (`193,7 ms`)** | Concluída (`SIM`) |

> **Separação entre medições e estimativas:** tempos de CPU/GPU (`FrameTimingManager`), Frame Wall (`Stopwatch`), draw calls, memória de buffers/malhas contabilizada pelo controlador, fila de streaming e contagem de folhas são medições diretas; `Triângulos estimados` é uma estimativa analítica baseada na geometria de referência por faixa de LOD.

---

## 3. Comparativos Visuais (Esquerda: `ChunkMeshes` Antes · Direita: `IndirectInstanced + Streaming` Depois)

### 3.1 Câmera autoral da `SampleScene` (`(256, 2, 2)`, mesma luz e seed `1337`)

![Comparativo câmera autoral](comparison-default.png)

A identidade visual (paleta, altura, inclinação, iluminação e integração com o solo) é preservada, reduzindo o consumo de memória própria de **`4.100,12 MiB`** para **`4,65 MiB`**.

### 3.2 Região além de `X = 448 m` (`X = 520 m, Z = 250 m`)

![Comparativo além de X = 448 m](comparison-beyond-448m.png)

No modo legado `ChunkMeshes` (esquerda), a geração era interrompida no chunk `(6,9)` (`X = 448 m`) ao atingir `4.096 MiB`, deixando toda a metade leste do terreno sem vegetação. Com `IndirectInstanced + Streaming` (direita), o terreno é coberto de forma contínua até o horizonte (`72.005` folhas desenhadas em `X = 520 m`, `4,66 MiB`, `GenerationAbortedByBudget = false`).

---

## 4. Cena de Compatibilidade e Testes Automatizados

- **Cena legada preservada:** [Assets/Scenes/Tests/ChunkMeshesCompatibility.unity](../../../Assets/Scenes/Tests/ChunkMeshesCompatibility.unity) (`28,5 KiB`, sem malhas geradas serializadas, preservando `ChunkMeshes` + Shader Graph `M_Grass` + `TerrainColorMap` + `TerrainNormalMap`).
- **Ferramenta reproduzível:** [Assets/Editor/GrassIssue28MigrationTool.cs](../../../Assets/Editor/GrassIssue28MigrationTool.cs).
- **Novos testes automatizados (`143/143` aprovados — `118` Edit Mode + `25` Play Mode):**
  - `Issue28_ChunkMeshesCompatibilityScene_PreservesLegacyChunkMeshesAndShaderGraphWithoutSerializedMeshes` (Edit Mode)
  - `Issue28_SampleScene_MigratedToIndirectStreamingWithCompatibleFallback` (Edit Mode)
  - `Issue28_PlayMode_SampleScene_StartsInStreaming_CoversBeyond448m_AndSwitchesScenesF1F2F3` (Play Mode — valida início automático em streaming, cobertura pós-teleporte em `X = 520 m` e `X = 780 m` com `0` quadros vazios e drenagem completa, e alternância `F1/F2/F3` entre `CampoMultibioma`, `CampoExuberante` e `SampleScene`).
