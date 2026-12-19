Shader "MageArena/ClubVolumetricBeam"
{
    Properties
    {
        _BaseColor ("Beam Color", Color) = (0.6, 0.35, 1.0, 0.22)
        _FresnelPower ("Edge Softness (Fresnel Power)", Range(0.5, 6.0)) = 2.4
        _VerticalPower ("Vertical Falloff Power", Range(0.5, 4.5)) = 2.0
        _TopFade ("Top Softness", Range(0.02, 0.35)) = 0.10
        _HazeSpeed ("Atmospheric Haze Drift", Range(0.0, 2.0)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+100"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VolumetricBeam"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _FresnelPower;
                float _VerticalPower;
                float _TopFade;
                float _HazeSpeed;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // View-dependent Fresnel softness: fades smoothly to 0 at grazing cone edges from ANY camera angle!
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = abs(dot(nWS, vWS));
                float edgeFade = pow(saturate(ndotv), _FresnelPower);

                // Smooth vertical atmospheric dissipation (uv.y = 1 at fixture lens, 0 at floor)
                float v = saturate(IN.uv.y);
                float topSmooth = smoothstep(1.0, 1.0 - _TopFade, v);
                float vertFade = pow(v, _VerticalPower) * topSmooth;

                // Subtle organic drifting concert-smoke modulation inside the light shaft
                float t = _Time.y * _HazeSpeed;
                float w1 = sin(IN.positionWS.x * 1.15 + IN.positionWS.y * 0.85 + t * 1.4);
                float w2 = cos(IN.positionWS.z * 1.05 - IN.positionWS.y * 0.72 + t * 0.9);
                float hazeMod = 0.82 + 0.18 * (w1 * w2);

                // Gentle camera near-fade so walking straight through a light shaft never pops harshly
                float camDist = length(GetCameraPositionWS() - IN.positionWS);
                float nearFade = smoothstep(0.6, 2.2, camDist);

                float alpha = saturate(_BaseColor.a * edgeFade * vertFade * hazeMod * nearFade);
                return half4(_BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
