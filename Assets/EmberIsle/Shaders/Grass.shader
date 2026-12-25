// Instanced grass: takes its colour from the ground, sways, and parts around the traveller.
Shader "EmberIsle/Grass"
{
    Properties
    {
        _Wind ("Wind", Float) = 0.16
        _FadeStart ("Fade start", Float) = 48
        _FadeEnd ("Fade end", Float) = 70
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Wind, _FadeStart, _FadeEnd;
            CBUFFER_END
            float4 _PlayerFocus;

            UNITY_INSTANCING_BUFFER_START(PerTuft)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_INSTANCING_BUFFER_END(PerTuft)

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 color : TEXCOORD1;
                half2 tipFog : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                half tip = v.uv.y; // 0 at the root, 1 at the point
                float3 root = TransformObjectToWorld(float3(0, 0, 0));
                float shrink = 1 - smoothstep(_FadeStart, _FadeEnd, distance(root, _WorldSpaceCameraPos));
                float3 p = TransformObjectToWorld(v.positionOS.xyz * shrink);

                float t = _Time.y, bend = tip * tip;
                float gust = sin(t * 1.4 + root.x * 0.22 + root.z * 0.15) * 0.6 + 0.4;
                float2 lean = float2(1, 0.45) * (gust * _Wind) + float2(sin(t * 3.7 + root.x * 3), cos(t * 3.1 + root.z * 3)) * (_Wind * 0.22);

                float2 away = root.xz - _PlayerFocus.xz;
                float near = length(away);
                float push = smoothstep(1.0, 0.25, near) * _PlayerFocus.w * step(abs(root.y - _PlayerFocus.y + 1), 1.2);
                lean += away / max(near, 0.05) * push * 0.4;
                p.xz += lean * bend * shrink;
                p.y -= dot(lean, lean) * bend * 0.8 + push * tip * 0.1;

                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.color = UNITY_ACCESS_INSTANCED_PROP(PerTuft, _Tint).rgb;
                o.tipFog = half2(tip, ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half tip = i.tipFog.x;
                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = half3(0, 1, 0); // lit like the ground it grows from, so the two blend
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.bakedGI = SampleSH(input.normalWS);
                input.shadowMask = 1;
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = i.color * lerp(0.72, 1.4, tip);
                surface.occlusion = 1;
                surface.alpha = 1;
                Light sun = GetMainLight(input.shadowCoord);
                half through = pow(saturate(dot(-input.viewDirectionWS, sun.direction)), 3);
                surface.emission = surface.albedo * sun.color * (through * tip * 0.6 * sun.shadowAttenuation);
                half4 c = UniversalFragmentPBR(input, surface);
                c.rgb = MixFog(c.rgb, i.tipFog.y);
                return c;
            }
            ENDHLSL
        }
    }
}
