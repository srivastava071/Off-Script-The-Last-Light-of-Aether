// Stylized water for URP (sea, ravine stream, flooded chamber).
// Depth-based colour (shallow → deep), soft shoreline foam, gentle vertex waves, fresnel sky tint and a sun glint.
// Needs the URP asset's Depth Texture on (the island art pass turns it on).
Shader "OffScript/StylizedWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.30, 0.78, 0.80, 0.55)
        _DeepColor ("Deep Color", Color) = (0.05, 0.28, 0.45, 0.95)
        _HorizonColor ("Horizon (fresnel) Color", Color) = (0.70, 0.85, 0.95, 1)
        _DepthRange ("Depth Range (m)", Float) = 6
        _FoamColor ("Foam Color", Color) = (1, 1, 1, 1)
        _FoamDistance ("Foam Distance (m)", Float) = 0.8
        _FoamNoiseScale ("Foam Noise Scale", Float) = 0.6
        _WaveHeight ("Wave Height (m)", Float) = 0.15
        _WaveLength ("Wave Length (m)", Float) = 14
        _WaveSpeed ("Wave Speed", Float) = 0.6
        _Glint ("Sun Glint", Range(0, 2)) = 0.8
        _FlowDir ("Flow Direction (xz) / Speed (z)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardWater"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _HorizonColor, _FoamColor;
                float _DepthRange, _FoamDistance, _FoamNoiseScale, _WaveHeight, _WaveLength, _WaveSpeed, _Glint;
                float4 _FlowDir;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Cheap value noise for foam.
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }

            float3 Wave(float3 p, out float3 n)
            {
                float k = 6.2831853 / max(_WaveLength, 0.1);
                float t = _Time.y * _WaveSpeed;
                float a = sin((p.x * 0.8 + p.z * 0.6) * k + t);
                float b = sin((p.x * -0.4 + p.z * 0.9) * k * 1.7 + t * 1.3);
                float h = (a + 0.5 * b) * _WaveHeight;
                float dx = (cos((p.x * 0.8 + p.z * 0.6) * k + t) * 0.8 * k + 0.5 * cos((p.x * -0.4 + p.z * 0.9) * k * 1.7 + t * 1.3) * -0.4 * k * 1.7) * _WaveHeight;
                float dz = (cos((p.x * 0.8 + p.z * 0.6) * k + t) * 0.6 * k + 0.5 * cos((p.x * -0.4 + p.z * 0.9) * k * 1.7 + t * 1.3) * 0.9 * k * 1.7) * _WaveHeight;
                n = normalize(float3(-dx, 1, -dz));
                return float3(p.x, p.y + h, p.z);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 n;
                ws = Wave(ws, n);
                o.positionWS = ws;
                o.normalWS = n;
                o.positionCS = TransformWorldToHClip(ws);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float waterDepth = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float thickness = max(0, sceneDepth - waterDepth);

                float depth01 = saturate(thickness / max(_DepthRange, 0.01));
                half4 col = lerp(_ShallowColor, _DeepColor, depth01);

                // Fresnel: grazing angles reflect the bright horizon.
                // Ripples per pixel (the sea mesh is coarse): big waves + a smaller moving ripple layer.
                float3 nBig;
                Wave(i.positionWS, nBig);
                float2 rp = i.positionWS.xz * 0.35 + _Time.y * float2(0.21, 0.13);
                float rx = noise(rp) - noise(rp + float2(0.7, 0));
                float rz = noise(rp) - noise(rp + float2(0, 0.7));
                i.normalWS = normalize(nBig + float3(rx, 0, rz) * 0.35);

                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float fres = pow(1 - saturate(dot(viewDir, i.normalWS)), 4);
                col.rgb = lerp(col.rgb, _HorizonColor.rgb, fres * 0.6);

                // Sun glint.
                Light sun = GetMainLight();
                float3 h = normalize(sun.direction + viewDir);
                float spec = pow(saturate(dot(i.normalWS, h)), 180) * _Glint;
                col.rgb += sun.color * spec;
                float ndl = saturate(dot(i.normalWS, sun.direction) * 0.5 + 0.5);
                col.rgb *= (0.75 + 0.25 * ndl) * (sun.color * 0.9 + 0.1);

                // Shoreline foam: broken by moving noise.
                float2 flow = _FlowDir.xy * _FlowDir.z * _Time.y;
                float n1 = noise(i.positionWS.xz * _FoamNoiseScale + flow + _Time.y * 0.15);
                float foamEdge = 1 - saturate(thickness / max(_FoamDistance, 0.01));
                float foam = step(0.55 - foamEdge * 0.5, n1 * foamEdge + foamEdge * 0.6);
                col.rgb = lerp(col.rgb, _FoamColor.rgb, foam * _FoamColor.a);
                col.a = saturate(max(col.a, foam * 0.9));

                col.rgb = MixFog(col.rgb, i.fogFactor);
                return col;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
