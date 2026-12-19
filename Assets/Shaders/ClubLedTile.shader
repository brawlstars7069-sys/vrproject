Shader "MageArena/ClubLedTile"
{
    Properties
    {
        _BaseMap ("Frosted Surface Albedo", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.16, 0.17, 0.20, 1)
        _EmissionMap ("Diffuser Emission Mask", 2D) = "white" {}
        [HDR] _EmissionColor ("LED Emission Color", Color) = (0, 0, 0, 1)
        _GlassGloss ("Glass Reflection Intensity", Range(0.0, 1.5)) = 0.55
        _CoreHotness ("Frosted Inner Core Hotness", Range(0.0, 0.6)) = 0.26
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _EmissionColor;
                float _GlassGloss;
                float _CoreHotness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posIn = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normIn = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posIn.positionCS;
                OUT.positionWS = posIn.positionWS;
                OUT.normalWS = normIn.normalWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                half3 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                half diffMask = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, IN.uv).r;

                // Subtle frosted acrylic ambient & glossy smoked-glass Fresnel reflection (looks realistic when OFF!)
                float fresnel = pow(1.0 - saturate(dot(nWS, vWS)), 3.2);
                half3 ambient = SampleSH(nWS) * (baseTex * _BaseColor.rgb);

                // Include main light + real additional club lights specular/diffuse on the frosted glass surface
                Light mainL = GetMainLight();
                float nDotL = saturate(dot(nWS, mainL.direction));
                half3 litSurf = ambient + (baseTex * _BaseColor.rgb) * mainL.color * nDotL * 0.45;

                // Subtle overhead specular sheen across glossy polycarbonate acrylic surface
                float3 refDir = reflect(-vWS, nWS);
                half3 envSpec = GlossyEnvironmentReflection(refDir, 0.16, 1.0) * (_GlassGloss * (0.28 + 0.72 * fresnel));

                // Luminous frosted acrylic LED backlight emission (zero emission on dark rubber gasket border!)
                half emLum = max(_EmissionColor.r, max(_EmissionColor.g, _EmissionColor.b));
                half3 emRgb = _EmissionColor.rgb * diffMask;
                // Natural translucent frosted-glass inner white-hot core when tile is blazing ON!
                half coreFactor = saturate(diffMask * diffMask * _CoreHotness * saturate(emLum * 0.35));
                half3 frostedEmit = emRgb + half3(emLum, emLum, emLum) * (coreFactor * 0.55);

                half3 finalCol = litSurf + envSpec + frostedEmit;
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
}
