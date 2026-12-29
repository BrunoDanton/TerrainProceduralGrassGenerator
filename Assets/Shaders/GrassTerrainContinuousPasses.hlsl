#ifndef GRASS_TERRAIN_CONTINUOUS_PASSES_INCLUDED
#define GRASS_TERRAIN_CONTINUOUS_PASSES_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitPasses.hlsl"
#include "GrassColorCommon.hlsl"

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
float _ColorBlendStart;
float _ColorBlendEnd;
float4 _GlobalMeanVegetationColor;
float4 _ContinuousTerrainWorldPos;
float4 _ContinuousTerrainWorldSize;
float _DebugVisualizationMode;
float _UseHorizontalDistanceMetric;

void ApplyContinuousFieldToTerrainAlbedo(
    float3 worldPos,
    float2 terrainUVFallback,
    inout half3 albedo,
    out bool outUseUnlitDebug,
    out half3 outDebugColor)
{
    outUseUnlitDebug = false;
    outDebugColor = half3(0.0h, 0.0h, 0.0h);

    if (_ContinuousFieldEnabled < 0.5 && _DebugVisualizationMode < 5.5)
        return;

    float2 covUV = terrainUVFallback;
    if (_ContinuousTerrainWorldSize.x > 0.001 && _ContinuousTerrainWorldSize.z > 0.001)
    {
        covUV = saturate((worldPos.xz - _ContinuousTerrainWorldPos.xz) / _ContinuousTerrainWorldSize.xz);
    }

    float4 covSample = _HasGrassCoverageMap > 0.5
        ? SAMPLE_TEXTURE2D(_GrassCoverageMap, sampler_GrassCoverageMap, covUV)
        : float4(0.0, 0.0, 0.5, 0.0);

    float3 meanVeg = _HasGrassMeanColorMap > 0.5
        ? SAMPLE_TEXTURE2D(_GrassMeanColorMap, sampler_GrassMeanColorMap, covUV).rgb
        : _GlobalMeanVegetationColor.rgb;

    float3 camWS = GetAbsolutePositionWS(GetCameraPositionWS());
    float dist3D = distance(worldPos, camWS);
    float distXZ = length(worldPos.xz - camWS.xz);
    float metricDist = lerp(dist3D, distXZ, step(0.5, _UseHorizontalDistanceMetric));

    float3 fieldAlbedo;
    float3 groundAlbedo;
    float distT;
    EvaluateContinuousFieldReferenceAlbedo(
        albedo,
        meanVeg,
        covSample.r,
        covSample.a,
        _GroundCoverageStrength,
        _GroundPaletteInfluence,
        _NearGroundCoverageWeight,
        metricDist,
        _ColorBlendStart,
        _ColorBlendEnd,
        fieldAlbedo,
        groundAlbedo,
        distT
    );

    if (_ContinuousFieldEnabled > 0.5)
    {
        albedo = (half3)groundAlbedo;
    }

    // Diagnostico unificado tambem na superficie do Terrain (6=Mascara exclusao, 7=Cobertura, 8=Cor final sem luz)
    if (_DebugVisualizationMode >= 5.5 && _DebugVisualizationMode < 6.5)
    {
        outUseUnlitDebug = true;
        outDebugColor = (half3)lerp(float3(0.85, 0.12, 0.12), float3(0.15, 0.85, 0.25), saturate(covSample.a));
    }
    else if (_DebugVisualizationMode >= 6.5 && _DebugVisualizationMode < 7.5)
    {
        outUseUnlitDebug = true;
        float covVis = saturate(covSample.r * covSample.a);
        outDebugColor = (half3)lerp(float3(0.08, 0.12, 0.35), lerp(float3(0.15, 0.82, 0.30), float3(0.98, 0.92, 0.18), covVis), covVis);
    }
    else if (_DebugVisualizationMode >= 7.5)
    {
        outUseUnlitDebug = true;
        outDebugColor = albedo;
    }
}

#ifdef TERRAIN_GBUFFER
GBufferFragOutput SplatmapFragmentContinuous(Varyings IN)
#else
void SplatmapFragmentContinuous(
    Varyings IN
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
#endif
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
#ifdef _ALPHATEST_ON
    ClipHoles(IN.uvMainAndLM.xy);
#endif

    half3 normalTS = half3(0.0h, 0.0h, 1.0h);
#ifdef TERRAIN_SPLAT_BASEPASS
    half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uvMainAndLM.xy).rgb;
    half smoothness = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uvMainAndLM.xy).a;
    half metallic = SAMPLE_TEXTURE2D(_MetallicTex, sampler_MetallicTex, IN.uvMainAndLM.xy).r;
    half alpha = 1;
    half occlusion = 1;
#else
    half4 hasMask = half4(_LayerHasMask0, _LayerHasMask1, _LayerHasMask2, _LayerHasMask3);
    half4 masks[4];
    ComputeMasks(masks, hasMask, IN);

    float2 splatUV = (IN.uvMainAndLM.xy * (_Control_TexelSize.zw - 1.0f) + 0.5f) * _Control_TexelSize.xy;
    half4 splatControl = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);

    half alpha = dot(splatControl, 1.0h);
#ifdef _TERRAIN_BLEND_HEIGHT
    if (_NumLayersCount <= 4)
        HeightBasedSplatModify(splatControl, masks);
#endif

    half weight;
    half4 mixedDiffuse;
    half4 defaultSmoothness;
    SplatmapMix(IN.uvMainAndLM, IN.uvSplat01, IN.uvSplat23, splatControl, weight, mixedDiffuse, defaultSmoothness, normalTS);
    half3 albedo = mixedDiffuse.rgb;

    half4 defaultMetallic = half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3);
    half4 defaultOcclusion = half4(_MaskMapRemapScale0.g, _MaskMapRemapScale1.g, _MaskMapRemapScale2.g, _MaskMapRemapScale3.g) +
                            half4(_MaskMapRemapOffset0.g, _MaskMapRemapOffset1.g, _MaskMapRemapOffset2.g, _MaskMapRemapOffset3.g);

    half4 maskSmoothness = half4(masks[0].a, masks[1].a, masks[2].a, masks[3].a);
    defaultSmoothness = lerp(defaultSmoothness, maskSmoothness, hasMask);
    half smoothness = dot(splatControl, defaultSmoothness);

    half4 maskMetallic = half4(masks[0].r, masks[1].r, masks[2].r, masks[3].r);
    defaultMetallic = lerp(defaultMetallic, maskMetallic, hasMask);
    half metallic = dot(splatControl, defaultMetallic);

    half4 maskOcclusion = half4(masks[0].g, masks[1].g, masks[2].g, masks[3].g);
    defaultOcclusion = lerp(defaultOcclusion, maskOcclusion, hasMask);
    half occlusion = dot(splatControl, defaultOcclusion);
#endif

    InputData inputData;
    InitializeInputData(IN, normalTS, inputData);
    SetupTerrainDebugTextureData(inputData, IN.uvMainAndLM.xy);

#if defined(_DBUFFER)
    half3 specular = half3(0.0h, 0.0h, 0.0h);
    ApplyDecal(IN.clipPos,
        albedo,
        specular,
        inputData.normalWS,
        metallic,
        occlusion,
        smoothness);
#endif

    // Aplica mistura continua de campo ANTES da iluminacao URP (compartilhada com a grama)
    bool useUnlitDebug;
    half3 debugColor;
    float3 absWorldPos = GetAbsolutePositionWS(inputData.positionWS);
    ApplyContinuousFieldToTerrainAlbedo(absWorldPos, IN.uvMainAndLM.xy, albedo, useUnlitDebug, debugColor);

    InitializeBakedGIData(IN, inputData);

#ifdef TERRAIN_GBUFFER
    BRDFData brdfData;
    InitializeBRDFData(albedo, metallic, half3(0.0h, 0.0h, 0.0h), smoothness, alpha, brdfData);

    half4 color;
    Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI, inputData.shadowMask);
    color.rgb = GlobalIllumination(brdfData, (BRDFData)0, 0, inputData.bakedGI, occlusion, inputData.positionWS,
                                   inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV);
    color.a = alpha;
    SplatmapFinalColor(color, inputData.fogCoord);

    brdfData.albedo.rgb *= alpha;
    brdfData.diffuse.rgb *= alpha;
    brdfData.specular.rgb *= alpha;
    brdfData.reflectivity *= alpha;
    inputData.normalWS = inputData.normalWS * alpha;
    smoothness *= alpha;

    return PackGBuffersBRDFData(brdfData, inputData, smoothness, color.rgb, occlusion);
#else
    if (useUnlitDebug)
    {
        outColor = half4(debugColor, 1.0h);
#ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
#endif
        return;
    }

    half4 color = UniversalFragmentPBR(inputData, albedo, metallic, half3(0.0h, 0.0h, 0.0h), smoothness, occlusion, half3(0, 0, 0), alpha);
    SplatmapFinalColor(color, inputData.fogCoord);
    outColor = half4(color.rgb, 1.0h);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
#endif
}

#endif
