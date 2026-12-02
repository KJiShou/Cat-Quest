Shader "Cat Quest/Dashboard Sunbeam"
{
    Properties
    {
        _BeamColor ("Beam Color", Color) = (1, 0.84, 0.48, 0.55)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.uv = uv;
                return output;
            }

            float SoftRay(float crossSection, float center, float width)
            {
                float distanceFromCenter = (crossSection - center) / width;
                return exp(-distanceFromCenter * distanceFromCenter);
            }

            float DustHash(float2 cell)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            }

            float DriftingDust(float2 uv)
            {
                float2 grid = uv * float2(22.0, 24.0) - _Time.y * float2(0.18, 0.24);
                float2 cell = floor(grid);
                float seed = DustHash(cell);
                float2 center = lerp(0.22, 0.78, float2(DustHash(cell + 11.0), DustHash(cell + 23.0)));
                float distanceToDust = length(frac(grid) - center);
                float radius = lerp(0.045, 0.09, seed);
                float feather = clamp(fwidth(distanceToDust), 0.012, 0.065);
                return step(0.83, seed) * (1.0 - smoothstep(radius * 0.45, radius + feather, distanceToDust));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float height = input.uv.y;
                float time = _Time.y;
                float wind = sin(time * 1.08) * 0.024 + sin(time * 1.75 + 0.8) * 0.007;
                float offset = input.uv.x - lerp(0.73, 0.22, height) - wind * (1.0 - height);
                float haze = SoftRay(offset, 0.0, lerp(0.31, 0.20, height));

                // The gaps between the rays widen as the light travels away from the canopy.
                float crossSection = offset / lerp(0.215, 0.105, height);
                float leftLight = 0.56 + 0.08 * sin(time * 1.42);
                float mainLight = 0.94 + 0.06 * sin(time * 1.04 + 0.9);
                float rightLight = 0.63 + 0.09 * sin(time * 1.26 + 2.2);
                float rays = SoftRay(crossSection, -0.72, 0.27) * leftLight * smoothstep(0.16, 0.76, height)
                    + SoftRay(crossSection, -0.03, 0.38) * mainLight * smoothstep(0.08, 0.66, height)
                    + SoftRay(crossSection, 0.72, 0.25) * rightLight * smoothstep(0.23, 0.80, height);
                float canopyGlow = SoftRay(offset, 0.0, 0.17) * 0.43 * smoothstep(0.75, 1.0, height);
                float airLight = haze * 0.35 * smoothstep(0.08, 0.74, height) + rays + canopyGlow;
                float dustVisibility = smoothstep(0.20, 0.43, height) * (1.0 - smoothstep(0.82, 0.99, height));
                float dust = DriftingDust(input.uv) * dustVisibility * saturate(haze * 0.38 + rays) * 0.80;
                float border = smoothstep(0.0, 0.14, input.uv.x)
                    * smoothstep(0.0, 0.10, 1.0 - input.uv.x);
                float light = (airLight + dust) * border * _BeamColor.a;
                return half4(_BeamColor.rgb * light, 0);
            }
            ENDHLSL
        }
    }
}
