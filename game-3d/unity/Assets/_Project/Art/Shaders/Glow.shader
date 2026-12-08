// Additive "volumetric-looking" glow for the lighthouse beam and the island's barrier shimmer.
// Soft at grazing angles, fades along its length (uv.y), optional scrolling noise and flicker.
Shader "OffScript/Glow"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.9, 0.6, 1)
        _Intensity ("Intensity", Float) = 1
        _LengthFade ("Length Fade (0 none .. 1 fades to tip)", Range(0, 1)) = 1
        _BottomFade ("Bottom Fade (barrier: 0..1)", Range(0, 1)) = 0
        _EdgeSoftness ("Edge Softness", Range(0.1, 8)) = 2
        _NoiseScale ("Noise Scale", Float) = 0
        _NoiseSpeed ("Noise Speed", Float) = 0.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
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
                half4 _Color;
                float _Intensity, _LengthFade, _BottomFade, _EdgeSoftness, _NoiseScale, _NoiseSpeed;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            V vert(A v)
            {
                V o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float facing = abs(dot(normalize(i.normalWS), viewDir));
                float edge = pow(facing, _EdgeSoftness);              // bright through the middle, soft at the rims
                float along = lerp(1, 1 - i.uv.y, _LengthFade);       // fades toward the tip / top
                along *= along;
                float bottom = lerp(1, saturate(1 - i.uv.y * 1.2), _BottomFade);
                float n = 1;
                if (_NoiseScale > 0)
                {
                    float2 p = i.uv * float2(_NoiseScale * 8, _NoiseScale) + float2(_Time.y * _NoiseSpeed, -_Time.y * _NoiseSpeed * 0.6);
                    n = 0.35 + 0.65 * noise(p) * noise(p * 2.3 + 7);
                }
                return half4(_Color.rgb * _Intensity * edge * along * bottom * n, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
