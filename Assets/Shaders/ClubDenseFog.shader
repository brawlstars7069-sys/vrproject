Shader "MageArena/ClubDenseFog"
{
    Properties
    {
        _BaseMap ("Fog Puff Mask", 2D) = "white" {}
        _BaseColor ("Smoke Tint", Color) = (0.65, 0.68, 0.80, 1.0)
        _AmbientFog ("Dark Unlit Mist", Color) = (0.045, 0.050, 0.082, 1.0)
        _LightScatter ("Light Scatter Strength", Range(0.1, 3.0)) = 0.85
        _MaxLightClamp ("Hotspot Clamp", Range(0.2, 2.5)) = 0.95
        _SoftFadeDist ("Soft Depth Fade", Range(0.1, 4.0)) = 1.45
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+40"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ClubDenseFog"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 screenPos  : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half4  _AmbientFog;
                float  _LightScatter;
                float  _MaxLightClamp;
                float  _SoftFadeDist;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posIn = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posIn.positionCS;
                OUT.positionWS = posIn.positionWS;
                OUT.screenPos  = ComputeScreenPos(posIn.positionCS);
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.color      = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Pure smooth organic cloud puff mask -> exact 0.0 alpha outside circle (ZERO square edges EVER!)
                half mask = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a;
                half alpha = saturate(mask * IN.color.a * _BaseColor.a);
                if (alpha <= 0.002h) discard;

                // Soft depth fade against floor, walls & tables so smoke never slices hard seams!
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                float fragEyeZ = IN.screenPos.w;
                float depthDiff = max(0.0, sceneEyeZ - fragEyeZ);
                float softDepth = saturate(depthDiff / max(0.1, _SoftFadeDist));

                // Gentle camera near-fade so running straight through fog feels silky smooth
                float nearFade = smoothstep(0.55, 2.35, fragEyeZ);
                alpha *= (half)(softDepth * nearFade);

                // Accumulate isotropic fog light scatter strictly from REAL club floor lights & overhead spotlights!
                half3 litCol = _AmbientFog.rgb;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalizedScreenSpaceUV = screenUV;

                #if defined(_ADDITIONAL_LIGHTS)
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light l = GetAdditionalLight(lightIndex, IN.positionWS);
                        // Softly clamp inverse-square distance attenuation so particles passing near a light never blow out white!
                        float atten = min(l.distanceAttenuation * l.shadowAttenuation, _MaxLightClamp);
                        litCol += l.color * (half)(atten * _LightScatter);
                    LIGHT_LOOP_END
                #endif

                half3 finalRgb = litCol * _BaseColor.rgb * IN.color.rgb;
                return half4(finalRgb, alpha);
            }
            ENDHLSL
        }
    }
}
