Shader "BulletBeats/WormholeVortex"
{
    Properties
    {
        _MainTex ("Mouth (gray + alpha)", 2D) = "white" {}
        _Color ("Color", Color) = (0.45, 0.75, 1, 1)
        _Spin ("Spin", Float) = 0.6
        _Hole ("Hole centre (uv)", Vector) = (0.44, 0.5, 0, 0)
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
                float _Spin;
                float4 _Hole;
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

            float2 Rotate(float2 p, float a)
            {
                float s = sin(a), c = cos(a);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            float3 Grade(float l, float3 tint)
            {
                float3 deep = tint * 0.07;
                float3 light = lerp(tint, float3(1, 1, 1), 0.88);
                return l < 0.5 ? lerp(deep, tint, l * 2.0) : lerp(tint, light, (l - 0.5) * 2.0);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y * _Spin;
                float2 centre = _Hole.xy;
                float2 p = input.uv - centre;
                float r = length(p);

                // Whole mouth turns; the inner rings turn a little further and breathe, so it reads as a twist.
                float twist = 1.6 * sin(t * 0.7) * saturate(1.0 - r * 2.2);
                float2 uv = centre + Rotate(p, -t + twist);
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);

                float l = tex.r;
                // Ripples sliding down into the hole.
                float flow = sin(log(max(r, 0.01)) * 18.0 + _Time.y * 5.0);
                l = saturate(l + flow * 0.08 * saturate(l * 2.0) * saturate(1.0 - l));

                float3 rgb = Grade(l, _Color.rgb) * 1.15;
                return float4(rgb, tex.a * inside);
            }
            ENDHLSL
        }
    }
}
