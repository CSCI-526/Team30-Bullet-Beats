// Shades the 3D pickup models: colour texture + normal map, a light the script moves around, a glint
// and a rim glow in the power-up's colour. Plain unlit pass, so it works in URP and WebGL without
// depending on the scene's lights. Lives in Resources so Shader.Find keeps it in builds.
Shader "BulletBeats/PickupModel"
{
    Properties
    {
        _MainTex ("Colour", 2D) = "white" {}
        _NormalTex ("Normal map", 2D) = "bump" {}
        _LightDir ("Light direction (world)", Vector) = (0.3, 0.6, -1, 0)
        _RimColor ("Rim colour", Color) = (1, 0.6, 0.2, 1)
        _NormalStrength ("Normal map strength", Range(0,1)) = 0
        _Ambient ("Ambient", Range(0,2)) = 1.05
        _Spec ("Glint", Range(0,3)) = 0.5
        _Saturation ("Saturation", Range(0,3)) = 1.7
        _Brightness ("Brightness", Range(0,3)) = 1.45
        _Glow ("Self-glow of bright parts", Range(0,3)) = 1.2
    }
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            // Front faces only: the models are cleaned so every face points out, and drawing the
            // inside faces too showed up as dark patches.
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex, _NormalTex;
            float4 _LightDir, _RimColor;
            float _NormalStrength, _Ambient, _Spec, _Saturation, _Brightness, _Glow;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0;
                float3 t : TEXCOORD1; float3 b : TEXCOORD2; float3 n : TEXCOORD3; float3 view : TEXCOORD4;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.t = UnityObjectToWorldDir(v.tangent.xyz);
                o.b = cross(o.n, o.t) * v.tangent.w;
                o.view = normalize(_WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed3 albedo = tex2D(_MainTex, i.uv).rgb;
                // Punch up the colours: more saturation and brightness than the raw Meshy texture.
                float grey = dot(albedo, float3(0.3, 0.59, 0.11));
                albedo = saturate(lerp(grey.xxx, albedo, _Saturation) * _Brightness);
                // Lift the darkest armour a little so it reads as dark metal, not black holes.
                albedo = pow(albedo, 0.8);
                // Normal map off by default: it was baked for the full-detail model and made blotches on
                // the dark bomb and shield. The ice star keeps a little of it for its facets.
                float3 tn = tex2D(_NormalTex, i.uv).xyz * 2 - 1;   // imported as a plain texture
                float3 n = normalize(lerp(normalize(i.n), normalize(tn.x * i.t + tn.y * i.b + tn.z * i.n), _NormalStrength));
                float3 l = normalize(_LightDir.xyz);
                float3 v = normalize(i.view);
                float diff = saturate(dot(n, l));
                float spec = pow(saturate(dot(n, normalize(l + v))), 40) * _Spec;
                float rim = pow(1 - saturate(dot(n, v)), 4);
                // Bright, saturated parts (crystals, glowing lines) light themselves, like neon.
                float lum = dot(albedo, float3(0.3, 0.59, 0.11));
                float glow = smoothstep(0.45, 0.9, lum) * _Glow;
                // Shadow side never drops below the ambient level, so no face goes black.
                fixed3 c = albedo * (_Ambient + diff * 0.35 + glow) + spec * lerp(1, albedo * 1.5, 0.3) + rim * _RimColor.rgb * 0.7;
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
