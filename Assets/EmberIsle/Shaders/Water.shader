// Rolling sea: clear over the shallows, foam where it meets land, and the evening sky on its surface.
Shader "EmberIsle/Water"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.35,0.7,0.68,1)
        _Deep ("Deep", Color) = (0.1,0.3,0.4,1)
        _Foam ("Foam", Color) = (1,0.95,0.85,1)
        _Clarity ("Depth you can see into", Float) = 1.6
        _FoamWidth ("Foam width", Float) = 0.42
        _WaveHeight ("Wave height", Float) = 0.11
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Shallow, _Deep, _Foam;
                float _Clarity, _FoamWidth, _WaveHeight;
            CBUFFER_END
            half4 _DuskTop, _DuskHorizon, _DuskSun; // set by DuskCycle
            float4 _DuskSunDir;
            float4 _BoatPlace; float _BoatWake; float4 _OarRipples[8]; // set by Boat: position, heading, how fast

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            void Wave(float2 dir, float k, float speed, float size, float2 p, inout float h, inout float2 slope)
            {
                float a = dot(dir, p) * k + _Time.y * speed;
                h += sin(a) * size;
                slope += dir * (cos(a) * k * size);
            }

            Varyings vert(float4 positionOS : POSITION)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(positionOS.xyz);
                float h = 0; float2 slope = 0;
                Wave(float2(0.86, 0.51), 0.23, 0.9, 1.0, p.xz, h, slope);
                Wave(float2(-0.42, 0.91), 0.31, 1.1, 0.7, p.xz, h, slope);
                Wave(float2(0.3, -0.95), 0.52, 1.5, 0.35, p.xz, h, slope);
                p.y += h * _WaveHeight;
                o.positionWS = p;
                o.normalWS = normalize(float3(-slope.x * _WaveHeight, 1, -slope.y * _WaveHeight));
                o.positionCS = TransformWorldToHClip(p);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 x)
            {
                float2 i = floor(x), f = frac(x);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x), lerp(Hash(i + float2(0,1)), Hash(i + float2(1,1)), f.x), f.y);
            }
            float Ripple(float2 p)
            {
                float t = _Time.y;
                return Noise(p * 0.9 + float2(t * 0.35, t * 0.2)) + Noise(p * 1.7 - float2(t * 0.3, t * 0.45)) * 0.6;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float raw = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 floorWS = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float depth = max(0, i.positionWS.y - floorWS.y);       // straight down, for foam
                float path = distance(floorWS, i.positionWS);           // along the view, for colour
                float3 toEye = _WorldSpaceCameraPos - i.positionWS;
                float away = length(toEye);
                float3 v = toEye / away;

                // Ripples soften with distance so the far sea stays calm instead of glittering.
                float2 p = i.positionWS.xz;
                float strength = 0.16 / (1 + away * 0.03);
                float r0 = Ripple(p);
                float2 ripple = float2(Ripple(p + float2(0.12, 0)) - r0, Ripple(p + float2(0, 0.12)) - r0) / 0.12;
                float3 n = normalize(i.normalWS - float3(ripple.x, 0, ripple.y) * strength);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 daylight = SampleSH(n) + sun.color * (saturate(dot(n, sun.direction)) * lerp(0.45, 1, sun.shadowAttenuation));

                half murk = 1 - exp(-min(path, depth * 3 + 0.2) / _Clarity);
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, saturate(depth / 3.2)) * daylight;

                float3 bounce = reflect(-v, n);
                bounce.y = abs(bounce.y);
                half3 sky = lerp(_DuskHorizon.rgb, _DuskTop.rgb, pow(saturate(bounce.y), 0.55));
                half fresnel = 0.03 + 0.72 * pow(1 - saturate(dot(n, v)), 4);
                half3 c = lerp(body, sky, fresnel);
                half glint = pow(saturate(dot(bounce, normalize(_DuskSunDir.xyz))), 180) * sun.shadowAttenuation * _DuskSun.a;
                c += _DuskSun.rgb * glint * 1.6;

                InputData inputData = (InputData)0; // the name the light loop below expects
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = uv;
                half3 lamps = 0;
                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light lamp = GetAdditionalLight(lightIndex, i.positionWS);
                    half spark = pow(saturate(dot(bounce, lamp.direction)), 40);
                    lamps += lamp.color * (min(lamp.distanceAttenuation, 1.0) * (saturate(dot(n, lamp.direction)) * 0.12 + spark * 0.5));
                LIGHT_LOOP_END
                #endif
                c += lamps;

                // Foam: a solid lip at the edge, then thin bands rolling in to shore.
                float edge = depth / _FoamWidth;
                float torn = Noise(p * 2.3 + _Time.y * 0.15) * 0.6 + Noise(p * 6.1 - _Time.y * 0.2) * 0.4;
                float lip = smoothstep(0.55, 0.25, edge + (torn - 0.5) * 0.7);
                float roll = frac(edge * 0.5 + _Time.y * 0.13 + torn * 0.22);
                float bands = smoothstep(0.84, 0.93, roll) * smoothstep(1.0, 0.96, roll) * saturate(1 - edge / 3.2) * smoothstep(0.32, 0.55, torn);
                // The boat's wake: two arms spreading from the bow and churned water behind.
                float2 fromBoat = p - _BoatPlace.xy;
                float behind = 2.0 - dot(fromBoat, _BoatPlace.zw), aside = abs(dot(fromBoat, float2(_BoatPlace.w, -_BoatPlace.z)));
                float arm = smoothstep(0.34, 0.0, abs(aside - 0.25 - behind * 0.3)) * smoothstep(0, 0.8, behind) * smoothstep(11, 2, behind);
                float churn = smoothstep(0.75, 0.1, aside) * smoothstep(4.0, 4.6, behind) * smoothstep(13, 4.5, behind);
                float wake = saturate(arm * 0.85 + churn * 0.5) * smoothstep(0.3, 0.62, torn) * _BoatWake;

                // Swirls left by the oars: a patch of froth that opens into a spreading ring.
                float stirred = 0;
                for (int k = 0; k < 8; k++)
                {
                    float4 o = _OarRipples[k];
                    float d = distance(p, o.xy) + (torn - 0.5) * 0.35, radius = 0.2 + o.z * 0.42;
                    float ring = smoothstep(0.13, 0.02, abs(d - radius)) * 0.8 + smoothstep(radius, radius * 0.3, d) * smoothstep(0.5, 0, o.z);
                    stirred = max(stirred, ring * o.w * smoothstep(2.4, 0.2, o.z));
                }
                stirred *= smoothstep(0.3, 0.55, torn);

                half foam = saturate(lip + bands * 0.75 + wake + stirred) * smoothstep(110, 60, away);
                c = lerp(c, _Foam.rgb * (daylight * 0.8 + lamps), foam);

                half alpha = saturate(max(max(murk, fresnel), foam) + glint);
                alpha *= smoothstep(0, 0.035, depth); // no hard line where water thins out on the sand
                return half4(MixFog(c, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
