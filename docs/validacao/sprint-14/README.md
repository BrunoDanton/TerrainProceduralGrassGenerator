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

---

## 5. Testes Automatizados (`148/148` aprovados)

- **Edit Mode (`122/122`):**
  - `Sprint14_EnhancedLighting_TranslucencyBacklitExceedsFrontLit_AndGreenExceedsDry`
  - `Sprint14_EnhancedAO_ModulatedByHeightAndClumpDensity_PreventsDoubleDarkeningAtRoot`
  - `Sprint14_AnisotropicSpecular_DistinguishesGlossyGreenFromMatteDry_AndSyncsShaderBuffers`
- **Play Mode (`26/26`):**
  - `Sprint14_PlayMode_GpuBacklitTranslucencyAndAo_ModifiesLitPixelsWithoutBreakingLod` (renderização real na GPU em contraluz validando aumento mensurável de luminância).
