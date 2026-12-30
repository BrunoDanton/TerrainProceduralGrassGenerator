# Baseline — Antes de alterar o gerador

Registro inicial da etapa **Antes de alterar o gerador** de [plano-implementacao.md](../../plano-implementacao.md), executado em `29/12/2026`.

## 1. Ambiente, revisão e pacotes

- **Revisão Git de referência (`main`):** `05dc5e1` (`chore: configura integração Unity MCP e solução do editor`)
- **Unity:** `6000.3.9f1` (`7a9955a4f2fa`)
- **Render Pipeline / API gráfica:** URP `17.3.0` · Direct3D 12 (`StandaloneWindows64`)
- **Hardware:** `AMD Ryzen 7 5700X` (8 núcleos / 16 threads) · `32 GiB RAM` · `NVIDIA GeForce RTX 5060` (driver `32.0.16.1088`)
- **Resolução de referência:** `1280 × 720`
- **Pacotes principais (`Packages/manifest.json`):**
  - `com.unity.render-pipelines.universal`: `17.3.0`
  - `com.unity.test-framework`: `1.6.0`
  - `com.unity.inputsystem`: `1.18.0`
  - `com.unity.ai.navigation`: `2.0.10`
  - `com.coplaydev.unity-mcp`: `#main`

## 2. Parâmetros de referência das duas cenas

### `Assets/Scenes/CampoExuberante.unity`
- **Câmera (`Main Camera`):** posição `(256, 1.6, 67)`, rotação `(0.0785, 0, 0, 0.9969)` (~9° para baixo), FOV `60°`, Near `0.3 m`, Far `600 m`.
- **Terreno (`PradoExuberante`):** posição `(0, 0, 0)`, tamanho `(1000, 600, 1000)`.
- **Preset e gerador:** `IndirectInstanced` (`16 B`), `Clumps`, `ProgressiveV2`, **`WorldMeters` (`Perlin = 28 m`, `Voronoi = 12 m`)**, `LushField9Bands` (9 faixas, `300%` perto, `205 m` de alcance, fade `168–200 m`, cor `24–196 m`), `40` folhas/m² base, chunks de `32 m`, seed fixa `1337`, streaming ativo (`233 m` pré-carga / `265 m` unload, `256 MiB`, subcélulas `4 m` até `15 m` e `8 m` até `40 m`), vento (`speed=1`, `strength=0.5`, `dir=45°`, `turbulence=0.3`).

### `Assets/Scenes/SampleScene.unity` (limpa das malhas seriais de `8,00 GiB`, dados autorais preservados)
- **Câmera (`Main Camera`):** posição `(256, 2, 2)`, rotação identidade `(0, 0, 0, 1)`, FOV `60°`, Near `0.3 m`, Far `1000 m`.
- **Terreno (`Terrain`):** posição `(0, 0, 0)`, tamanho `(1000, 600, 1000)`, chunks de `64 m`, modo `ChunkMeshes`, `Clumps` (`12` folhas/m²), orçamento `4096 MiB`, alcance `95 m`, fade `50–90 m`, blend de cor `10–90 m`, material `M_Grass` (Shader Graph), mapas `Terrain_TerrainColorMap` e `Terrain_TerrainNormalMap` atribuídos, vento (`speed=1`, `strength=0.5`, `dir=45°`, `turbulence=0.3`).

## 3. Separação das alterações locais preservadas vs. `05dc5e1`

Os dados autorais locais das duas cenas e do material foram preservados; em `SampleScene.unity`, as 105 malhas procedurais `GrassMesh_*` (`8,00 GiB`) que podiam ser regeneradas em runtime foram removidas após backup completo:

| Arquivo | Estado em `05dc5e1` | Estado local atual |
|---|---|---|
| `Assets/Scenes/SampleScene.unity` | `15.914 B` (sem chunks serializados) | `22.062 B` (`21,5 KiB`; 100% dos dados autorais preservados — câmera, luz, volume, terreno, gradientes, mapas e `M_Grass` — sem os 105 `GrassChunk_*`/`GrassMesh_*` de `8,00 GiB`; backup integral de `8.588.009.478 B` salvo fora do repositório em `%TEMP%\TerrainProceduralGrassGenerator-Backups\SampleScene.unity.8GiB.bak`) |
| `Assets/Scenes/CampoExuberante.unity` | Gradiente vibrante + `_terrainColorInfluence: 0.8` + métricas zeradas | Gradiente `GreenMeadow` (`0.14/0.28/0.09 → 0.46/0.68/0.24`), `_terrainColorInfluence: 0.575`, métricas da última sessão (`TotalChunks=1024`) |
| `Assets/Shaders/M_Grass.mat` | `_ColorBlendStart/End: 10/90`, `_DistanceFadeStart/End: 50/90`, `_TerrainColorInfluence: 0.35` | Sincronizado pela cena local (`_ColorBlendStart/End: 24/196`, `_DistanceFadeStart/End: 168/200`, `_TerrainColorInfluence: 0.575`) |

## 4. Suíte de testes de referência (XML salvos)

- **Edit Mode (baseline anterior às alterações da Sprint 01):** [editmode-results.xml](editmode-results.xml)
  - Resultado: **51 / 51 aprovados**, `0` falhas, `0` ignorados, `0` inconclusivos (`2,64 s`).
- **Play Mode (suíte `Assets/Tests/PlayMode/GrassPlayModeTests.cs`):** [playmode-results.xml](playmode-results.xml)
  - Resultado: **5 / 5 aprovados**, `0` falhas, `0` ignorados, cobrindo recuperação de chunks com `MeshRenderer` desabilitado, ciclo de vida `Update()` com câmera ativa, terreno deslocado com bake GPU/UV1 (tolerância unificada `< 1 cm`), percurso repetível de 5 trechos, descarte estrito de amostras GPU indisponíveis nos percentis e inicialização automática em Play Mode normal de cenas `ChunkMeshes` limpas (`_autoGenerateChunkMeshesOnStart`).

## 5. Percurso repetível e medição isolada de GPU em Development Build

- **Configuração de projeto corrigida antes do build:**
  - `ProjectSettings/ProjectSettings.asset`: habilitado `enableFrameTimingStats: 1` para coleta real de `FrameTimingManager`.
  - `ProjectSettings/GraphicsSettings.asset`: incluídos os 4 shaders de runtime (`Grass/IndirectURP`, `Hidden/Grass/TerrainColorMapBake`, `Grass/TerrainContinuousLit`, `Hidden/Grass/TerrainContinuousLitBase`) em `m_AlwaysIncludedShaders` (o primeiro teste de Development Build revelou que o Unity removia `Grass/IndirectURP` do executável quando carregado apenas via `Shader.Find`).
- **Percurso executado ([GrassValidationCourse.cs](../../../Assets/Scripts/GrassValidationCourse.cs)):** 5 trechos determinísticos (`Approach`, `Retreat`, `ChunkBorderCrossing` contíguo no canto de chunk, `Turn360`, `Teleport`), estabilização inicial até drenagem completa da fila (`448` quadros; fila ao iniciar `= 0`), `30` quadros de aquecimento + `300` quadros medidos (`60` por trecho), `1280 × 720`, Direct3D 12, RTX 5060, **sem `ReadPixels`** nos quadros cronometrados e descartando rigorosamente amostras de GPU indisponíveis.
- **Resultado estabilizado em Development Build — `CampoExuberante` (`IndirectInstanced` 16 B + Streaming + `WorldMeters` 28 m / 12 m + 9 faixas, alcance `205 m`)** ([course-summary.md](devbuild-campo-exuberante/course-summary.md) / [course-frames.csv](devbuild-campo-exuberante/course-frames.csv)):
  - **Estabilização inicial:** `450` quadros · **Fila ao iniciar medição:** `0`
  - **CPU FrameTiming p50 / p95:** **`3,84 / 9,72 ms`** (`300/300` amostras válidas; em navegação normal `Approach`–`Turn360`, CPU p50 `3,16–3,93 ms` e p95 `4,12–5,48 ms`; pico `10,55 ms` p95 durante recuperação acelerada pós-`Teleport`)
  - **GPU FrameTiming p50 / p95 (isolado):** **`2,73 / 3,30 ms`** (`264/300` amostras válidas; `36` indisponíveis descartadas — redução de `~10%` frente aos `3,02 / 3,69 ms` em `NormalizedLegacy`)
  - **Frame Wall p50 / p95:** `3,87 / 9,60 ms`
  - **Folhas desenhadas p50:** **`556.590`** (até `623.300` p50 em `ChunkBorderCrossing`) · **Quadros com `0` folhas:** **`0 / 300`** · **Triângulos estimados p50:** `1.715.830` · **Pico próprio:** **`8,96 MiB`** · **Fila mín./máx.:** `0 / 195` (drena a `0` em `Approach`, `ChunkBorderCrossing` e `Turn360`; `195 → 169` nos 60 quadros após `Teleport`)
- **Resultado em Development Build — `SampleScene` (`ChunkMeshes` 64 m + `M_Grass` Shader Graph, alcance `95 m`)** ([course-summary.md](devbuild-sample-scene/course-summary.md) / [course-frames.csv](devbuild-sample-scene/course-frames.csv)):
  - **Geração inicial em runtime:** `105` chunks (`5.039.495` folhas), interrompida pelo teto de orçamento de `4.096 MiB` no chunk `(6,9)` (~`25,2 s`), cobrindo `X <= 448 m` (por isso o trecho `Teleport` em `(480, 288)` enxerga apenas `2` chunks da borda: `97.965` folhas)
  - **CPU FrameTiming p50 / p95:** `1,83 / 2,50 ms` (`300/300` amostras válidas)
  - **GPU FrameTiming p50 / p95 (isolado):** **`1,62 / 2,37 ms`** (`263/300` amostras válidas; `37` indisponíveis descartadas)
  - **Frame Wall p50 / p95:** `1,81 / 2,48 ms`
  - **Folhas desenhadas p50:** **`295.090`** (até `441.145` p50 em `ChunkBorderCrossing`) · **Quadros com `0` folhas:** **`0 / 300`** · **Triângulos estimados p50:** `1.475.450` · **Pico próprio:** **`4.100,12 MiB`** (457× maior que `CampoExuberante`) · **Fila mín./máx.:** `0 / 0`

## 6. Decisão arquitetural registrada (`ChunkMeshes` vs. `IndirectInstanced + Streaming`)

As medições em Development Build confirmaram o limite estrutural de memória do modo `ChunkMeshes`: em terreno de `1000 × 1000 m` a `12 folhas/m²`, a geração atinge o teto de `4.096 MiB` em `~25,2 s` (`105` chunks / `5.039.495` folhas, interrompida no chunk `(6,9)` com cobertura limitada a `X <= 448 m`). Em contrapartida, `IndirectInstanced` (`16 B`) com streaming manteve pico próprio de **`8,96 MiB`** com alcance de `205 m` e cobertura sob demanda do terreno inteiro.

Fica registrado oficialmente que:
- **`IndirectInstanced + Streaming`** é a arquitetura principal de produção para campos densos e terrenos extensos;
- **`ChunkMeshes`** permanece mantido como modo de compatibilidade, referência visual do Shader Graph (`M_Grass`) e base para testes determinísticos, com regeneração automática opcional em `Start()` (`_autoGenerateChunkMeshesOnStart = true`) para evitar serialização de gigabytes nas cenas versionadas.
