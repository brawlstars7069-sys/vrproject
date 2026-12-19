Shader "Custom/MageArena/TelekinesisOutline"
{
    Properties
    {
        [HDR] _OutlineColor ("Outline Color", Color) = (0.62, 0.92, 2.6, 0.92)
        _OutlineWidth ("Outline Width", Range(0.002, 0.08)) = 0.024
        _PulseSpeed ("Pulse Speed", Float) = 4.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+35"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "TelekinesisOutline"
            Tags { "LightMode" = "UniversalForward" }

            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float  pulse      : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);

                // Subtle distance compensation so outline stays crisp from 1.5m to 15m
                float camDist = length(_WorldSpaceCameraPos - posWS);
                float distScale = clamp(camDist * 0.16, 0.65, 2.25);

                float pulse = 0.85 + 0.15 * sin(_Time.y * _PulseSpeed);
                float3 extrudedWS = posWS + normalize(normWS) * (_OutlineWidth * distScale * pulse);

                output.positionCS = TransformWorldToHClip(extrudedWS);
                output.pulse = pulse;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 col = _OutlineColor;
                col.rgb *= (0.85 + 0.18 * input.pulse);
                return col;
            }
            ENDHLSL
        }
    }
}
