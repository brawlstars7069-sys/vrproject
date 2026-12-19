Shader "MageArena/NightStarrySkybox"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.008, 0.015, 0.042, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.018, 0.032, 0.078, 1)
        _HorizonColor ("Horizon Mist Color", Color) = (0.042, 0.068, 0.135, 1)
        _GroundColor ("Ground Color", Color) = (0.010, 0.014, 0.025, 1)
        _StarIntensity ("Star Brightness", Range(0.2, 4.0)) = 2.1
        _TwinkleSpeed ("Star Twinkle Speed", Range(0.0, 5.0)) = 1.6
        _MilkyWayIntensity ("Milky Way Glow", Range(0.0, 1.5)) = 0.42
        _MoonDir ("Moon Direction", Vector) = (-0.12, 0.33, 0.94, 0)
        _MoonHaloColor ("Moon Halo Color", Color) = (0.34, 0.48, 0.82, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "NightStarrySkybox"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS      : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                float _StarIntensity;
                float _TwinkleSpeed;
                float _MilkyWayIntensity;
                float4 _MoonDir;
                half4 _MoonHaloColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            float Hash31(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            float Noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            half3 EvalStarLayer(float3 d, float scale, float threshold, float sizePow, float brightness, float time)
            {
                float3 p = d * scale;
                float3 cell = floor(p);
                float3 local = frac(p) - 0.5;

                float3 rnd = Hash33(cell);
                if (rnd.x < threshold) return half3(0, 0, 0);

                // Jitter star smoothly inside the 3D grid cell so distribution is completely organic (zero grid lines!)
                float3 starOffset = (rnd - 0.5) * 0.62;
                float dist = length(local - starOffset);

                // Crisp pinpoint core + soft halo
                float star = saturate(1.0 - dist * sizePow);
                star = pow(star, 3.2);

                // Gentle organic twinkling
                float twinkle = 0.72 + 0.28 * sin(time * _TwinkleSpeed * (0.8 + rnd.y * 1.4) + rnd.z * 62.83);

                // Realistic star temperatures: cool blue-white, pure white, soft warm pale-gold
                half3 tint = rnd.z < 0.35
                    ? half3(0.76, 0.88, 1.00)
                    : (rnd.z < 0.78 ? half3(0.98, 0.98, 1.00) : half3(1.00, 0.90, 0.72));

                float mag = 0.55 + 0.45 * frac(rnd.y * 19.37);
                return tint * (half)(star * twinkle * mag * brightness);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 d = normalize(IN.dirWS);
                float y = d.y;

                // Smooth dark-fantasy midnight sky gradient
                half3 sky;
                if (y >= 0.0)
                {
                    float tMid = saturate(y / 0.32);
                    float tZen = saturate((y - 0.22) / 0.78);
                    sky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, smoothstep(0.0, 1.0, tMid));
                    sky = lerp(sky, _ZenithColor.rgb, smoothstep(0.0, 1.0, tZen));
                }
                else
                {
                    sky = lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-y * 5.0));
                }

                // Only render stars & Milky Way above the misty alpine horizon
                float horizonMask = smoothstep(0.03, 0.22, y);
                if (horizonMask > 0.001)
                {
                    // Subtle Milky Way nebula ribbon arching diagonally across the sky
                    float3 mwAxis = normalize(float3(0.55, 0.35, -0.75));
                    float band = exp(-abs(dot(d, mwAxis)) * 5.2);
                    float n1 = Noise3D(d * 5.5);
                    float n2 = Noise3D(d * 13.0 + 7.1);
                    float dust = smoothstep(0.32, 0.78, n1 * 0.65 + n2 * 0.35);
                    half3 mwCol = half3(0.09, 0.13, 0.24) * (half)(band * dust * _MilkyWayIntensity * horizonMask);
                    sky += mwCol;

                    // 3 crisp multi-scale star layers (rich dense starfield + bright sparkling hero stars!)
                    float t = _Time.y;
                    half3 stars = 0;
                    stars += EvalStarLayer(d, 130.0, 0.70, 3.6, 0.72, t);
                    stars += EvalStarLayer(d,  72.0, 0.78, 3.3, 1.35, t);
                    stars += EvalStarLayer(d,  34.0, 0.87, 3.0, 2.25, t);
                    sky += stars * (half)(_StarIntensity * horizonMask);
                }

                // Soft atmospheric moonlight halo around the Full Moon direction
                float3 moonDir = normalize(_MoonDir.xyz);
                float mDot = saturate(dot(d, moonDir));
                float halo = pow(mDot, 12.0) * 0.24 + pow(mDot, 64.0) * 0.35;
                sky += _MoonHaloColor.rgb * (half)(halo * smoothstep(-0.05, 0.15, y));

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}
