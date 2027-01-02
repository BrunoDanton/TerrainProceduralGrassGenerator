# Relatório de Validação — Sprint 14 · Iluminação, Translucência e Oclusão da Grama (`#23`)

**Ambiente de medição:** Unity `6000.3.9f1`, URP `17.3.0`, Direct3D 12, NVIDIA GeForce RTX 5060, `1920 × 1080` (Development Build `Builds/DevBuild/TerrainGrassFullHD.exe`), cena `CampoMultibioma.unity`, mesma câmera, luz, seed, densidade e percurso nos regimes `OFF` (pré-Sprint 14) vs `ON` (Sprint 14).

---

## 1. Implementação Técnica

| Recurso | Implementação | Arquivos principais |
|---|---|---|
| **Transmissão de luz e contraluz** | `EvaluateGrassTranslucency`: lobe direcional `pow(dot(V, -normalize(L + N*0.35)), power)` + wrap difuso traseiro, modulado por espessura (`height01`, pontas transmitem mais que a base), sombra, `farMask` e intensidade por espécie | [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl), [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader) |
| **Oclusão ambiente (altura + densidade do tufo)** | `EvaluateGrassEnhancedAO`: modula profundidade de AO por `height01` e densidade efetiva do tufo (`BladesPerClump` + `RootFill` + `covR`), relaxando o AO onde `rootMask` já mistura a base ao solo para evitar escurecimento duplicado na raiz, e convergindo para `1,0` à distância | [GrassColorCommon.hlsl](../../../Assets/Shaders/GrassColorCommon.hlsl), [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs) |
| **Brilho anisotrópico e rugosidade por espécie** | `EvaluateGrassAnisotropicSpecular` (Kajiya-Kay aproximado usando a tangente longitudinal real `bladeTangentWS` da curva Bézier/interação) + `smoothness` reduzido no PBR isotrópico para evitar estouro especular branco, distinguindo folhas verdes cerosas (`roughness 0,38–0,46`) de folhas secas foscas (`roughness 0,82`) | [GrassIndirectURP.shader](../../../Assets/Shaders/GrassIndirectURP.shader), [GrassColorPalette.cs](../../../Assets/Scripts/GrassColorPalette.cs) |
| **Controles ao vivo no Inspector** | `_enableEnhancedLighting`, `_translucencyIntensity`, `_translucencyPower`, `_translucencyTint`, `_ambientOcclusionStrength`, `_anisotropicIntensity`, `_anisotropicShift` (todos sincronizados sem regeneração e registrados em `CoveredSerializedFields`) | [GrassGenerationController.cs](../../../Assets/Scripts/GrassGenerationController.cs), [TerrainGrassGeneratorEditor.cs](../../../Assets/Editor/TerrainGrassGeneratorEditor.cs) |

### Perfis ópticos aplicados em `CampoMultibioma.unity`

| Espécie | Translucência | Rugosidade | Brilho anisotrópico | Oclusão do tufo | Papel visual |
|---|---:|---:|---:|---:|---|
| **Prado Largo** | `0,85` | `0,38` | `0,55` | `0,50` | Folha verde larga e cerosa com forte contraluz |
| **Capim Alto** | `0,65` | `0,50` | `0,42` | `0,55` | Folha alta verde-dourada com tufo denso |
| **Encosta Seca** | `0,20` | `0,82` | `0,12` | `0,48` | Palha seca opaca e fosca |
| **Relva Alpina** | `0,52` | `0,46` | `0,36` | `0,42` | Relva curta e densa |

---

## 2. Comparação entre os Dois Caminhos de Renderização

| Capacidade | `IndirectInstanced` (`GrassIndirectURP.shader`) | `ChunkMeshes` (`M_Grass` / Shader Graph) |
|---|---|---|
| Oclusão ambiente compartilhada + anti-escurecimento na raiz | ✅ Completo (`EvaluateGrassEnhancedAO` por espécie e densidade) | ✅ Compatível (`EvaluateGrassSurfaceContinuous` em `GrassColorCommon.hlsl`) |
| Translucência / contraluz por espécie | ✅ Completo (`_GrassSpeciesLightingParams[16]`) | ⚪ Não aplicado no Shader Graph legado (preserva compatibilidade visual da `ChunkMeshesCompatibility.unity`) |
| Brilho anisotrópico Kajiya-Kay + rugosidade por espécie | ✅ Completo com `bladeTangentWS` da curva Bézier/interação | ⚪ Especular PBR padrão do Shader Graph legado |
| Custo adicional de memória por instância GPU | **`0 B`** (mantém `16 B` compactos; dados ópticos enviados por espécie em `16 × float4 = 256 B`) | `0 B` |

---

## 3. Comparativos Visuais A/B (Esquerda: `OFF` pré-Sprint 14 · Direita: `ON` Sprint 14)

### 3.1 Contraluz rasante sobre Prado Largo (`delta luminância = +17,97%`)

![Contraluz OFF vs ON](comparison-backlit.png)

Sob sol baixo frontal à câmera, a luz transmitida realça as pontas verdes com tom quente natural (`+17,97%` de luminância média), sem estouro branco especular e preservando o contraste de AO na base dos tufos.

### 3.2 Fronteira Prado Verde vs. Encosta Seca (`delta luminância = +4,14%`)

![Verde vs Seca OFF vs ON](comparison-green-vs-dry.png)

O prado verde em primeiro plano exibe brilho anisotrópico suave e maior transparência luminosa, enquanto a encosta seca ao fundo mantém aspecto fosco (`roughness = 0,82`, `translucency = 0,20`).

### 3.3 Transições de LOD (`delta luminância = +1,68%`)

![Transições de LOD OFF vs ON](comparison-lod-transitions.png)

Nenhuma descontinuidade de iluminação nas trocas de faixa de LOD nem no encontro com o horizonte, pois translucência, anisotropia e AO relaxam progressivamente com `farMask`.

---

## 4. Benchmark Controlado A/B — Full HD `1920 × 1080` (RTX 5060, D3D12)

Mesma build, mesma cena (`CampoMultibioma`), mesma câmera, luz, seed e percurso (`200` quadros medidos + drenagem estacionária):

| Métrica | `EnhancedLighting = OFF` ([CSV](bench-off/course-frames.csv)) | `EnhancedLighting = ON` ([CSV](bench-on/course-frames.csv)) | Diferença |
|---|---:|---:|---:|
| **Folhas desenhadas p50** *(medido)* | `591.614` | `591.614` | `0` (idêntico) |
| **Triângulos estimados p50** *(estimado)* | `2.263.144` | `2.263.144` | `0` (idêntico) |
| **Draw Calls p50** *(medido)* | `29` | `29` | `0` |
| **Memória própria** *(medido)* | `4,99 MiB` | **`4,99 MiB`** | **`+0,00 MiB`** |
| **GPU FrameTiming p50 / p95** *(medido)* | `4,83 / 5,68 ms` | **`5,16 / 6,05 ms`** | **`+0,33 / +0,37 ms`** |
| **CPU FrameTiming p50 / p95** *(medido)* | `5,03 / 7,98 ms` | `5,33 / 8,03 ms` | `+0,30 / +0,05 ms` |
| **Frame Wall p50 / p95** *(medido)* | `4,83 / 9,26 ms` | `5,18 / 9,95 ms` | `+0,35 / +0,69 ms` (`< 16,67 ms`) |
| **Quadros com 0 folhas** *(medido)* | `0 / 200` | **`0 / 200`** | `0` |
| **Drenagem estacionária** *(medido)* | `52 → 0` em `54` f (`178,7 ms`) | `52 → 0` em `54` f (`190,9 ms`) | Concluída (`SIM`) |

### 4.1 Benchmarks Complementares (Shader Isolado Estacionário + Resistência 60 s)

Para eliminar qualquer variação de streaming entre execuções (`0` divergências frame-a-frame de folhas e triângulos nos 200 quadros, fila `0 / 0`), executamos também o comparativo A/B com **câmera congelada e fila drenada** (`790.896` folhas, `2.665.769` triângulos) e uma rodada contínua de **60 segundos** com a iluminação calibrada da Sprint 14:

| Cenário | Quadros | Folhas / Triângulos | `CPU p50 / p95` | `GPU p50 / p95` | `Wall p50 / p95` | Memória própria | Drenagem estacionária |
|---|---:|---:|---:|---:|---:|---:|---:|
| **Estacionário `OFF`** ([CSV](bench-static-off/course-frames.csv)) | 200 (`0` diffs) | `790.896` / `2.665.769` | `12,22 / 15,60 ms` | `12,22 / 15,45 ms` | `12,27 / 15,84 ms` | `4,99 MiB` | `0 / 0` |
| **Estacionário `ON`** ([CSV](bench-static-on/course-frames.csv)) | 200 (`0` diffs) | `790.896` / `2.665.769` | `12,84 / 15,89 ms` | **`12,79 / 15,81 ms`** (`+0,57 / +0,36 ms`) | `12,90 / 15,96 ms` (`+0,12 ms` p95) | **`4,99 MiB`** | `0 / 0` |
| **Resistência `60 s` `OFF`** ([CSV](bench-endurance-60s-off/course-frames.csv)) | 6.244 (`0` vazios) | `585.875` / `2.106.193` | `10,47 / 14,12 ms` | `10,36 / 14,00 ms` (`0` outliers) | `10,39 / 16,53 ms` (`p99 = 18,59 ms`, `280` > `16,67 ms` = `4,48%`) | `9,00 MiB` (2 blocos) | `6 → 0` em `98` f (`1.171,4 ms`) |
| **Resistência `60 s` `ON`** ([CSV](bench-endurance-60s/course-frames.csv)) | 6.289 (`0` vazios) | `585.875` / `2.108.736` | `10,52 / 14,44 ms` | `10,45 / 14,33 ms` (`+0,09 / +0,33 ms`, `0` outliers) | `10,28 / 16,69 ms` (`p99 = 19,07 ms`, `321` > `16,67 ms` = `5,10%`) | `9,00 MiB` (2 blocos) | `73 → 0` em `79` f (`433,1 ms`) |

> **Custo puro isolado do shader:** `+0,57 ms` (`+4,7%`) no GPU p50 e `+0,36 ms` (`+2,3%`) no GPU p95 no cenário estacionário (`790.896` folhas idênticas), e `+0,09 ms` GPU p50 / `+0,33 ms` GPU p95 na resistência dinâmica de 60 s (`6.244` vs `6.289` quadros). A execução com iluminação desativada apresentou `4,48%` dos quadros acima do orçamento de 60 FPS, enquanto a execução com iluminação ativada apresentou `5,10%`. A diferença observada foi de `0,62` ponto percentual, indicando que parte relevante das violações também ocorre sem os efeitos de iluminação aprimorada (com concentração no segmento `Retreat`, onde `+1,14 ms` de GPU p95 sugere investigação futura de overdraw/folhas subpixel).
>
> **Baseline oficial para Sprints 15–18 (60 s `ON`):** `GPU p50 = 10,45 ms`, `GPU p95 = 14,33 ms`, `CPU p95 = 14,44 ms`, `Wall p95 = 16,70 ms`, `Wall p99 = 19,07 ms`, `violações 60 FPS = 5,10%`, `memória própria = 9,00 MiB`, `máx. folhas visíveis = 850.981`. *(Nota: as drenagens estacionárias de `OFF` e `ON` concluíram ambas em `fila = 0`, partindo de segmentos finais distintos — `Retreat` vs `ChunkBorderCrossing`.)*

---

## 5. Testes Automatizados (`149/149` aprovados)

- **Edit Mode (`122/122`):**
  - `Sprint14_EnhancedLighting_TranslucencyBacklitExceedsFrontLit_AndGreenExceedsDry`
  - `Sprint14_EnhancedAO_ModulatedByHeightAndClumpDensity_PreventsDoubleDarkeningAtRoot`
  - `Sprint14_AnisotropicSpecular_DistinguishesGlossyGreenFromMatteDry_AndSyncsShaderBuffers` (inclui robustez matemática em contraluz exato `L == -V → H = 0`, zero `NaN`/`Infinity`)
- **Play Mode (`27/27`):**
  - `Sprint14_PlayMode_GpuBacklitTranslucencyAndAo_ModifiesLitPixelsWithoutBreakingLod` (renderização real na GPU em contraluz validando aumento mensurável de luminância)
  - `Sprint14_PlayMode_TemporalLodTransitionsAndSpecularStability` (aproximação, afastamento e oscilação nas fronteiras de LOD verificando suavidade temporal de luminância e ausência de cintilação especular).
