#ifndef GRASS_COLOR_COMMON_INCLUDED
#define GRASS_COLOR_COMMON_INCLUDED

// =============================================================================
// Funcao compartilhada de cor, variacao deterministica e mistura continua
// Utilizada por GrassIndirectURP.shader, GrassTerrainBlend.shadersubgraph
// e GrassTerrainContinuousLit.shader (incluindo Base Pass distante).
// =============================================================================

float GrassHash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// Ruido regional deterministico no espaco mundial (independente de ordem de buffer, tempo, teleporte ou LOD)
float GrassRegionalValueNoise(float2 worldXZ, float scaleMeters)
{
    float2 p = worldXZ / max(0.5, scaleMeters);
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);

    float a = GrassHash21(i);
    float b = GrassHash21(i + float2(1.0, 0.0));
    float c = GrassHash21(i + float2(0.0, 1.0));
    float d = GrassHash21(i + float2(1.0, 1.0));

    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float3 GrassRgbToHsv(float3 c)
{
    float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
    float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
    float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
    float d = q.x - min(q.w, q.y);
    float e = 1.0e-5;
    return float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}

float3 GrassHsvToRgb(float3 c)
{
    float4 K = float4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
    float3 p = abs(frac(c.xxx + K.xyz) * 6.0 - K.www);
    return c.z * lerp(K.xxx, saturate(p - K.xxx), c.y);
}

float3 ApplyGrassPaletteVariation(
    float3 paletteRgb,
    float2 rootWorldXZ,
    float clumpRandom01,
    float bladeRandom01,
    float regionalScaleMeters,
    float3 variationStrengths,   // x = regional, y = clump, z = blade
    float3 maxHsvShifts,         // x = maxHue, y = maxSat, z = maxVal
    float3 globalTint,
    float globalIntensity,
    float globalSaturation)
{
    float regNoise = GrassRegionalValueNoise(rootWorldXZ, regionalScaleMeters) * 2.0 - 1.0;
    float clumpSigned = saturate(clumpRandom01) * 2.0 - 1.0;
    float bladeSigned = saturate(bladeRandom01) * 2.0 - 1.0;

    float hueSignal = regNoise * variationStrengths.x + clumpSigned * variationStrengths.y * 0.7 + bladeSigned * variationStrengths.z * 0.35;
    float satSignal = regNoise * variationStrengths.x * 0.6 + clumpSigned * variationStrengths.y + bladeSigned * variationStrengths.z * 0.5;
    float valSignal = regNoise * variationStrengths.x * 0.5 + clumpSigned * variationStrengths.y * 0.8 + bladeSigned * variationStrengths.z;

    float3 hsv = GrassRgbToHsv(max(paletteRgb, 0.0001));
    hsv.x = frac(hsv.x + clamp(hueSignal, -1.0, 1.0) * maxHsvShifts.x);
    hsv.y = saturate(hsv.y * max(0.0, globalSaturation) + clamp(satSignal, -1.0, 1.0) * maxHsvShifts.y);
    hsv.z = saturate(hsv.z * (1.0 + clamp(valSignal, -1.0, 1.0) * maxHsvShifts.z));

    float3 rgb = GrassHsvToRgb(hsv);
    return saturate(rgb * globalTint * max(0.0, globalIntensity));
}

// Paleta de diagnostico para quantidade variavel de faixas de LOD (1..12)
float3 GetLodDebugColor(float lodBandIndex, float lodBandCount)
{
    float denom = max(1.0, lodBandCount - 1.0);
    float t = saturate(lodBandIndex / denom);

    // 7 pontos nitidos: Verde -> Verde-lima -> Ciano -> Amarelo -> Laranja -> Vermelho -> Magenta
    if (t < 0.17) return lerp(float3(0.10, 0.85, 0.25), float3(0.45, 0.90, 0.15), t / 0.17);
    if (t < 0.34) return lerp(float3(0.45, 0.90, 0.15), float3(0.15, 0.82, 0.88), (t - 0.17) / 0.17);
    if (t < 0.52) return lerp(float3(0.15, 0.82, 0.88), float3(0.95, 0.88, 0.12), (t - 0.34) / 0.18);
    if (t < 0.70) return lerp(float3(0.95, 0.88, 0.12), float3(0.96, 0.48, 0.10), (t - 0.52) / 0.18);
    if (t < 0.86) return lerp(float3(0.96, 0.48, 0.10), float3(0.90, 0.15, 0.15), (t - 0.70) / 0.16);
    return lerp(float3(0.90, 0.15, 0.15), float3(0.78, 0.18, 0.85), (t - 0.86) / 0.14);
}

// Sobrecarga legada para 5 faixas
float3 GetLodDebugColor(float lodBandIndex)
{
    return GetLodDebugColor(lodBandIndex, 5.0);
}

// =============================================================================
// Funcao UNICA de mistura continua em espaco linear (Etapa 4 de plano-campo-continuo.md)
// Compartilhada por Terrain (perto e BaseMap distante) e pelos dois caminhos de grama.
// Usa a cor difusa original do terreno e a media da vegetacao ANTES da iluminacao.
// =============================================================================
void EvaluateContinuousFieldReferenceAlbedo(
    float3 originalGround,
    float3 meanVegetation,
    float coverageR,
    float allowedA,
    float coverageStrength,
    float paletteInfluence,
    float nearGroundCoverageWeight,
    float distanceXZ,
    float colorBlendStart,
    float colorBlendEnd,
    out float3 outFieldAlbedo,
    out float3 outGroundAlbedo,
    out float outDistanceT)
{
    float startD = max(0.0, colorBlendStart);
    float endD = max(startD + 0.001, colorBlendEnd);
    outDistanceT = smoothstep(startD, endD, distanceXZ);

    float coverage = saturate(coverageR * allowedA * saturate(coverageStrength));
    outFieldAlbedo = lerp(originalGround, meanVegetation, coverage * saturate(paletteInfluence));
    outGroundAlbedo = lerp(originalGround, outFieldAlbedo, lerp(saturate(nearGroundCoverageWeight), 1.0, outDistanceT));
}

void EvaluateGrassSurfaceContinuous(
    float3 terrainColorSample,
    float hasTerrainColorMap,
    float3 terrainNormalSample,
    float hasTerrainNormalMap,
    float4 vertexColor,
    float3 bladeNormalWS,
    float3 rootWorldPos,
    float cameraDistance3D,
    float cameraDistanceXZ,
    float clumpRandom01,
    float bladeRandom01,
    float colorSourceMode,          // 0 = Legacy, 1 = Palette, 2 = PalettePlusTerrain
    float3 paletteSampleRgb,
    float terrainColorInfluence,
    float regionalScaleMeters,
    float3 variationStrengths,
    float3 maxHsvShifts,
    float3 globalTint,
    float globalIntensity,
    float globalSaturation,
    float rootBlendStrength,
    float rootBlendHeight,
    float colorBlendStart,
    float colorBlendEnd,
    float distanceColorBlendStrength,
    float rootNormalBlendStrength,
    float distanceNormalBlendStrength,
    float meshHasBakedTerrainColor,
    float3 fallbackGrassColor,
    float geomFadeEnabled,
    float geomFadeStart,
    float geomFadeEnd,
    float geomFadeVariation,
    float debugMode,
    float lodBandIndex,
    float lodBandCount,
    float isRootFillBlade,
    float continuousFieldEnabled,
    float4 coverageSampleRGBA,      // R=coverage, G=relHeight, B=regVar, A=allowedMask
    float hasCoverageMap,
    float3 meanVegetationColor,
    float groundCoverageStrength,
    float groundPaletteInfluence,
    float nearGroundCoverageWeight,
    out float3 outBaseColor,
    out float outOcclusion,
    out float3 outNormalWS)
{
    float height01 = saturate(vertexColor.a);
    float hasColorMap = step(0.5, hasTerrainColorMap);
    float hasNormalMap = step(0.5, hasTerrainNormalMap);
    float meshBaked = step(0.5, meshHasBakedTerrainColor);
    float continuousActive = step(0.5, continuousFieldEnabled);
    float fillMask = step(0.5, isRootFillBlade);

    // Distancia unificada (ja resolvida pela metrica ativa: 3D ou Horizontal XZ)
    float colorDistance = cameraDistanceXZ;

    // 1. Albedo difuso original do solo (nunca realimentado com cobertura)
    float3 fallbackTerrainColor = lerp(fallbackGrassColor, vertexColor.rgb, meshBaked);
    float3 originalGround = lerp(fallbackTerrainColor, terrainColorSample, hasColorMap);

    // 2. Albedo de referencia do campo continuo (identico ao calculado no shader do Terrain)
    float covR = hasCoverageMap > 0.5 ? coverageSampleRGBA.r : 1.0;
    float allowA = hasCoverageMap > 0.5 ? coverageSampleRGBA.a : 1.0;
    float3 fieldAlbedo;
    float3 groundWithField;
    float rawFarT;
    EvaluateContinuousFieldReferenceAlbedo(
        originalGround,
        meanVegetationColor,
        covR,
        allowA,
        groundCoverageStrength,
        groundPaletteInfluence,
        nearGroundCoverageWeight,
        colorDistance,
        colorBlendStart,
        colorBlendEnd,
        fieldAlbedo,
        groundWithField,
        rawFarT
    );

    float3 farTargetColor = lerp(originalGround, fieldAlbedo, continuousActive);
    float farMask = rawFarT * saturate(distanceColorBlendStrength);

    // Preserva o gradiente escolhido no terco superior das folhas principais;
    // folhas curtas de preenchimento suavizam mais cedo para esconder o solo sem ofuscar as pontas principais.
    float tipWeight = smoothstep(0.15, 0.90, height01) * (1.0 - fillMask * 0.70);
    float soilWeight = 1.0 - tipWeight;
    float paletteMode = step(0.5, colorSourceMode);

    // Reduz a variacao cromatica com a distancia para convergencia limpa no horizonte
    float distVarAtten = lerp(1.0, 1.0 - rawFarT * 0.85, continuousActive);

    // 3. Cor base da folha conforme fonte selecionada (Legado / Paleta / Paleta + Terreno)
    float3 bladeColor;
    if (colorSourceMode < 0.5)
    {
        bladeColor = lerp(originalGround * vertexColor.rgb, vertexColor.rgb, meshBaked);
    }
    else
    {
        float3 variedPalette = ApplyGrassPaletteVariation(
            paletteSampleRgb,
            rootWorldPos.xz,
            clumpRandom01,
            bladeRandom01,
            regionalScaleMeters,
            variationStrengths * float3(0.55, 0.25, 0.15) * soilWeight * distVarAtten,
            maxHsvShifts,
            globalTint,
            globalIntensity,
            globalSaturation
        );

        if (colorSourceMode > 1.5 && hasColorMap > 0.5)
        {
            // Acima de 50%, estende o tom local até as pontas, preservando parte da paleta.
            float terrainWeight = saturate(terrainColorInfluence);
            float tipTerrainWeight = 0.65 * smoothstep(0.5, 1.0, terrainWeight);
            bladeColor = lerp(variedPalette, originalGround, lerp(terrainWeight, tipTerrainWeight, tipWeight));
        }
        else
        {
            bladeColor = variedPalette;
        }
    }

    // Folhas de preenchimento de raiz assumem tom mais suave e proximo da base/solo
    if (fillMask > 0.5)
    {
        float3 fillAnchor = lerp(originalGround, fieldAlbedo, continuousActive * 0.5);
        bladeColor = lerp(bladeColor * 0.88, fillAnchor, lerp(0.45, 0.15, height01));
    }

    // 4. Mistura na raiz e a distancia (no campo continuo, converge para fieldAlbedo igual ao Terrain)
    float rootH = max(0.001, rootBlendHeight);
    float rootMask = (1.0 - smoothstep(0.0, rootH, height01)) * saturate(rootBlendStrength);

    float3 rootTarget = (colorSourceMode > 0.5 && colorSourceMode < 1.5 && hasColorMap < 0.5)
        ? bladeColor
        : lerp(originalGround, groundWithField, continuousActive);
    float3 nearColor = lerp(bladeColor, rootTarget, rootMask * lerp(1.0, soilWeight, paletteMode));
    float3 finalColor = lerp(nearColor, farTargetColor, farMask);

    // 5. Oclusao separada do albedo (relaxa para 1.0 a distancia)
    float nearAO = lerp(fillMask > 0.5 ? 0.62 : 0.55, 1.0, smoothstep(0.0, 0.35, height01));
    float finalAO = lerp(nearAO, 1.0, max(rootMask * 0.5, farMask));

    // 6. Normais em espaco mundial (raiz e distancia independentes)
    float3 decodedTerrainNormal = terrainNormalSample * 2.0 - 1.0;
    float3 terrainNormalWS = float3(0.0, 1.0, 0.0);
    if (hasNormalMap > 0.5 && dot(decodedTerrainNormal, decodedTerrainNormal) > 1e-6)
        terrainNormalWS = normalize(decodedTerrainNormal);
    float rootNormalT = rootMask * saturate(rootNormalBlendStrength);
    float farNormalT = farMask * saturate(distanceNormalBlendStrength);
    float normalT = saturate(max(rootNormalT, farNormalT));
    float3 safeBladeNormal = length(bladeNormalWS) > 0.0001 ? normalize(bladeNormalWS) : float3(0.0, 1.0, 0.0);

    float3 lateral = safeBladeNormal - terrainNormalWS * dot(safeBladeNormal, terrainNormalWS);
    float lateralWeight = lerp(0.25, 0.065, tipWeight) * (1.0 - normalT) * lerp(1.0, 0.45, fillMask);
    float3 finalNormalWS = normalize(terrainNormalWS + lateral * lateralWeight);

    // 7. Modos de diagnostico (0..8)
    if (debugMode > 0.5 && debugMode < 1.5)
    {
        outBaseColor = farTargetColor;
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else if (debugMode >= 1.5 && debugMode < 2.5)
    {
        float fadeStartD = max(0.0, geomFadeStart);
        float fadeEndD = max(fadeStartD + 0.001, geomFadeEnd);
        float shift = saturate(clumpRandom01) * max(0.0, geomFadeVariation);
        float geomFadeT = smoothstep(fadeStartD, fadeEndD, cameraDistance3D + shift) * saturate(geomFadeEnabled);
        outBaseColor = float3(geomFadeT, 1.0 - rawFarT, rawFarT * (1.0 - geomFadeT));
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else if (debugMode >= 2.5 && debugMode < 3.5)
    {
        outBaseColor = finalNormalWS * 0.5 + 0.5;
        outOcclusion = 1.0;
        outNormalWS = finalNormalWS;
    }
    else if (debugMode >= 3.5 && debugMode < 4.5)
    {
        outBaseColor = GetLodDebugColor(lodBandIndex, max(1.0, lodBandCount));
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else if (debugMode >= 4.5 && debugMode < 5.5)
    {
        // Isolar preenchimento de raiz (laranja/magenta) vs folhas principais (verde)
        outBaseColor = fillMask > 0.5 ? float3(1.0, 0.35, 0.08) : float3(0.12, 0.78, 0.25);
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else if (debugMode >= 5.5 && debugMode < 6.5)
    {
        // Mascara de exclusao (verde = permitido, vermelho = excluido)
        outBaseColor = lerp(float3(0.85, 0.12, 0.12), float3(0.15, 0.85, 0.25), saturate(allowA));
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else if (debugMode >= 6.5 && debugMode < 7.5)
    {
        // Mapa de cobertura (azul -> verde -> amarelo)
        float covVis = saturate(covR * allowA);
        outBaseColor = lerp(float3(0.08, 0.12, 0.35), lerp(float3(0.15, 0.82, 0.30), float3(0.98, 0.92, 0.18), covVis), covVis);
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else if (debugMode >= 7.5)
    {
        // Cor final sem iluminacao
        outBaseColor = finalColor;
        outOcclusion = 1.0;
        outNormalWS = float3(0.0, 1.0, 0.0);
    }
    else
    {
        outBaseColor = finalColor;
        outOcclusion = finalAO;
        outNormalWS = finalNormalWS;
    }
}

// Assinatura legada preservada para compatibilidade
void EvaluateGrassSurfaceUnified(
    float3 terrainColorSample,
    float hasTerrainColorMap,
    float3 terrainNormalSample,
    float hasTerrainNormalMap,
    float4 vertexColor,
    float3 bladeNormalWS,
    float3 rootWorldPos,
    float cameraDistance,
    float clumpRandom01,
    float bladeRandom01,
    float colorSourceMode,
    float3 paletteSampleRgb,
    float terrainColorInfluence,
    float regionalScaleMeters,
    float3 variationStrengths,
    float3 maxHsvShifts,
    float3 globalTint,
    float globalIntensity,
    float globalSaturation,
    float rootBlendStrength,
    float rootBlendHeight,
    float colorBlendStart,
    float colorBlendEnd,
    float distanceColorBlendStrength,
    float rootNormalBlendStrength,
    float distanceNormalBlendStrength,
    float meshHasBakedTerrainColor,
    float3 fallbackGrassColor,
    float geomFadeEnabled,
    float geomFadeStart,
    float geomFadeEnd,
    float geomFadeVariation,
    float debugMode,
    float lodBandIndex,
    out float3 outBaseColor,
    out float outOcclusion,
    out float3 outNormalWS)
{
    EvaluateGrassSurfaceContinuous(
        terrainColorSample, hasTerrainColorMap, terrainNormalSample, hasTerrainNormalMap,
        vertexColor, bladeNormalWS, rootWorldPos, cameraDistance, cameraDistance,
        clumpRandom01, bladeRandom01, colorSourceMode, paletteSampleRgb,
        terrainColorInfluence, regionalScaleMeters, variationStrengths, maxHsvShifts,
        globalTint, globalIntensity, globalSaturation, rootBlendStrength, rootBlendHeight,
        colorBlendStart, colorBlendEnd, distanceColorBlendStrength,
        rootNormalBlendStrength, distanceNormalBlendStrength, meshHasBakedTerrainColor,
        fallbackGrassColor, geomFadeEnabled, geomFadeStart, geomFadeEnd, geomFadeVariation,
        debugMode, lodBandIndex, 5.0, 0.0, 0.0, float4(1.0, 1.0, 0.5, 1.0), 0.0,
        paletteSampleRgb, 1.0, 1.0, 0.35,
        outBaseColor, outOcclusion, outNormalWS
    );
}

// =============================================================================
// Sprint 14: Oclusao Ambiente por altura + densidade do tufo (sem escurecimento
// duplicado na raiz), Translucencia / Contraluz e Brilho Anisotropico Kajiya-Kay
// =============================================================================

float EvaluateGrassEnhancedAO(
    float height01,
    float rootBlendStrength,
    float rootBlendHeight,
    float farMask,
    float fillMask,
    float clumpDensityAo,
    float coverageR,
    float globalAoStrength)
{
    float h = saturate(height01);
    float rootH = max(0.001, rootBlendHeight);
    float rootMask = (1.0 - smoothstep(0.0, rootH, h)) * saturate(rootBlendStrength);

    // Densidade efetiva combina complexidade do tufo e cobertura local
    float effDensity = saturate(clumpDensityAo * lerp(0.65, 1.15, saturate(coverageR)));
    float aoDepth = saturate(globalAoStrength) * lerp(0.20, 0.62, effDensity);

    // Curva de oclusao crescente da base para o topo (folhas de preenchimento um pouco mais abertas)
    float heightCurve = smoothstep(0.0, 0.55, h);
    float rawAo = lerp(1.0 - aoDepth * lerp(1.0, 0.78, fillMask), 1.0, heightCurve);

    // Evita escurecimento duplicado junto a raiz: onde rootMask ja mistura com o solo, relaxa o AO
    float antiDoubleDark = lerp(rawAo, max(rawAo, 0.88), rootMask * 0.85);

    // Relaxa suavemente para 1.0 a distancia para convergencia continua com o terreno distante
    return saturate(lerp(antiDoubleDark, 1.0, saturate(farMask)));
}

float3 EvaluateGrassTranslucency(
    float3 baseColor,
    float3 normalWS,
    float3 viewDirWS,
    float3 lightDirWS,
    float3 lightColor,
    float shadowAtten,
    float height01,
    float fillMask,
    float farMask,
    float spTranslucency,
    float globalIntensity,
    float power,
    float3 tintLinear)
{
    float strength = max(0.0, spTranslucency) * max(0.0, globalIntensity);
    if (strength <= 1e-4)
        return float3(0.0, 0.0, 0.0);

    // Direcao de transmissao perturbada pela normal da folha (com protecao contra vetor nulo)
    float3 transSum = lightDirWS + normalWS * 0.35;
    float transLenSq = dot(transSum, transSum);
    float3 transDir = transLenSq > 1e-6 ? (transSum * rsqrt(transLenSq)) : lightDirWS;
    float backLobe = pow(saturate(dot(viewDirWS, -transDir)), max(1.0, power));
    // Difusao traseira suave para angulos rasantes/laterais
    float wrapBack = saturate((-dot(normalWS, lightDirWS) + 0.35) / 1.35) * 0.22;

    // Pontas mais finas transmitem mais luz; base espessa e folhas de preenchimento transmitem menos
    float thickness = lerp(0.22, 1.0, smoothstep(0.08, 0.85, saturate(height01))) * (1.0 - saturate(fillMask) * 0.65);
    float distFade = 1.0 - saturate(farMask) * 0.85;

    return lightColor * saturate(shadowAtten) * baseColor * tintLinear * (backLobe + wrapBack) * thickness * strength * distFade;
}

float3 EvaluateGrassAnisotropicSpecular(
    float3 baseColor,
    float3 normalWS,
    float3 tangentWS,
    float3 viewDirWS,
    float3 lightDirWS,
    float3 lightColor,
    float shadowAtten,
    float occlusion,
    float fillMask,
    float farMask,
    float spRoughness,
    float spAnisoStrength,
    float globalIntensity,
    float tangentShift)
{
    float strength = max(0.0, spAnisoStrength) * max(0.0, globalIntensity);
    if (strength <= 1e-4)
        return float3(0.0, 0.0, 0.0);

    // Protecao contra cancelamento exato em contraluz (L == -V -> H = 0 -> NaN em normalize)
    float3 halfSum = lightDirWS + viewDirWS;
    float halfLenSq = dot(halfSum, halfSum);
    if (halfLenSq <= 1e-6)
        return float3(0.0, 0.0, 0.0);
    float halfAtten = smoothstep(0.001, 0.08, halfLenSq);
    float3 H = halfSum * rsqrt(halfLenSq);

    float3 tanSum = tangentWS + normalWS * clamp(tangentShift, -0.5, 0.5);
    float tanLenSq = dot(tanSum, tanSum);
    float3 T = tanLenSq > 1e-6 ? (tanSum * rsqrt(tanLenSq)) : tangentWS;
    float TdotH = dot(T, H);
    float sinTH = sqrt(max(0.0, 1.0 - TdotH * TdotH));
    float dirAtten = smoothstep(-1.0, 0.0, TdotH) * halfAtten;

    // Folhas verdes (baixa rugosidade) exibem destaque mais nitido; folhas secas (alta rugosidade) mais difuso e fraco
    float smoothness = saturate(1.0 - clamp(spRoughness, 0.05, 1.0));
    float exponent = lerp(10.0, 88.0, smoothness * smoothness);
    float ndlWrap = saturate(dot(normalWS, lightDirWS) * 0.5 + 0.5);
    float spec = dirAtten * pow(sinTH, exponent) * ndlWrap * lerp(0.06, 0.24, smoothness);

    float distFade = 1.0 - saturate(farMask) * 0.90;
    float fillAtten = 1.0 - saturate(fillMask) * 0.75;
    float3 specColor = lerp(lightColor, lightColor * saturate(baseColor * 1.35 + 0.15), 0.55);

    return specColor * (spec * strength * saturate(shadowAtten) * saturate(occlusion) * distFade * fillAtten);
}

// =============================================================================
// Sprint 15: Maturidade deterministica (Jovem/Adulta/Madura/Seca),
// Dobra transversal em V, Nervura central por normais e Perfil longitudinal
// =============================================================================

float ComputeGrassMaturityHash01(float seedNorm, float clumpRandom01, float bladeRandom01)
{
    return frac(sin(clumpRandom01 * 127.1 + bladeRandom01 * 311.7 + seedNorm * 74.7) * 43758.5453);
}

// Retorna 0=Young, 1=Adult, 2=Mature, 3=Dry
float EvaluateGrassMaturityStage(float seedNorm, float clumpRandom01, float bladeRandom01, float4 cdfThresholds)
{
    float u = ComputeGrassMaturityHash01(seedNorm, clumpRandom01, bladeRandom01);
    if (u < cdfThresholds.x) return 0.0;
    if (u < cdfThresholds.y) return 1.0;
    if (u < cdfThresholds.z) return 2.0;
    return 3.0;
}

void GetGrassMaturityGeometryParams(
    float stageF,
    out float outHeightScale,
    out float outWidthScale,
    out float outCurvScale,
    out float outTipWeightScale,
    out float outStiffnessDelta)
{
    if (stageF < 0.5) // Young
    {
        outHeightScale = 0.72;
        outWidthScale = 0.82;
        outCurvScale = 0.55;
        outTipWeightScale = 0.35;
        outStiffnessDelta = 0.22;
    }
    else if (stageF < 1.5) // Adult
    {
        outHeightScale = 1.0;
        outWidthScale = 1.0;
        outCurvScale = 1.0;
        outTipWeightScale = 1.0;
        outStiffnessDelta = 0.0;
    }
    else if (stageF < 2.5) // Mature
    {
        outHeightScale = 1.16;
        outWidthScale = 1.10;
        outCurvScale = 1.35;
        outTipWeightScale = 1.45;
        outStiffnessDelta = -0.16;
    }
    else // Dry
    {
        outHeightScale = 0.94;
        outWidthScale = 0.78;
        outCurvScale = 1.55;
        outTipWeightScale = 1.65;
        outStiffnessDelta = -0.25;
    }
}

void ApplyGrassMaturityColorAndOptics(
    float stageF,
    float height01,
    float colorStrength,
    inout float3 baseColor,
    inout float spTranslucency,
    inout float spRoughness,
    inout float spAniso)
{
    float s = saturate(colorStrength);
    if (s <= 1e-4) return;

    float3 tint = float3(1.0, 1.0, 1.0);
    float satScale = 1.0;
    float transScale = 1.0;
    float roughDelta = 0.0;
    float anisoScale = 1.0;

    if (stageF < 0.5) // Young
    {
        tint = float3(1.06, 1.14, 0.88);
        satScale = 1.12;
        transScale = 1.22;
        roughDelta = -0.08;
        anisoScale = 1.12;
    }
    else if (stageF >= 1.5 && stageF < 2.5) // Mature (ponta levemente aquecida)
    {
        float tipMix = smoothstep(0.35, 0.95, saturate(height01));
        tint = lerp(float3(1.0, 1.0, 1.0), float3(1.10, 1.01, 0.80), tipMix);
        satScale = lerp(1.0, 0.92, tipMix);
        transScale = 0.88;
        roughDelta = 0.08;
        anisoScale = 0.82;
    }
    else if (stageF >= 2.5) // Dry (tom palha fosco)
    {
        tint = float3(1.24, 1.04, 0.66);
        satScale = 0.52;
        transScale = 0.35;
        roughDelta = 0.28;
        anisoScale = 0.30;
    }

    float luma = dot(baseColor, float3(0.2126, 0.7152, 0.0722));
    float3 modColor = saturate(lerp(float3(luma, luma, luma), baseColor, satScale) * tint);
    baseColor = lerp(baseColor, modColor, s);
    spTranslucency *= lerp(1.0, transScale, s);
    spRoughness = clamp(spRoughness + roughDelta * s, 0.05, 1.0);
    spAniso *= lerp(1.0, anisoScale, s);
}

// Dobra transversal em V + nervura central por normais no fragment shader (zero triangulos extras)
float3 ApplyGrassMidribAndVFoldNormal(
    float3 normalWS,
    float3 tangentWS,
    float acrossSigned,
    float height01,
    float farMask,
    float fillMask,
    float midribStrength)
{
    float s = saturate(midribStrength) * (1.0 - saturate(farMask) * 0.85) * (1.0 - saturate(fillMask) * 0.80);
    if (s <= 1e-4)
        return normalWS;

    float3 sideVec = cross(tangentWS, normalWS);
    float sideLenSq = dot(sideVec, sideVec);
    if (sideLenSq <= 1e-6)
        return normalWS;
    float3 sideWS = sideVec * rsqrt(sideLenSq);

    // Transicao suave no centro (nervura central) e inclinacao oposta nas duas metades do V
    float vSlope = clamp(acrossSigned * 3.5, -1.0, 1.0);
    float midribCrease = exp(-abs(acrossSigned) * 7.0) * 0.28 * sign(acrossSigned);
    float env = sin(saturate(height01) * 3.14159265);
    float tilt = (vSlope * 0.42 + midribCrease) * s * env;

    return normalize(normalWS + sideWS * tilt);
}

#endif
