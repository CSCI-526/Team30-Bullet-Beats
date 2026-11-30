Shader "BulletBeats/WormholeTunnel"
{
    Properties
    {
        _MainTex ("Wall streaks (gray)", 2D) = "black" {}
        _Color ("Color", Color) = (0.35, 0.85, 1, 1)
        _Rush ("Rush", Float) = 6
        _Aspect ("Screen aspect", Float) = 1.777
        _Open ("Exit opening (radius, 0 = closed)", Float) = 0
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _Rush;
                float _Aspect;
                float _Open;
            CBUFFER_END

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

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float Wall(float around, float depth, float travel)
            {
                // Two passes of the same streaks at different scales so the tiles do not visibly repeat.
                float a = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(around * 2.0, depth * 0.55 + travel), 0).r;
                float b = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(around * 3.0 + 0.37, depth * 0.9 + travel * 1.6), 0).r;
                return max(a, b * 0.8);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                p.x *= _Aspect;
                float r = max(length(p), 1e-3);
                float around = atan2(p.y, p.x) / 6.2831853 + 0.5;

                float travel = _Time.y * _Rush * 0.12;
                float depth = 0.45 / r;
                float twist = depth * 0.04 + _Time.y * 0.03;
                float streak = Wall(around + twist, depth, travel);

                // Far end fades into the dark; the wall near the edges of the screen is brightest.
                float near = saturate(r * 1.1);
                float3 tint = _Color.rgb;
                float3 body = lerp(tint * 0.04, tint * 0.28, near);
                float3 rgb = body + lerp(tint, float3(0.85, 1, 1), streak * 0.6) * streak * (0.35 + 1.2 * near);

                // Black hole with a hot ring around it, like looking down the exit.
                float hole = 0.17;
                float ring = exp(-pow((r - hole * 1.12) / 0.03, 2.0));
                float halo = exp(-pow((r - hole) / 0.16, 2.0)) * 0.35;
                float3 ringColor = lerp(float3(1.0, 0.92, 0.7), tint, 0.25);
                rgb += ringColor * (ring * 1.6 + halo);
                rgb *= smoothstep(hole * 0.75, hole * 1.05, r);

                // Flying out: the hole widens past the screen edges and the real sky shows through it,
                // behind a hot rim that rides the opening.
                float alpha = 1.0;
                if (_Open > 0.0)
                {
                    float edge = r - _Open;
                    float rim = exp(-pow(edge / 0.07, 2.0)) + exp(-pow(edge / 0.22, 2.0)) * 0.45;
                    rgb += lerp(float3(1, 1, 1), tint, 0.3) * rim * 2.2;
                    alpha = saturate(smoothstep(-0.02, 0.05, edge) + rim);
                }
                return float4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
