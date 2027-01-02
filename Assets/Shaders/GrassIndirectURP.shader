Shader "Grass/IndirectURP"
{
    Properties
    {
        _Smoothness ("Smoothness", Range(0, 1)) = 0.2
        _WindParams ("Wind Params", Vector) = (0.707, 0.3, 0.707, 0)
        _WindStrength ("Wind Strength", Float) = 0.5
        _InteractionPos ("Interaction Pos", Vector) = (0, 0, 0, 1)
        _InteractionRadius ("Interaction Radius", Float) = 3.0
        _GrassInteractorCount ("Grass Interactor Count", Float) = 0
        _InteractionBendParams ("Interaction Bend Params (MaxRad, Falloff, RootStiff, Compression)", Vector) = (1.309, 2.0, 0.8, 0.15)
        _InteractionLodParams ("Interaction LOD Params (FullDist, TrailOnlyDist, MaxDist, FadeWidth)", Vector) = (35.0, 75.0, 110.0, 10.0)
        _GrassTrailMap ("Grass Trail Map (RGBAHalf)", 2D) = "black" {}
        _GrassTrailMapParams ("Grass Trail Map Params (OriginX, OriginZ, InvWorldSize, Strength)", Vector) = (0, 0, 0, 0)
        _EnableInteraction ("Enable Interaction", Float) = 1.0
        _CameraPosWS ("Camera Position WS", Vector) = (0, 0, 0, 1)

        _TerrainColorMap ("Terrain Color Map", 2D) = "white" {}
        _HasTerrainColorMap ("Has Terrain Color Map", Float) = 0
        _TerrainNormalMap ("Terrain Normal Map", 2D) = "bump" {}
        _HasTerrainNormalMap ("Has Terrain Normal Map", Float) = 0
        _TerrainWorldPosition ("Terrain World Position", Vector) = (0, 0, 0, 0)
        _TerrainWorldSize ("Terrain World Size", Vector) = (512, 600, 512, 0)

        _GrassPaletteLUT ("Grass Palette LUT", 2D) = "white" {}
        _GrassPaletteCount ("Grass Palette Count", Float) = 1
        _ColorSourceMode ("Color Source Mode", Float) = 0
        _TerrainColorInfluence ("Terrain Color Influence", Range(0, 1)) = 0.35
        _RegionalVariationScale ("Regional Variation Scale", Float) = 12.0
        _VariationStrengths ("Variation Strengths", Vector) = (0.15, 0.12, 0.08, 0)
        _MaxHsvShifts ("Max HSV Shifts", Vector) = (0.04, 0.12, 0.15, 0)
        _GlobalGrassTint ("Global Grass Tint", Color) = (1, 1, 1, 1)
        _GlobalGrassIntensity ("Global Grass Intensity", Float) = 1.0
        _GlobalGrassSaturation ("Global Grass Saturation", Float) = 1.0

        _GrassCoverageMap ("Grass Coverage Map (Linear)", 2D) = "white" {}
        _HasGrassCoverageMap ("Has Grass Coverage Map", Float) = 0
        _GrassMeanColorMap ("Grass Mean Color Map (sRGB)", 2D) = "white" {}
        _HasGrassMeanColorMap ("Has Grass Mean Color Map", Float) = 0
        _ContinuousFieldEnabled ("Continuous Field Enabled", Float) = 0
        _GroundCoverageStrength ("Ground Coverage Strength", Range(0, 1)) = 0.85
        _GroundPaletteInfluence ("Ground Palette Influence", Range(0, 1)) = 0.85
        _NearGroundCoverageWeight ("Near Ground Coverage Weight", Range(0, 1)) = 0.35
        _GlobalMeanVegetationColor ("Global Mean Vegetation Color", Color) = (0.28, 0.50, 0.16, 1)

        _DistanceFadeEnabled ("Distance Fade Enabled", Float) = 1
        _DistanceFadeStart ("Distance Fade Start", Float) = 50
        _DistanceFadeEnd ("Distance Fade End", Float) = 90
        _DistanceFadeVariation ("Distance Fade Variation", Float) = 4

        _RootBlendStrength ("Root Blend Strength", Range(0, 1)) = 1
        _RootBlendHeight ("Root Blend Height", Range(0, 1)) = 0.4
        _ColorBlendStart ("Color Blend Start", Float) = 30
        _ColorBlendEnd ("Color Blend End", Float) = 90
        _DistanceColorBlendStrength ("Distance Color Blend Strength", Range(0, 1)) = 1
        _RootNormalBlendStrength ("Root Normal Blend Strength", Range(0, 1)) = 0.6
        _DistanceNormalBlendStrength ("Distance Normal Blend Strength", Range(0, 1)) = 1.0
        _MeshHasBakedTerrainColor ("Mesh Has Baked Terrain Color", Float) = 0
        _FallbackGrassColor ("Fallback Grass Color", Color) = (0.28, 0.48, 0.18, 1)
        _DebugVisualizationMode ("Debug Visualization Mode", Float) = 0
        _UseCompactInstances ("Use Compact 16B Instances", Float) = 0
        _CurrentLodBand ("Current LOD Band", Float) = 0
        _LodBandCount ("LOD Band Count", Float) = 5
        _UseHorizontalDistanceMetric ("Use Horizontal XZ Distance Metric", Float) = 0

        _WidthCompensationEnabled ("Width Compensation Enabled", Float) = 0
        _MaxWidthMultiplier ("Max Width Multiplier", Range(1, 2.5)) = 2.5
        _LodWidthCurveCount ("LOD Width Curve Count", Float) = 0
        _BladeCurvatureStrength ("Blade Curvature Strength", Range(0, 0.8)) = 0
        _BladeCurvatureVariation ("Blade Curvature Variation", Range(0, 1)) = 0.35
        _BladeTwistDegrees ("Blade Twist Degrees", Range(0, 120)) = 0
        _BladeTwistVariation ("Blade Twist Variation", Range(0, 1)) = 0.35
        _LayerFadeRange ("Enrichment Layer Fade Range", Vector) = (99999, 99999, 0, 0)
        _SmoothLodFlags ("Smooth LOD Flags (Enable, PerRoot, DensityFade, GeomMorph)", Vector) = (1, 1, 1, 1)
        _SmoothLodParams ("Smooth LOD Params (Jitter, Softness, WidthStrength, ContWidth)", Vector) = (0.15, 0.08, 0.85, 1)
        _SmoothLodBandCount ("Smooth LOD Band Count", Float) = 0
        [HideInInspector] _CommandStartOffset ("Command Start Offset", Float) = 0
        [HideInInspector] _SrcBlend ("Src Blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst Blend", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "UnityIndirect.cginc"
        #include "GrassColorCommon.hlsl"

        struct GrassInstanceGPU
        {
            float3 rootRelativeToTerrain;
            uint yawAndRandomPacked;
            float scale;
            uint colorRGBA8;
            uint normalOct16x2;
            uint profileAndFlags;
        };

        struct GrassChunkTransformGPU
        {
            float4 originAndScaleMin;
            float4 extentAndScaleRange;
        };

        #ifdef _GRASS_COMPACT_INSTANCES
        StructuredBuffer<uint4> _GrassCompactInstances;
        StructuredBuffer<GrassChunkTransformGPU> _GrassChunkTransforms;
        #else
        StructuredBuffer<GrassInstanceGPU> _GrassInstances;
        #endif
        StructuredBuffer<uint> _GrassChunkInteractorMasks;

        TEXTURE2D(_TerrainColorMap);
        SAMPLER(sampler_TerrainColorMap);
        TEXTURE2D(_TerrainNormalMap);
        SAMPLER(sampler_TerrainNormalMap);
        TEXTURE2D(_GrassPaletteLUT);
        SAMPLER(sampler_GrassPaletteLUT);
        TEXTURE2D(_GrassCoverageMap);
        SAMPLER(sampler_GrassCoverageMap);
        TEXTURE2D(_GrassMeanColorMap);
        SAMPLER(sampler_GrassMeanColorMap);
        TEXTURE2D(_GrassTrailMap);
        SAMPLER(sampler_GrassTrailMap);

        float4 _GrassSpeciesColorParams[16];     // x=terrainInf, y=maxHue, z=maxSat, w=maxVal
        float4 _GrassSpeciesVariationParams[16]; // x=regStr, y=clumpStr, z=bladeStr, w=validFlag
        float4 _GrassSpeciesShapeParams[16];     // x=curvature, y=maxTwistDeg, z=stiffness, w=useCustomShape
        float4 _GrassSpeciesTrailParams[16];     // x=recoveryTimeSec, y=elasticity, z=damping, w=trampleRetention
        float4 _GrassSpeciesLightingParams[16];  // x=translucency, y=roughness, z=anisoSpec, w=clumpDensityAo
        float4 _GrassSpeciesMaturityParams[16];  // x=tYoung, y=tAdult, z=tMature, w=1.0 (CDF acumulada)
        float4 _LodWidthCurvePoints[12];         // x=bandMidDist, y=widthMult, z=bandLower, w=bandUpper
        float4 _LodSmoothBandParams[12];         // x=maxDist, y=densityFrac, z=geomTier, w=widthMult
        float4 _LodSmoothTransitionWindows[12];  // x=transStart, y=transEnd, z=nextDensityFrac, w=nextGeomTier
        float4 _GrassInteractorPosRadius[16];    // xyz=worldCenter, w=radius
        float4 _GrassInteractorVelStrength[16];  // xyz=velPushDir*speedNorm*inf, w=effectiveStrength
        float4 _GrassInteractorShapeParams[16];  // x=shapeType(0=Sphere,1=Capsule,2=Box), yzw=halfHeight/extents

        CBUFFER_START(UnityPerMaterial)
            float _Smoothness;
            float4 _WindParams;
            float _WindStrength;
            float4 _InteractionPos;
            float _InteractionRadius;
            float _GrassInteractorCount;
            float _ChunkInteractorMask;
            float _HasPerChunkInteractorMasks;
            float4 _InteractionBendParams;
            float4 _InteractionLodParams;
            float4 _GrassTrailMapParams;

            float _HasTerrainColorMap;
            float _HasTerrainNormalMap;
            float4 _TerrainWorldPosition;
            float4 _TerrainWorldSize;

            float _GrassPaletteCount;
            float _ColorSourceMode;
            float _TerrainColorInfluence;
            float _RegionalVariationScale;
            float4 _VariationStrengths;
            float4 _MaxHsvShifts;
            float4 _GlobalGrassTint;
            float _GlobalGrassIntensity;
            float _GlobalGrassSaturation;

            float _HasGrassCoverageMap;
            float _HasGrassMeanColorMap;
            float _ContinuousFieldEnabled;
            float _GroundCoverageStrength;
            float _GroundPaletteInfluence;
            float _NearGroundCoverageWeight;
            float4 _GlobalMeanVegetationColor;

            float _DistanceFadeEnabled;
            float _DistanceFadeStart;
            float _DistanceFadeEnd;
            float _DistanceFadeVariation;

            float _RootBlendStrength;
            float _RootBlendHeight;
            float _ColorBlendStart;
            float _ColorBlendEnd;
            float _DistanceColorBlendStrength;
            float _RootNormalBlendStrength;
            float _DistanceNormalBlendStrength;
            float _MeshHasBakedTerrainColor;
            float4 _FallbackGrassColor;
            float _DebugVisualizationMode;
            float _UseCompactInstances;
            float _CurrentLodBand;
            float _LodBandCount;
            float _UseHorizontalDistanceMetric;
            float _WidthCompensationEnabled;
            float _MaxWidthMultiplier;
            float _LodWidthCurveCount;
            float _BladeCurvatureStrength;
            float _BladeCurvatureVariation;
            float _BladeTwistDegrees;
            float _BladeTwistVariation;
            float4 _LayerFadeRange;
            float4 _SmoothLodFlags;
            float4 _SmoothLodParams;
            float _SmoothLodBandCount;
            float _CommandStartOffset;
            float4 _GrassLightingParams;   // x=enabled, y=translucencyIntensity, z=translucencyPower, w=aoStrength
            float4 _GrassLightingParams2;  // x=anisoIntensity, y=anisoShift, z=0, w=0
            float4 _GrassTranslucencyTint; // rgb=tint linear
            float4 _GrassMaturityParams;   // x=enabled, y=vFoldStrength, z=midribNormalStrength, w=widthProfileStrength
            float4 _GrassMaturityParams2;  // x=tipWeightStrength, y=maturityColorStrength, z=seedNorm, w=0
        CBUFFER_END

        void EvaluateSmoothLodForRoot(
            float rootDist,
            float clumpRandom01,
            float currentBandF,
            out float outEffectiveDensity,
            out float outDensityVis,
            out float outGeomMorph,
            out float outMorphTargetTier,
            out float outContinuousWidth,
            out float outTransitionHeat)
        {
            int count = min(12, (int)round(_SmoothLodBandCount));
            int curIdx = clamp((int)round(currentBandF), 0, max(0, count - 1));
            float maxCap = clamp(_MaxWidthMultiplier, 1.0, 2.5);

            outEffectiveDensity = 1.0;
            outDensityVis = 1.0;
            outGeomMorph = 0.0;
            outMorphTargetTier = 0.0;
            outContinuousWidth = 1.0;
            outTransitionHeat = 0.0;

            if (_SmoothLodFlags.x < 0.5 || count <= 1)
                return;

            float d = max(0.0, rootDist);
            float rand01 = saturate(clumpRandom01);
            float jitterRatio = saturate(_SmoothLodParams.x);
            float contDensity = _LodSmoothBandParams[0].y;
            float curBandGeomTier = _LodSmoothBandParams[curIdx].z;
            float curBandRefDensity = max(0.001, _LodSmoothBandParams[curIdx].y);
            float maxHeat = 0.0;

            [loop]
            for (int i = 0; i < count - 1; i++)
            {
                float4 win = _LodSmoothTransitionWindows[i];
                float winW = max(0.05, win.y - win.x);
                // Interrupção antecipada: janelas são crescentes, se mesmo o jitter máximo está antes de win.x, encerra
                if (d + winW * jitterRatio <= win.x)
                    break;

                float jitter = (rand01 - 0.5) * 2.0 * winW * jitterRatio;
                float u = smoothstep(win.x, win.y, d + jitter);

                contDensity = lerp(contDensity, win.z, u);

                float bandHeat = 4.0 * u * (1.0 - u);
                maxHeat = max(maxHeat, bandHeat);

                if (i == curIdx && _SmoothLodFlags.w > 0.5 && win.w > curBandGeomTier + 0.5)
                {
                    outGeomMorph = u;
                    outMorphTargetTier = win.w;
                }
            }

            outEffectiveDensity = clamp(contDensity, 0.01, 1.0);
            outTransitionHeat = saturate(maxHeat);

            if (_SmoothLodFlags.z > 0.5)
            {
                float relTarget = saturate(outEffectiveDensity / curBandRefDensity);
                if (relTarget >= 0.999)
                {
                    outDensityVis = 1.0;
                }
                else if (relTarget <= 0.001)
                {
                    outDensityVis = 0.0;
                }
                else
                {
                    float halfSoft = max(0.005, _SmoothLodParams.y * 0.5);
                    outDensityVis = smoothstep(rand01 - halfSoft, rand01 + halfSoft, relTarget);
                }
            }

            if (_SmoothLodParams.w > 0.5)
            {
                float rsqrtComp = rsqrt(max(outEffectiveDensity, 0.1));
                outContinuousWidth = lerp(1.0, clamp(rsqrtComp, 1.0, maxCap), saturate(_SmoothLodParams.z));
            }
        }

        float EvaluateDistanceWidthMultiplier(float dist)
        {
            float maxCap = clamp(_MaxWidthMultiplier, 1.0, 2.5);
            float d = max(0.0, dist);
            float prevMid = _LodWidthCurvePoints[0].x;
            float prevW = clamp(_LodWidthCurvePoints[0].y, 1.0, maxCap);
            float resultW = prevW;

            if (_WidthCompensationEnabled < 0.5 || _LodWidthCurveCount < 0.5) return 1.0;
            [loop]
            for (int i = 1; i < min(12, (int)_LodWidthCurveCount); i++)
            {
                float mid = _LodWidthCurvePoints[i].x;
                float w = clamp(_LodWidthCurvePoints[i].y, 1.0, maxCap);
                float span = max(0.001, mid - prevMid);
                float segT = saturate((d - prevMid) / span);
                if (d <= mid) return lerp(prevW, w, segT);
                resultW = w;
                prevMid = mid;
                prevW = w;
            }

            return resultW;
        }

        float3 UnpackNormalOctahedral(uint packed)
        {
            float2 oct = float2(packed & 0xFFFFu, (packed >> 16) & 0xFFFFu) / 65535.0 * 2.0 - 1.0;
            float3 n = float3(oct.x, 1.0 - abs(oct.x) - abs(oct.y), oct.y);
            if (n.y < 0.0)
            {
                float2 signNotZero = float2(n.x >= 0.0 ? 1.0 : -1.0, n.z >= 0.0 ? 1.0 : -1.0);
                float2 folded = (1.0 - abs(n.zx)) * signNotZero;
                n.x = folded.x;
                n.z = folded.y;
            }
            return normalize(n);
        }

        float4 UnpackColorRGBA8(uint packed)
        {
            return float4(
                float(packed & 0xFFu),
                float((packed >> 8) & 0xFFu),
                float((packed >> 16) & 0xFFu),
                float((packed >> 24) & 0xFFu)
            ) / 255.0;
        }

        void BuildSlopeBasis(float3 terrainNormal, float blend, out float3 rightAxis, out float3 upAxis, out float3 forwardAxis)
        {
            upAxis = normalize(lerp(float3(0.0, 1.0, 0.0), normalize(terrainNormal), saturate(blend)));
            float3 refForward = abs(upAxis.z) < 0.999 ? float3(0.0, 0.0, 1.0) : float3(1.0, 0.0, 0.0);
            rightAxis = normalize(cross(upAxis, refForward));
            forwardAxis = cross(rightAxis, upAxis);
        }

        struct DecodedInstance
        {
            float3 pivotWS;
            float yaw;
            float scale;
            float clumpRandom01;
            float4 instColor;
            float3 terrainNormal;
            float normalBlend;
            uint profileIndex;
        };

        DecodedInstance DecodeInstance(uint svInstanceID)
        {
            InitIndirectDrawArgs(0);
            uint instanceIndex = GetIndirectInstanceID_Base(svInstanceID);

            DecodedInstance d;
            #ifdef _GRASS_COMPACT_INSTANCES
                uint cmdId = GetCommandID(0) + (uint)round(max(0.0, _CommandStartOffset));
                uint4 w = _GrassCompactInstances[instanceIndex];
                GrassChunkTransformGPU xf = _GrassChunkTransforms[cmdId];

                float nx = float(w.x & 0xFFFFu) / 65535.0;
                float nz = float((w.x >> 16) & 0xFFFFu) / 65535.0;
                float ny = float(w.y & 0xFFFFu) / 65535.0;

                d.pivotWS = _TerrainWorldPosition.xyz + xf.originAndScaleMin.xyz + float3(nx, ny, nz) * xf.extentAndScaleRange.xyz;
                d.yaw = (float((w.y >> 16) & 0xFFFFu) / 65535.0) * 6.28318530718;
                d.scale = xf.originAndScaleMin.w + (float(w.z & 0xFFu) / 255.0) * xf.extentAndScaleRange.w;
                d.clumpRandom01 = float((w.z >> 8) & 0xFFu) / 255.0;
                d.profileIndex = (w.z >> 16) & 0xFFu;
                d.normalBlend = float((w.z >> 24) & 0xFFu) / 255.0;
                d.terrainNormal = UnpackNormalOctahedral(w.w);

                float tintVar = lerp(0.86, 1.0, d.clumpRandom01);
                d.instColor = float4(tintVar, tintVar, tintVar, 1.0);
            #else
                GrassInstanceGPU inst = _GrassInstances[instanceIndex];
                d.pivotWS = _TerrainWorldPosition.xyz + inst.rootRelativeToTerrain;
                d.yaw = (float(inst.yawAndRandomPacked & 0xFFFFu) / 65535.0) * 6.28318530718;
                d.clumpRandom01 = float((inst.yawAndRandomPacked >> 16) & 0xFFFFu) / 65535.0;
                d.scale = inst.scale;
                d.instColor = UnpackColorRGBA8(inst.colorRGBA8);
                d.terrainNormal = UnpackNormalOctahedral(inst.normalOct16x2);
                d.profileIndex = inst.profileAndFlags & 0xFFu;
                d.normalBlend = float((inst.profileAndFlags >> 8) & 0xFFu) / 255.0;
            #endif
            return d;
        }

        struct ReconstructedBladeVertex
        {
            float3 positionWS;
            float3 normalWS;
            float3 tangentWS;
            float3 bladeRootWS;
            float4 vertexColor;
            float clumpRandom01;
            float bladeRandom01;
            float cameraDistance3D;
            float cameraDistanceXZ;
            float profileIndexF;
            float isRootFill;
            float lodTransitionHeat;
            float maturityStageF;
            float acrossSigned;
        };

        ReconstructedBladeVertex ReconstructGrassVertex(
            float3 localPos,
            float3 localNormal,
            float4 refVertColor,
            float2 uv0,
            float4 localBladeRootAndRand,
            float4 refBladeMeta, // x=isFill, y=windScale, z=shrinkStartDist, w=shrinkEndDist
            float4 lateralAndSeg, // xyz=lateralOffset em espaço do tufo, w=isSegmented
            float4 curveFrame,    // xyz=bladeForwardDir em espaço do tufo, w=totalBladeHeight
            float2 morphRatios,   // x=ratioToTier1Edge, y=ratioToTier2Edge (geomorphing geométrico completo)
            uint svInstanceID)
        {
            DecodedInstance inst = DecodeInstance(svInstanceID);

            float isFill = step(0.5, refBladeMeta.x);
            float windResponse = refBladeMeta.y > 0.0001 ? saturate(refBladeMeta.y) : (isFill > 0.5 ? 0.25 : 1.0);
            float height01 = saturate(refVertColor.a);
            float bladeRand = saturate(localBladeRootAndRand.w);

            float sinY, cosY;
            sincos(inst.yaw, sinY, cosY);

            float3 yawBladeRoot = float3(
                localBladeRootAndRand.x * cosY + localBladeRootAndRand.z * sinY,
                localBladeRootAndRand.y,
                -localBladeRootAndRand.x * sinY + localBladeRootAndRand.z * cosY
            ) * inst.scale;

            float3 basisR, basisU, basisF;
            BuildSlopeBasis(inst.terrainNormal, inst.normalBlend, basisR, basisU, basisF);

            float3 worldBladeRootOffset = basisR * yawBladeRoot.x + basisU * yawBladeRoot.y + basisF * yawBladeRoot.z;
            float3 bladeRootWS = inst.pivotWS + worldBladeRootOffset;

            // Métrica de distância unificada com Culling, Streaming, LOD e Terrain (0 = 3D, 1 = Horizontal XZ)
            float3 cameraWS = GetAbsolutePositionWS(GetCameraPositionWS());
            float3 lodEvalPosWS = lerp(inst.pivotWS, bladeRootWS, step(0.5, _SmoothLodFlags.y));
            float dist3D = distance(cameraWS, lodEvalPosWS);
            float distXZ = length(lodEvalPosWS.xz - cameraWS.xz);
            float metricDist = lerp(dist3D, distXZ, step(0.5, _UseHorizontalDistanceMetric));

            // 0. LOD contínuo por raiz (Sprint 07.1): densidade estocástica, geomorphing e largura contínua
            float effDensity, densityVis, geomMorph, morphTargetTier, continuousWidth, transitionHeat;
            EvaluateSmoothLodForRoot(
                metricDist,
                inst.clumpRandom01,
                _CurrentLodBand,
                effDensity,
                densityVis,
                geomMorph,
                morphTargetTier,
                continuousWidth,
                transitionHeat
            );

            // 0b. Maturidade determinística por raiz/folha e forma botânica (Sprint 15)
            bool maturityEnabled = _GrassMaturityParams.x > 0.5;
            float4 matCdf = _GrassSpeciesMaturityParams[min(inst.profileIndex, 15u)];
            float maturityStageF = maturityEnabled
                ? EvaluateGrassMaturityStage(_GrassMaturityParams2.z, inst.clumpRandom01, bladeRand, matCdf)
                : 1.0; // Adult neutro
            float matHScale = 1.0, matWScale = 1.0, matCurvScale = 1.0, matTipWScale = 1.0, matStiffDelta = 0.0;
            if (maturityEnabled)
            {
                GetGrassMaturityGeometryParams(maturityStageF, matHScale, matWScale, matCurvScale, matTipWScale, matStiffDelta);
            }
            float acrossSigned = clamp((uv0.x - 0.5) * 2.0, -1.0, 1.0);
            float longWidthFactor = 1.0;
            if (maturityEnabled && _GrassMaturityParams.w > 1e-4)
            {
                float swell = sin(height01 * 3.14159265) * (1.0 - 0.55 * height01);
                float taper = 1.0 - 0.22 * height01 * height01;
                longWidthFactor = lerp(1.0, (1.0 + 0.28 * swell) * taper, saturate(_GrassMaturityParams.w));
            }

            // 1. Compensação de largura lateral relativa ao centro de cada seção (preserva raiz, altura e afilamento)
            float curveWidth = EvaluateDistanceWidthMultiplier(metricDist);
            float maxCap = clamp(_MaxWidthMultiplier, 1.0, 2.5);
            float targetWidth = (_SmoothLodFlags.x > 0.5 && _SmoothLodParams.w > 0.5)
                ? clamp(max(curveWidth, continuousWidth), 1.0, maxCap)
                : curveWidth;
            float widthMult = lerp(targetWidth, 1.0, isFill) * lerp(matWScale * longWidthFactor, 1.0, isFill);
            // Geomorphing geométrico completo: projeta vértices excedentes exatamente sobre a aresta do LOD destino
            float hasMorphUv = step(0.001, morphRatios.x + morphRatios.y);
            float targetLatRatio = morphTargetTier >= 1.5 ? morphRatios.y : morphRatios.x;
            float morphedLatRatio = lerp(1.0, lerp(1.0, max(0.0, targetLatRatio), hasMorphUv), geomMorph);
            float3 scaledLateral = lateralAndSeg.xyz * (widthMult * morphedLatRatio);
            float3 rawSectionCenter = localPos - lateralAndSeg.xyz;
            // Escala de altura por maturidade em torno da raiz local (raiz estritamente fixa em t=0!)
            float3 sectionCenter = localBladeRootAndRand.xyz + (rawSectionCenter - localBladeRootAndRand.xyz) * lerp(matHScale, 1.0, isFill);
            float3 shapedLocalNormal = localNormal;

            // 2. Curva quadrática de Bézier + peso da ponta + torção axial progressiva + dobra em V (Sprints 06, 07.1 e 15)
            //    Raiz estritamente fixa em t=0; padrão 0 preserva perfis antigos; 1 triângulo conserva silhueta simples.
            float4 spShape = _GrassSpeciesShapeParams[min(inst.profileIndex, 15u)];
            float useSpShape = step(0.5, spShape.w);
            float effCurvStrength = lerp(_BladeCurvatureStrength, spShape.x, useSpShape) * matCurvScale;
            float effTwistDeg = lerp(_BladeTwistDegrees, spShape.y, useSpShape);
            float effStiffness = saturate(spShape.z + matStiffDelta);
            float stiffnessFactor = 1.0 - effStiffness * 0.75;

            // Geomorphing: atenua progressivamente curvatura/torção nas seções intermediárias antes da troca de malha
            float morphShapeTarget = morphTargetTier >= 1.5 ? 0.0 : 0.45;
            float morphShapeScale = lerp(1.0, morphShapeTarget, geomMorph);
            effCurvStrength *= morphShapeScale;
            effTwistDeg *= morphShapeScale;

            float isSegmented = step(0.5, lateralAndSeg.w) * (1.0 - isFill);
            float bladeHeight = max(0.0, curveFrame.w);
            float hasHeight = step(0.001, bladeHeight);
            float varFactor = lerp(1.0 - saturate(_BladeCurvatureVariation), 1.0 + saturate(_BladeCurvatureVariation), frac(bladeRand * 1.73205 + inst.clumpRandom01));
            float bendAmt = clamp(effCurvStrength * varFactor, 0.0, 0.85) * isSegmented * hasHeight;

            float3 spineVec = sectionCenter - localBladeRootAndRand.xyz;
            float spineLenSq = dot(spineVec, spineVec);
            float3 bladeUp = spineLenSq > 1e-8 ? (spineVec * rsqrt(spineLenSq)) : float3(0.0, 1.0, 0.0);
            float fwdLenSq = dot(curveFrame.xyz, curveFrame.xyz);
            float3 bladeFwd = fwdLenSq > 1e-8 ? (curveFrame.xyz * rsqrt(fwdLenSq)) : float3(0.0, 0.0, 1.0);

            float bzT = height01;
            float bzT2 = bzT * bzT;
            float bzT3 = bzT2 * bzT;
            float tipWeightAmt = maturityEnabled ? (saturate(_GrassMaturityParams2.x) * matTipWScale * 0.24 * isSegmented * hasHeight * morphShapeScale) : 0.0;
            float effBladeH = bladeHeight * lerp(matHScale, 1.0, isFill);
            float deltaU = (-0.22 * bendAmt * bendAmt * bzT2 - 0.35 * tipWeightAmt * bzT3) * effBladeH;
            float deltaF = (bendAmt * (0.70 * bzT + 0.30 * bzT2) + tipWeightAmt * bzT3) * effBladeH;
            float3 bentCenter = sectionCenter + bladeUp * deltaU + bladeFwd * deltaF;

            float3 tangentVec = bladeUp * max(0.05, 1.0 - 0.44 * bendAmt * bendAmt * bzT - 1.05 * tipWeightAmt * bzT2)
                              + bladeFwd * (bendAmt * (0.70 + 0.60 * bzT) + 3.0 * tipWeightAmt * bzT2);
            float3 tangentDir = normalize(tangentVec);
            float3 bendSide = cross(bladeUp, bladeFwd);
            float sideLenSq = dot(bendSide, bendSide);
            float3 safeSide = sideLenSq > 1e-8 ? (bendSide * rsqrt(sideLenSq)) : float3(1.0, 0.0, 0.0);
            float3 curvedNorm = normalize(cross(safeSide, tangentDir));
            curvedNorm = dot(curvedNorm, shapedLocalNormal) < 0.0 ? -curvedNorm : curvedNorm;

            // Torção axial progressiva (0 na raiz, ±135° máx. na ponta via fórmula de Rodrigues em torno de tangentDir)
            float twistHash = frac(bladeRand * 2.6180339 + inst.clumpRandom01 * 1.4142135);
            float twistSign = twistHash < 0.5 ? -1.0 : 1.0;
            float twistVar = lerp(1.0 - saturate(_BladeTwistVariation), 1.0 + saturate(_BladeTwistVariation), frac(twistHash * 2.0));
            float twistRad = radians(clamp(effTwistDeg * twistVar, 0.0, 135.0) * twistSign) * bzT * isSegmented * hasHeight;

            float sinTw, cosTw;
            sincos(twistRad, sinTw, cosTw);
            float3 rotatedLateral = scaledLateral * cosTw
                                  + cross(tangentDir, scaledLateral) * sinTw
                                  + tangentDir * (dot(tangentDir, scaledLateral) * (1.0 - cosTw));
            // Dobra transversal em V (estritamente 0 na raiz h=0 e na ponta h=1; sem alterar triângulos)
            float vFoldDisp = (maturityEnabled && _GrassMaturityParams.y > 1e-4 && isFill < 0.5)
                ? (abs(acrossSigned) * length(scaledLateral) * 0.56 * saturate(_GrassMaturityParams.y) * sin(height01 * 3.14159265))
                : 0.0;
            float3 shapedLocalPos = bentCenter + rotatedLateral + curvedNorm * vFoldDisp;

            float3 twistedNorm = normalize(
                curvedNorm * cosTw
                + cross(tangentDir, curvedNorm) * sinTw
                + tangentDir * (dot(tangentDir, curvedNorm) * (1.0 - cosTw))
            );
            float deformActive = step(1e-4, bendAmt + abs(twistRad)) * step(1e-8, sideLenSq);
            shapedLocalNormal = normalize(lerp(shapedLocalNormal, twistedNorm, deformActive));

            float3 yawPos = float3(
                shapedLocalPos.x * cosY + shapedLocalPos.z * sinY,
                shapedLocalPos.y,
                -shapedLocalPos.x * sinY + shapedLocalPos.z * cosY
            ) * inst.scale;

            float3 yawNorm = float3(
                shapedLocalNormal.x * cosY + shapedLocalNormal.z * sinY,
                shapedLocalNormal.y,
                -shapedLocalNormal.x * sinY + shapedLocalNormal.z * cosY
            );

            float3 yawTan = float3(
                tangentDir.x * cosY + tangentDir.z * sinY,
                tangentDir.y,
                -tangentDir.x * sinY + tangentDir.z * cosY
            );

            float3 worldOffset = basisR * yawPos.x + basisU * yawPos.y + basisF * yawPos.z;
            float3 baseWorldPos = inst.pivotWS + worldOffset;
            float3 bladeNormalWS = normalize(basisR * yawNorm.x + basisU * yawNorm.y + basisF * yawNorm.z);
            float3 bladeTangentWS = normalize(basisR * yawTan.x + basisU * yawTan.y + basisF * yawTan.z);

            float bendMask = height01 * height01 * windResponse * stiffnessFactor;

            // 3. Vento aplicado sobre a geometria já curvada/ajustada
            float t = _WindParams.w;
            float wave1 = sin(baseWorldPos.z * 0.5 + t * 2.0) * 0.5;
            float wave2 = sin(baseWorldPos.x * 0.7 + t) * cos(baseWorldPos.z * 0.7 + t);
            float windWave = (wave1 + wave2) * _WindParams.y;
            float3 windDisp = float3(
                windWave * _WindParams.x * _WindStrength * bendMask,
                0.0,
                windWave * _WindParams.z * _WindStrength * bendMask
            );

            // 4. Interação física por folha com conservação de comprimento e largura (Sprints 11.1 + 11.2):
            //    - Variante _GRASS_INTERACTION_ON: custo ZERO de VGPRs/ALU quando o chunk não tem interatores
            //    - Máscara espacial de 16 bits por bucket/chunk (_ChunkInteractorMask)
            //    - Referência comum em bladeRootWS + base local da encosta (basisU)
            //    - Arco circular de comprimento constante + 1 único sincos coerente com tangente e normal
            float3 deformedWS = baseWorldPos + windDisp;
            float interactionMask = 0.0;

            #ifdef _GRASS_INTERACTION_ON
            float interMaxDist = _InteractionLodParams.z > 1.0 ? _InteractionLodParams.z : 110.0;
            uint perChunkCmdId = (uint)round(max(0.0, _CommandStartOffset)) + GetCommandID(0);
            uint chunkMask = _HasPerChunkInteractorMasks > 0.5
                ? _GrassChunkInteractorMasks[perChunkCmdId]
                : (uint)round(max(0.0, _ChunkInteractorMask));
            if (metricDist < interMaxDist && chunkMask != 2097152u)
            {
                float interFullDist = _InteractionLodParams.x > 1.0 ? _InteractionLodParams.x : 35.0;
                float interFadeW = max(2.0, _InteractionLodParams.w > 0.5 ? _InteractionLodParams.w : 10.0);
                // LOD de interação com transição suave C1 (evita popping entre contato 3D ao vivo, rastro e repouso)
                float liveLodWeight = 1.0 - smoothstep(interFullDist - 4.0, interFullDist + 4.0, metricDist);
                float trailLodWeight = 1.0 - smoothstep(interMaxDist - interFadeW, interMaxDist, metricDist);

                float2 sumBendXZ = float2(0.0, 0.0);
                float safeFalloff = clamp(_InteractionBendParams.y, 0.5, 5.0);
                int interCount = min(16, (int)round(_GrassInteractorCount));
                bool skipLiveLoop = (chunkMask == 1048576u) || (liveLodWeight <= 0.001); // bit 20 ou fora da faixa de contato ao vivo

                if (interCount > 0 && !skipLiveLoop)
                {
                    [loop]
                    for (int k = 0; k < interCount; k++)
                    {
                        if (chunkMask != 0u && ((chunkMask & (1u << k)) == 0u))
                            continue;

                        float4 pr = _GrassInteractorPosRadius[k];
                        float radius = pr.w;
                        float4 vs = _GrassInteractorVelStrength[k];
                        float strength = vs.w;
                        if (radius <= 0.0001 || strength <= 0.0001)
                            continue;

                        float3 center = pr.xyz;
                        float4 sp = _GrassInteractorShapeParams[k];
                        float shapeType = sp.x;
                        float3 diff = bladeRootWS - center;

                        float distToShape;
                        float2 awayXZ;
                        if (shapeType > 0.5 && shapeType < 1.5)
                        {
                            float halfH = max(0.0, sp.y);
                            float clampedY = clamp(diff.y, -halfH, halfH);
                            float3 closest = float3(center.x, center.y + clampedY, center.z);
                            float3 dVec = bladeRootWS - closest;
                            distToShape = length(dVec);
                            awayXZ = dVec.xz;
                        }
                        else if (shapeType >= 1.5)
                        {
                            float3 ext = max(float3(0.1, 0.1, 0.1), sp.yzw);
                            float3 q = max(float3(0.0, 0.0, 0.0), abs(diff) - ext);
                            distToShape = length(q);
                            awayXZ = diff.xz;
                        }
                        else
                        {
                            distToShape = length(diff);
                            awayXZ = diff.xz;
                        }

                        if (distToShape >= radius)
                            continue;

                        float normDist = saturate((radius - distToShape) / radius);
                        float weight = pow(normDist, safeFalloff) * strength;

                        float lenXZ = length(awayXZ);
                        float2 radialDir = lenXZ > 0.0001 ? (awayXZ / lenXZ) : float2(cosY, -sinY);
                        float2 velDirXZ = vs.xz;
                        float2 organicBias = float2(cosY, -sinY) * 0.12;
                        float2 combDir = radialDir + velDirXZ + organicBias;
                        float combLen = length(combDir);
                        float2 pushDir = combLen > 0.0001 ? (combDir / combLen) : radialDir;

                        sumBendXZ += pushDir * weight;
                    }
                }
                else if (!skipLiveLoop && _InteractionRadius > 0.0001 && _InteractionPos.w > 0.0001)
                {
                    float3 diff = bladeRootWS - _InteractionPos.xyz;
                    float distToPlayer = length(diff);
                    if (distToPlayer < _InteractionRadius)
                    {
                        float normDist = saturate((_InteractionRadius - distToPlayer) / _InteractionRadius);
                        float weight = pow(normDist, safeFalloff) * _InteractionPos.w;
                        float lenXZ = length(diff.xz);
                        float2 pushDir = lenXZ > 0.0001 ? (diff.xz / lenXZ) : float2(cosY, -sinY);
                        sumBendXZ = pushDir * weight;
                    }
                }

                sumBendXZ *= liveLodWeight;

                // Sprint 12 + 13: amostra mapa de rastros particionado na GPU com LOD suave e recuperação elástica por espécie
                if (trailLodWeight > 0.001 && _GrassTrailMapParams.w > 0.001 && _GrassTrailMapParams.z > 1e-6)
                {
                    float2 trailUV = (bladeRootWS.xz - _GrassTrailMapParams.xy) * _GrassTrailMapParams.z;
                    float edgeDist = min(min(trailUV.x, 1.0 - trailUV.x), min(trailUV.y, 1.0 - trailUV.y));
                    if (edgeDist > 0.0)
                    {
                        float edgeFade = saturate(edgeDist * 16.0);
                        float4 trailSample = SAMPLE_TEXTURE2D_LOD(_GrassTrailMap, sampler_GrassTrailMap, trailUV, 0);
                        float2 peakBend = trailSample.xy;
                        float peakMag = length(peakBend);
                        float trample = saturate(trailSample.z);
                        if (peakMag > 1e-4 || trample > 1e-4)
                        {
                            float4 recParams = _GrassSpeciesTrailParams[min(inst.profileIndex, 15u)];
                            float recTime = recParams.x > 0.05 ? recParams.x : 6.0;
                            float elast = saturate(recParams.y);
                            float damp = recParams.z > 0.05 ? clamp(recParams.z, 0.1, 1.0) : 0.65;
                            float trampleRet = clamp(recParams.w, 0.0, 0.85);
                            float elapsed = max(0.0, trailSample.w);

                            float effRecTime = recTime * (1.0 + trample * trampleRet * 2.0);
                            float uRec = elapsed / effRecTime;
                            float decayRate = lerp(2.2, 4.2, damp);
                            float env = exp(-uRec * decayRate);

                            float underdamped = (1.0 - damp) * elast;
                            float omega = lerp(2.5, 8.5, elast);
                            float osc = cos(omega * uRec * underdamped * 2.0) + underdamped * 0.45 * sin(omega * uRec);
                            float elasticFactor = env * lerp(1.0, osc, saturate(underdamped * 1.4));

                            float trampleEnv = exp(-elapsed / max(0.5, effRecTime * 2.5));
                            float trampleResidual = trample * trampleRet * trampleEnv;
                            float totalFactor = elasticFactor + trampleResidual * (1.0 - saturate(env));

                            if (abs(totalFactor) >= 0.002)
                            {
                                float2 trailBendXZ = peakBend * (totalFactor * edgeFade * _GrassTrailMapParams.w * trailLodWeight);
                                // Combina contato ao vivo + rastro elástico sem cancelar a direção ativa
                                float liveLen = length(sumBendXZ);
                                float trailLen = length(trailBendXZ);
                                if (liveLen < 1e-4)
                                    sumBendXZ = trailBendXZ;
                                else if (trailLen > 1e-4)
                                    sumBendXZ = sumBendXZ + trailBendXZ * saturate(1.0 - liveLen * 0.35);
                            }
                        }
                    }
                }

                float rawMag = length(sumBendXZ);
                if (rawMag > 1e-5)
                {
                    float softInf = 1.0 - exp(-rawMag);
                    interactionMask = softInf;
                    float maxBendRad = clamp(_InteractionBendParams.x, 0.08, 1.535);
                    float rootStiffScale = 1.0 - saturate(_InteractionBendParams.z) * 0.35;
                    float theta = maxBendRad * softInf * stiffnessFactor * windResponse * rootStiffScale;

                    if (theta > 1e-4 && height01 > 1e-5)
                    {
                        float bladeLenWS = max(0.05, bladeHeight * inst.scale);

                        // Base local orientada pela normal do terreno (basisU) — sem salto em encostas
                        float3 upWS = normalize(basisU);
                        float2 dir2 = sumBendXZ / rawMag;
                        float3 rawBendDir = float3(dir2.x, 0.0, dir2.y);
                        float3 projBend = rawBendDir - upWS * dot(rawBendDir, upWS);
                        float projLenSq = dot(projBend, projBend);
                        float3 bendDirWS = projLenSq > 1e-6 ? (projBend * rsqrt(projLenSq)) : normalize(basisR);
                        float3 rotAxis = normalize(cross(upWS, bendDirWS));

                        // Reconstrói centro e vetor lateral apenas dentro do ramo ativo
                        float3 yawCenter = float3(
                            bentCenter.x * cosY + bentCenter.z * sinY,
                            bentCenter.y,
                            -bentCenter.x * sinY + bentCenter.z * cosY
                        ) * inst.scale;
                        float3 yawLat = float3(
                            rotatedLateral.x * cosY + rotatedLateral.z * sinY,
                            rotatedLateral.y,
                            -rotatedLateral.x * sinY + rotatedLateral.z * cosY
                        ) * inst.scale;

                        float3 sectionCenterWS = inst.pivotWS + (basisR * yawCenter.x + basisU * yawCenter.y + basisF * yawCenter.z);
                        float3 lateralWS = basisR * yawLat.x + basisU * yawLat.y + basisF * yawLat.z;

                        float3 relCenter = sectionCenterWS - bladeRootWS;
                        float axialProj = max(0.0, dot(relCenter, upWS));
                        float3 naturalDev = relCenter - upWS * axialProj;

                        // Arco circular usando a projeção axial real (conserva comprimento inclusive em folhas curvadas)
                        float arcAngle = theta * clamp(axialProj / bladeLenWS, 0.0, 1.0);
                        float sArc, cArc;
                        sincos(arcAngle, sArc, cArc);
                        float arcX = (bladeLenWS / theta) * (1.0 - cArc);
                        float arcY = (bladeLenWS / theta) * sArc;

                        float effComp = clamp(_InteractionBendParams.w, 0.0, 0.5) * softInf * height01;
                        arcY *= (1.0 - effComp * 0.15);

                        float oneMinusC = 1.0 - cArc;
                        float3 rotNatural = naturalDev * cArc + cross(rotAxis, naturalDev) * sArc + rotAxis * (dot(rotAxis, naturalDev) * oneMinusC);
                        float3 rotLat = lateralWS * cArc + cross(rotAxis, lateralWS) * sArc + rotAxis * (dot(rotAxis, lateralWS) * oneMinusC);
                        float3 rotNorm = normalize(bladeNormalWS * cArc + cross(rotAxis, bladeNormalWS) * sArc + rotAxis * (dot(rotAxis, bladeNormalWS) * oneMinusC));
                        float3 rotTan = normalize(bladeTangentWS * cArc + cross(rotAxis, bladeTangentWS) * sArc + rotAxis * (dot(rotAxis, bladeTangentWS) * oneMinusC));

                        float3 bentCenterWS = bladeRootWS + upWS * arcY + bendDirWS * arcX + rotNatural;
                        float3 bentPosWS = bentCenterWS + rotLat;

                        deformedWS = bentPosWS + windDisp * (1.0 - interactionMask * 0.85);
                        bladeNormalWS = rotNorm;
                        bladeTangentWS = rotTan;
                    }
                }
            }
            #endif

            // Redução suave das folhas que saem antes da troca de mesh de LOD
            float outgoingScale = 1.0;
            if (refBladeMeta.w > refBladeMeta.z + 0.01 && refBladeMeta.z < 50000.0)
            {
                float clumpJitter = (saturate(inst.clumpRandom01) - 0.5) * 2.2;
                float shrinkT = smoothstep(refBladeMeta.z, refBladeMeta.w, metricDist + clumpJitter);
                outgoingScale = 1.0 - shrinkT;
            }

            // Transição visual por tufo das camadas extras de subcélulas (jitter por identidade evita círculos visíveis)
            float layerScale = 1.0;
            if (_LayerFadeRange.w > 0.5 && _LayerFadeRange.y > _LayerFadeRange.x + 0.01 && _LayerFadeRange.x < 50000.0)
            {
                float layerJitter = (saturate(inst.clumpRandom01) - 0.5) * 2.0 * max(0.0, _LayerFadeRange.z);
                float layerFadeT = smoothstep(_LayerFadeRange.x, _LayerFadeRange.y, metricDist + layerJitter);
                layerScale = 1.0 - layerFadeT;
            }

            // Distance Geometry Fade global em torno da raiz INDIVIDUAL da folha
            float startD = max(0.0, _DistanceFadeStart);
            float endD = max(startD + 0.001, _DistanceFadeEnd);
            float shift = saturate(inst.clumpRandom01) * max(0.0, _DistanceFadeVariation);
            float fadeT = smoothstep(startD, endD, metricDist + shift);
            float fadeScale = lerp(1.0, 1.0 - fadeT, saturate(_DistanceFadeEnabled));

            float combinedScale = fadeScale * outgoingScale * layerScale * densityVis;
            float3 finalWS = bladeRootWS + (deformedWS - bladeRootWS) * combinedScale;

            ReconstructedBladeVertex OUT;
            OUT.positionWS = finalWS;
            OUT.normalWS = bladeNormalWS;
            OUT.tangentWS = bladeTangentWS;
            OUT.bladeRootWS = bladeRootWS;
            OUT.vertexColor = float4(refVertColor.rgb * inst.instColor.rgb, height01);
            OUT.clumpRandom01 = inst.clumpRandom01;
            OUT.bladeRandom01 = bladeRand;
            OUT.cameraDistance3D = metricDist;
            OUT.cameraDistanceXZ = metricDist;
            OUT.profileIndexF = float(min(inst.profileIndex, 15u));
            OUT.isRootFill = isFill;
            OUT.lodTransitionHeat = transitionHeat;
            OUT.maturityStageF = maturityStageF;
            OUT.acrossSigned = acrossSigned;
            return OUT;
        }
        ENDHLSL

        // =========================================================================
        // Pass 0: ForwardLit (URP PBR + GrassColorCommon + Paleta 256xN + Campo Continuo)
        // =========================================================================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite [_ZWrite]
            ZTest LEqual
            Blend [_SrcBlend] [_DstBlend]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local _ _GRASS_COMPACT_INSTANCES
            #pragma multi_compile_local _ _GRASS_INTERACTION_ON
            #pragma vertex VertForward
            #pragma fragment FragForward

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv0        : TEXCOORD0;
                float4 uv1        : TEXCOORD1;
                float4 uv2        : TEXCOORD2;
                float4 uv3        : TEXCOORD3;
                float4 uv4        : TEXCOORD4;
                float2 uv5        : TEXCOORD5;
                uint instanceID   : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS     : SV_POSITION;
                float3 positionWS     : TEXCOORD0;
                float3 normalWS       : TEXCOORD1;
                float3 rootWS         : TEXCOORD2;
                float4 vertexColor    : TEXCOORD3;
                float4 extra          : TEXCOORD4; // x=camDist3D, y=clumpRand, z=fogFactor, w=bladeRand
                float3 vertexSH       : TEXCOORD5;
                float4 extra2         : TEXCOORD6; // x=profileIndexF, y=camDistXZ, z=isRootFill
                float3 tangentWS      : TEXCOORD8;
                float2 maturityUv     : TEXCOORD9; // x=maturityStageF, y=acrossSigned
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord    : TEXCOORD7;
                #endif
            };

            Varyings VertForward(Attributes IN)
            {
                ReconstructedBladeVertex v = ReconstructGrassVertex(IN.positionOS.xyz, IN.normalOS, IN.color, IN.uv0, IN.uv1, IN.uv2, IN.uv3, IN.uv4, IN.uv5, IN.instanceID);

                Varyings OUT;
                OUT.positionWS = v.positionWS;
                OUT.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(v.positionWS));
                OUT.normalWS = v.normalWS;
                OUT.tangentWS = v.tangentWS;
                OUT.maturityUv = float2(v.maturityStageF, v.acrossSigned);
                OUT.rootWS = v.bladeRootWS;
                OUT.vertexColor = v.vertexColor;
                OUT.extra = float4(v.cameraDistance3D, v.clumpRandom01, ComputeFogFactor(OUT.positionCS.z), v.bladeRandom01);
                OUT.vertexSH = SampleSHVertex(v.normalWS);
                OUT.extra2 = float4(v.profileIndexF, v.cameraDistanceXZ, v.isRootFill, v.lodTransitionHeat);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    OUT.shadowCoord = TransformWorldToShadowCoord(GetCameraRelativePositionWS(v.positionWS));
                #endif

                return OUT;
            }

            half4 FragForward(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float2 safeSize = max(_TerrainWorldSize.xz, float2(0.0001, 0.0001));
                float2 terrainUV = saturate((IN.rootWS.xz - _TerrainWorldPosition.xz) / safeSize);

                float4 terrainColorSample = SAMPLE_TEXTURE2D(_TerrainColorMap, sampler_TerrainColorMap, terrainUV);
                float4 terrainNormalSample = SAMPLE_TEXTURE2D(_TerrainNormalMap, sampler_TerrainNormalMap, terrainUV);

                int pIdx = clamp((int)round(IN.extra2.x), 0, 15);
                float safePaletteCount = max(1.0, _GrassPaletteCount);
                float2 paletteUV = float2(saturate(IN.vertexColor.a), (float(pIdx) + 0.5) / safePaletteCount);
                float3 paletteRgb = SAMPLE_TEXTURE2D(_GrassPaletteLUT, sampler_GrassPaletteLUT, paletteUV).rgb;

                float4 covSample = _HasGrassCoverageMap > 0.5
                    ? SAMPLE_TEXTURE2D(_GrassCoverageMap, sampler_GrassCoverageMap, terrainUV)
                    : float4(1.0, 1.0, 0.5, 1.0);
                float3 meanVegColor = _HasGrassMeanColorMap > 0.5
                    ? SAMPLE_TEXTURE2D(_GrassMeanColorMap, sampler_GrassMeanColorMap, terrainUV).rgb
                    : _GlobalMeanVegetationColor.rgb;

                float4 spColParams = _GrassSpeciesColorParams[pIdx];
                float4 spVarParams = _GrassSpeciesVariationParams[pIdx];
                float hasSpParams = step(0.5, spVarParams.w);
                float terrainInf = lerp(_TerrainColorInfluence, spColParams.x, hasSpParams);
                float3 maxHsv = lerp(_MaxHsvShifts.xyz, spColParams.yzw, hasSpParams);
                float3 varStr = lerp(_VariationStrengths.xyz, spVarParams.xyz, hasSpParams);

                float3 faceNormal = isFrontFace ? IN.normalWS : -IN.normalWS;
                float3 baseColor;
                float occlusion;
                float3 finalNormalWS;

                EvaluateGrassSurfaceContinuous(
                    terrainColorSample.rgb,
                    _HasTerrainColorMap,
                    terrainNormalSample.xyz,
                    _HasTerrainNormalMap,
                    IN.vertexColor,
                    faceNormal,
                    IN.rootWS,
                    IN.extra.x,
                    IN.extra2.y,
                    IN.extra.y,
                    IN.extra.w,
                    _ColorSourceMode,
                    paletteRgb,
                    terrainInf,
                    _RegionalVariationScale,
                    varStr,
                    maxHsv,
                    _GlobalGrassTint.rgb,
                    _GlobalGrassIntensity,
                    _GlobalGrassSaturation,
                    _RootBlendStrength,
                    _RootBlendHeight,
                    _ColorBlendStart,
                    _ColorBlendEnd,
                    _DistanceColorBlendStrength,
                    _RootNormalBlendStrength,
                    _DistanceNormalBlendStrength,
                    _MeshHasBakedTerrainColor,
                    _FallbackGrassColor.rgb,
                    _DistanceFadeEnabled,
                    _DistanceFadeStart,
                    _DistanceFadeEnd,
                    _DistanceFadeVariation,
                    _DebugVisualizationMode,
                    _CurrentLodBand,
                    _LodBandCount,
                    IN.extra2.z,
                    _ContinuousFieldEnabled,
                    covSample,
                    _HasGrassCoverageMap,
                    meanVegColor,
                    _GroundCoverageStrength,
                    _GroundPaletteInfluence,
                    _NearGroundCoverageWeight,
                    baseColor,
                    occlusion,
                    finalNormalWS
                );

                if (_DebugVisualizationMode >= 9.5 && _DebugVisualizationMode < 10.5)
                {
                    // Modo de contagem real de overdraw na GPU (Blend One One, ZWrite Off, ZTest LEqual em RT Float)
                    return half4(1.0, 0.0, 0.0, 1.0);
                }

                if (_DebugVisualizationMode >= 8.5 && _DebugVisualizationMode < 9.5)
                {
                    float heat = saturate(IN.extra2.w);
                    float3 stableCol = float3(0.06, 0.22, 0.30);
                    float3 midCol = float3(0.98, 0.85, 0.12);
                    float3 peakCol = float3(0.98, 0.16, 0.38);
                    float3 heatCol = heat < 0.5
                        ? lerp(stableCol, midCol, heat * 2.0)
                        : lerp(midCol, peakCol, (heat - 0.5) * 2.0);
                    return half4(heatCol, 1.0);
                }

                if (_DebugVisualizationMode > 0.5)
                {
                    return half4(baseColor, 1.0);
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = GetCameraRelativePositionWS(IN.positionWS);
                inputData.normalWS = finalNormalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(inputData.positionWS);
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    inputData.shadowCoord = IN.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
                #else
                    inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif
                inputData.fogCoord = IN.extra.z;
                inputData.bakedGI = SAMPLE_GI(0, IN.vertexSH, finalNormalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                // Sprint 14 + Sprint 15: Maturidade (cor/optica), nervura central + V-fold por normais,
                // AO por altura/densidade, translucencia em contraluz e brilho anisotropico
                bool enhancedLighting = _GrassLightingParams.x > 0.5;
                bool maturityActive = _GrassMaturityParams.x > 0.5;
                float4 spLight = _GrassSpeciesLightingParams[pIdx];
                float effTranslucency = spLight.x;
                float effRoughness = spLight.y > 0.01 ? clamp(spLight.y, 0.05, 1.0) : saturate(1.0 - _Smoothness);
                float effAniso = spLight.z;
                float farTForLight = smoothstep(max(0.0, _ColorBlendStart), max(max(0.0, _ColorBlendStart) + 0.001, _ColorBlendEnd), IN.extra2.y);
                float farMaskLight = farTForLight * saturate(_DistanceColorBlendStrength);
                if (maturityActive)
                {
                    ApplyGrassMaturityColorAndOptics(
                        IN.maturityUv.x,
                        IN.vertexColor.a,
                        _GrassMaturityParams2.y * (1.0 - farMaskLight * 0.85),
                        baseColor,
                        effTranslucency,
                        effRoughness,
                        effAniso
                    );
                    finalNormalWS = ApplyGrassMidribAndVFoldNormal(
                        finalNormalWS,
                        normalize(IN.tangentWS),
                        IN.maturityUv.y,
                        IN.vertexColor.a,
                        farMaskLight,
                        IN.extra2.z,
                        _GrassMaturityParams.z
                    );
                }
                if (enhancedLighting)
                {
                    float covR = _HasGrassCoverageMap > 0.5 ? covSample.r : 1.0;
                    occlusion = EvaluateGrassEnhancedAO(
                        IN.vertexColor.a,
                        _RootBlendStrength,
                        _RootBlendHeight,
                        farMaskLight,
                        IN.extra2.z,
                        spLight.w,
                        covR,
                        _GrassLightingParams.w
                    );
                }

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = baseColor;
                surfaceData.metallic = 0.0;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = enhancedLighting ? (saturate(1.0 - effRoughness) * 0.40) : _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = occlusion;
                surfaceData.emission = half3(0, 0, 0);
                surfaceData.alpha = 1.0;

                half4 litColor = UniversalFragmentPBR(inputData, surfaceData);
                if (enhancedLighting)
                {
                    Light mainLight = GetMainLight(inputData.shadowCoord);
                    float3 lightCol = mainLight.color * mainLight.distanceAttenuation;
                    float3 trans = EvaluateGrassTranslucency(
                        baseColor,
                        finalNormalWS,
                        inputData.viewDirectionWS,
                        mainLight.direction,
                        lightCol,
                        mainLight.shadowAttenuation,
                        IN.vertexColor.a,
                        IN.extra2.z,
                        farMaskLight,
                        effTranslucency,
                        _GrassLightingParams.y,
                        _GrassLightingParams.z,
                        _GrassTranslucencyTint.rgb
                    );
                    float3 aniso = EvaluateGrassAnisotropicSpecular(
                        baseColor,
                        finalNormalWS,
                        normalize(IN.tangentWS),
                        inputData.viewDirectionWS,
                        mainLight.direction,
                        lightCol,
                        mainLight.shadowAttenuation,
                        occlusion,
                        IN.extra2.z,
                        farMaskLight,
                        effRoughness,
                        effAniso,
                        _GrassLightingParams2.x,
                        _GrassLightingParams2.y
                    );
                    litColor.rgb += (half3)(trans + aniso);
                }
                litColor.rgb = MixFog(litColor.rgb, inputData.fogCoord);
                return litColor;
            }
            ENDHLSL
        }

        // =========================================================================
        // Pass 1: DepthOnly (sincronizado com vento, preenchimento e encolhimento de LOD)
        // =========================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local _ _GRASS_COMPACT_INSTANCES
            #pragma multi_compile_local _ _GRASS_INTERACTION_ON
            #pragma vertex VertDepth
            #pragma fragment FragDepth

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv0        : TEXCOORD0;
                float4 uv1        : TEXCOORD1;
                float4 uv2        : TEXCOORD2;
                float4 uv3        : TEXCOORD3;
                float4 uv4        : TEXCOORD4;
                float2 uv5        : TEXCOORD5;
                uint instanceID   : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings VertDepth(Attributes IN)
            {
                ReconstructedBladeVertex v = ReconstructGrassVertex(IN.positionOS.xyz, IN.normalOS, IN.color, IN.uv0, IN.uv1, IN.uv2, IN.uv3, IN.uv4, IN.uv5, IN.instanceID);
                Varyings OUT;
                OUT.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(v.positionWS));
                return OUT;
            }

            half FragDepth(Varyings IN) : SV_Target
            {
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        // =========================================================================
        // Pass 2: DepthNormals (sincronizado com vento, preenchimento e encolhimento de LOD)
        // =========================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local _ _GRASS_COMPACT_INSTANCES
            #pragma multi_compile_local _ _GRASS_INTERACTION_ON
            #pragma vertex VertDepthNormals
            #pragma fragment FragDepthNormals

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv0        : TEXCOORD0;
                float4 uv1        : TEXCOORD1;
                float4 uv2        : TEXCOORD2;
                float4 uv3        : TEXCOORD3;
                float4 uv4        : TEXCOORD4;
                float2 uv5        : TEXCOORD5;
                uint instanceID   : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings VertDepthNormals(Attributes IN)
            {
                ReconstructedBladeVertex v = ReconstructGrassVertex(IN.positionOS.xyz, IN.normalOS, IN.color, IN.uv0, IN.uv1, IN.uv2, IN.uv3, IN.uv4, IN.uv5, IN.instanceID);
                Varyings OUT;
                OUT.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(v.positionWS));
                OUT.normalWS = v.normalWS;
                return OUT;
            }

            float4 FragDepthNormals(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float3 n = isFrontFace ? IN.normalWS : -IN.normalWS;
                return float4(NormalizeNormalPerPixel(n), 0.0);
            }
            ENDHLSL
        }
    }
}
