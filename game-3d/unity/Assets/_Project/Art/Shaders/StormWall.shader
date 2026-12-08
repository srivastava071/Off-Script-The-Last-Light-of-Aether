// The storm wall on the horizon: a huge curved band of churning dark cloud that creeps toward the island.
// Billowing noise scrolls upward, the top and bottom fade out, lightning flashes light it from inside (_Flash).
Shader "OffScript/StormWall"
{
    Properties
    {
        _TopColor ("Top Color", Color) = (0.36, 0.32, 0.44, 1)
        _BottomColor ("Bottom Color", Color) = (0.12, 0.12, 0.18, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.9
        _Flash ("Lightning Flash", Float) = 0
        _BillowScale ("Billow Scale", Float) = 6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor, _BottomColor;
                float _Opacity, _Flash, _BillowScale;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            float fbm(float2 p) { return noise(p) * 0.5 + noise(p * 2.03) * 0.3 + noise(p * 4.1) * 0.2; }
            V vert(A v) { V o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o; }
            half4 frag(V i) : SV_Target
            {
                float t = _Time.y * 0.03;
                float2 p = float2(i.uv.x * _BillowScale * 4, i.uv.y * _BillowScale) + float2(t, -t * 2);
                float b = fbm(p);
                // Cauliflower top edge: the cloud's height wobbles along the band.
                float top = 0.65 + 0.3 * fbm(float2(i.uv.x * 18 + t, 3));
                float alpha = smoothstep(top, top - 0.18, i.uv.y) * smoothstep(0.0, 0.08, i.uv.y);
                // the band's two ends fade out (a ragged edge, not a cut) so it never shows a hard vertical side
                float ends = min(i.uv.x, 1 - i.uv.x);
                alpha *= smoothstep(0.0, 0.16 + 0.05 * fbm(float2(i.uv.y * 6, t * 3)), ends);
                alpha *= saturate(0.55 + b);
                half3 c = lerp(_BottomColor.rgb, _TopColor.rgb, saturate(i.uv.y * 1.3 + (b - 0.5) * 0.6));
                c += _Flash * float3(0.75, 0.8, 1.0) * (0.4 + b);
                return half4(c, alpha * _Opacity);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
