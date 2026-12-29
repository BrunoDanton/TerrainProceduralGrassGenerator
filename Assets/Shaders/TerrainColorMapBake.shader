Shader "Hidden/Grass/TerrainColorMapBake"
{
    Properties
    {
        _MainTex ("Accumulated Texture", 2D) = "black" {}
        _Control ("Alphamap Control", 2D) = "black" {}
        _Splat0 ("Layer 0 Diffuse", 2D) = "black" {}
        _Splat1 ("Layer 1 Diffuse", 2D) = "black" {}
        _Splat2 ("Layer 2 Diffuse", 2D) = "black" {}
        _Splat3 ("Layer 3 Diffuse", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        // Pass 0: Acumula ate 4 camadas (um controle RGBA) em espaco linear com Blend One One
        Pass
        {
            Name "AccumulateSplatPass"
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragAccumulate

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_Control);
            SAMPLER(sampler_Control);
            float4 _Control_TexelSize;

            TEXTURE2D(_Splat0);
            SAMPLER(sampler_Splat0);
            TEXTURE2D(_Splat1);
            SAMPLER(sampler_Splat1);
            TEXTURE2D(_Splat2);
            SAMPLER(sampler_Splat2);
            TEXTURE2D(_Splat3);
            SAMPLER(sampler_Splat3);

            float4 _Splat0_ST;
            float4 _Splat1_ST;
            float4 _Splat2_ST;
            float4 _Splat3_ST;

            float4 _LayerMask;
            float4 _DiffuseRemapMin0;
            float4 _DiffuseRemapMax0;
            float4 _DiffuseRemapMin1;
            float4 _DiffuseRemapMax1;
            float4 _DiffuseRemapMin2;
            float4 _DiffuseRemapMax2;
            float4 _DiffuseRemapMin3;
            float4 _DiffuseRemapMax3;

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            float3 SampleLayerDiffuse(
                TEXTURE2D_PARAM(tex, samp),
                float2 terrainUV,
                float4 st,
                float4 remapMin,
                float4 remapMax)
            {
                float2 layerUV = terrainUV * st.xy + st.zw;
                float3 rawColor = SAMPLE_TEXTURE2D(tex, samp, layerUV).rgb;
                return lerp(remapMin.rgb, remapMax.rgb, rawColor);
            }

            float4 FragAccumulate(Varyings IN) : SV_Target
            {
                // Alinha centros de texel do alphamap exatamente como o shader URP TerrainLit e TerrainDataProcessor
                float2 splatUV = (IN.uv * (_Control_TexelSize.zw - 1.0) + 0.5) * _Control_TexelSize.xy;
                float4 weights = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV) * _LayerMask;

                float3 colorSum = float3(0.0, 0.0, 0.0);
                float weightSum = 0.0;

                if (weights.r > 0.0)
                {
                    colorSum += SampleLayerDiffuse(TEXTURE2D_ARGS(_Splat0, sampler_Splat0), IN.uv, _Splat0_ST, _DiffuseRemapMin0, _DiffuseRemapMax0) * weights.r;
                    weightSum += weights.r;
                }
                if (weights.g > 0.0)
                {
                    colorSum += SampleLayerDiffuse(TEXTURE2D_ARGS(_Splat1, sampler_Splat1), IN.uv, _Splat1_ST, _DiffuseRemapMin1, _DiffuseRemapMax1) * weights.g;
                    weightSum += weights.g;
                }
                if (weights.b > 0.0)
                {
                    colorSum += SampleLayerDiffuse(TEXTURE2D_ARGS(_Splat2, sampler_Splat2), IN.uv, _Splat2_ST, _DiffuseRemapMin2, _DiffuseRemapMax2) * weights.b;
                    weightSum += weights.b;
                }
                if (weights.a > 0.0)
                {
                    colorSum += SampleLayerDiffuse(TEXTURE2D_ARGS(_Splat3, sampler_Splat3), IN.uv, _Splat3_ST, _DiffuseRemapMin3, _DiffuseRemapMax3) * weights.a;
                    weightSum += weights.a;
                }

                return float4(colorSum, weightSum);
            }
            ENDHLSL
        }

        // Pass 1: Normaliza a soma acumulada pelo peso total e grava no destino sRGB (sem iluminacao nem sombras)
        Pass
        {
            Name "NormalizePass"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragNormalize

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            float4 FragNormalize(Varyings IN) : SV_Target
            {
                float4 accum = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                float3 normalizedColor = accum.a > 0.0001 ? (accum.rgb / accum.a) : accum.rgb;
                return float4(saturate(normalizedColor), 1.0);
            }
            ENDHLSL
        }
    }
}
