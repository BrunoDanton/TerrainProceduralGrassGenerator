#ifndef GRASS_TERRAIN_BLEND_BRIDGE_INCLUDED
#define GRASS_TERRAIN_BLEND_BRIDGE_INCLUDED

#include "GrassColorCommon.hlsl"

// Uniforms globais/por-terreno de Campo Continuo (compatíveis com ShaderGraph sem alterar assinaturas de portas)
TEXTURE2D(_GrassCoverageMap);
SAMPLER(sampler_GrassCoverageMap);
TEXTURE2D(_GrassMeanColorMap);
SAMPLER(sampler_GrassMeanColorMap);

float _ContinuousFieldEnabled;
float _HasGrassCoverageMap;
float _HasGrassMeanColorMap;
float _GroundCoverageStrength;
float _GroundPaletteInfluence;
float _NearGroundCoverageWeight;
float4 _GlobalMeanVegetationColor;
float4 _ContinuousTerrainWorldPos;
float4 _ContinuousTerrainWorldSize;
float _UseHorizontalDistanceMetric;
float4 _GrassSpeciesColorParams[16];     // x=terrainInfluence, y=maxHue, z=maxSat, w=maxVal
float4 _GrassSpeciesVariationParams[16]; // x=regional, y=clump, z=blade, w=validFlag (1 = preenchido)

void EvaluateGrassDistanceFade_float(float3 deformedOS, float4 rootOS,
    float enabled, float startD, float endD, float variation,
    out float3 positionOS, out float fade, out float distanceToCamera)
{
    positionOS = deformedOS;
    fade = 0.0;
    distanceToCamera = 0.0;
#if !SHADERGRAPH_PREVIEW
    float3 rootAbsWS = GetAbsolutePositionWS(TransformObjectToWorld(rootOS.xyz));
    float3 camAbsWS = GetAbsolutePositionWS(GetCameraPositionWS());
    float3 delta = rootAbsWS - camAbsWS;
    if (_UseHorizontalDistanceMetric > 0.5) delta.y = 0.0;
    distanceToCamera = length(delta);
    float lo = max(0.0, startD);
    float shift = saturate(rootOS.w) * max(variation, 0.0);
    fade = smoothstep(lo, max(lo + 0.001, endD), distanceToCamera + shift) * saturate(enabled);
    positionOS = lerp(deformedOS, rootOS.xyz, fade);
#endif
}

void EvaluateGrassTerrainBlend_float(
    float4 TerrainColorSample,
    float HasTerrainColorMap,
    float4 TerrainNormalSample,
    float HasTerrainNormalMap,
    float4 VertexColor,
    float3 BladeNormalWS,
    float3 RootWorldPos,
    float CameraDistance,
    float BladeRandom01,
    float ColorSourceMode,
    float4 PaletteSample,
    float TerrainColorInfluence,
    float RegionalVariationScale,
    float4 VariationStrengths,
    float4 MaxHsvShifts,
    float4 GlobalTint,
    float GlobalIntensity,
    float GlobalSaturation,
    float RootBlendStrength,
    float RootBlendHeight,
    float ColorBlendStart,
    float ColorBlendEnd,
    float DistanceBlendStrength,
    float RootNormalBlendStrength,
    float DistanceNormalBlendStrength,
    float MeshHasBakedTerrainColor,
    float4 FallbackGrassColor,
    float GeomFadeEnabled,
    float GeomFadeStart,
    float GeomFadeEnd,
    float GeomFadeVariation,
    float DebugMode,
    out float3 BaseColor,
    out float Occlusion,
    out float3 NormalWS)
{
    float3 camWS = GetAbsolutePositionWS(GetCameraPositionWS());
    float distXZ = length(RootWorldPos.xz - camWS.xz);
    float metricDist = lerp(CameraDistance, distXZ, step(0.5, _UseHorizontalDistanceMetric));

    float4 covSample = float4(1.0, 1.0, 0.5, 1.0);
    float3 meanVeg = _GlobalMeanVegetationColor.rgb;
    if (dot(meanVeg, meanVeg) < 1e-5)
        meanVeg = PaletteSample.rgb;

    if (_ContinuousFieldEnabled > 0.5)
    {
        float2 safeSize = max(_ContinuousTerrainWorldSize.xz, float2(0.0001, 0.0001));
        float2 uv = saturate((RootWorldPos.xz - _ContinuousTerrainWorldPos.xz) / safeSize);
        if (_HasGrassCoverageMap > 0.5)
            covSample = SAMPLE_TEXTURE2D(_GrassCoverageMap, sampler_GrassCoverageMap, uv);
        if (_HasGrassMeanColorMap > 0.5)
            meanVeg = SAMPLE_TEXTURE2D(_GrassMeanColorMap, sampler_GrassMeanColorMap, uv).rgb;
    }

    // Resolve parametros cromaticos POR ESPECIE a partir do indice codificado em PaletteSample.a (paridade com IndirectInstanced)
    int spIdx = PaletteSample.a < 0.99 ? clamp((int)floor(PaletteSample.a * 16.0), 0, 15) : 0;
    float4 spColParams = _GrassSpeciesColorParams[spIdx];
    float4 spVarParams = _GrassSpeciesVariationParams[spIdx];
    float hasSpParams = step(0.5, spVarParams.w);
    float effTerrainInfluence = lerp(TerrainColorInfluence, spColParams.x, hasSpParams);
    float3 effMaxHsv = lerp(MaxHsvShifts.xyz, spColParams.yzw, hasSpParams);
    float3 effVarStr = lerp(VariationStrengths.xyz, spVarParams.xyz, hasSpParams);

    EvaluateGrassSurfaceContinuous(
        TerrainColorSample.rgb,
        HasTerrainColorMap,
        TerrainNormalSample.xyz,
        HasTerrainNormalMap,
        VertexColor,
        BladeNormalWS,
        RootWorldPos,
        metricDist,
        metricDist,
        BladeRandom01,
        frac(BladeRandom01 * 17.31 + dot(RootWorldPos.xz, float2(0.37, 0.73))),
        ColorSourceMode,
        PaletteSample.rgb,
        effTerrainInfluence,
        RegionalVariationScale,
        effVarStr,
        effMaxHsv,
        GlobalTint.rgb,
        GlobalIntensity,
        GlobalSaturation,
        RootBlendStrength,
        RootBlendHeight,
        ColorBlendStart,
        ColorBlendEnd,
        DistanceBlendStrength,
        RootNormalBlendStrength,
        DistanceNormalBlendStrength,
        MeshHasBakedTerrainColor,
        FallbackGrassColor.rgb,
        GeomFadeEnabled,
        GeomFadeStart,
        GeomFadeEnd,
        GeomFadeVariation,
        DebugMode,
        0.0,
        5.0,
        0.0,
        _ContinuousFieldEnabled,
        covSample,
        _HasGrassCoverageMap,
        meanVeg,
        _GroundCoverageStrength,
        _GroundPaletteInfluence,
        _NearGroundCoverageWeight,
        BaseColor,
        Occlusion,
        NormalWS
    );
}

#endif
