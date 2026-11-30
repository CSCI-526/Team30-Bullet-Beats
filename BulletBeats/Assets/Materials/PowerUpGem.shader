Shader "BulletBeats/PowerUpGem"
{
    Properties
    {
        _Color ("Body", Color) = (0.75, 0.5, 1, 1)
        _Rim ("Rim glow", Color) = (1, 1, 1, 1)
        _Glow ("Self glow", Range(0, 2)) = 0.25
        _Alpha ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        Cull Back

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Rim;
                float _Glow;
                float _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(input.viewWS);

                // Key light from the camera's upper left, so every facet reads differently whatever the scene lights are.
                float3 camRight = UNITY_MATRIX_V[0].xyz;
                float3 camUp = UNITY_MATRIX_V[1].xyz;
                float3 key = normalize(v + camUp * 0.9 - camRight * 0.6);
                float diffuse = saturate(dot(n, key));
                float3 h = normalize(key + v);
                float spec = pow(saturate(dot(n, h)), 48.0);
                float rim = pow(1.0 - saturate(dot(n, v)), 2.2);

                float3 body = _Color.rgb;
                float3 rgb = body * (0.28 + 0.85 * diffuse)
                           + body * _Glow
                           + _Rim.rgb * rim * 1.3
                           + float3(1, 1, 1) * spec * 0.9;
                return float4(rgb, _Alpha);
            }
            ENDHLSL
        }
    }
}
