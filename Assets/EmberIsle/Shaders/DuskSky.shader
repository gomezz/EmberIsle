Shader "EmberIsle/Dusk Sky"
{
    Properties
    {
        _Top ("Top", Color) = (0.2,0.2,0.4,1)
        _Horizon ("Horizon", Color) = (1,0.6,0.4,1)
        _Sun ("Sun", Color) = (1,0.8,0.5,1)
        _SunDir ("Sun Direction", Vector) = (0,0.3,1,0)
        _Stars ("Stars", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Top; half4 _Horizon; half4 _Sun; float4 _SunDir; half _Stars;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }
            float Hash(float3 p) { return frac(sin(dot(p, float3(12.9898, 78.233, 37.719))) * 43758.5453); }
            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 c = lerp(_Horizon.rgb, _Top.rgb, pow(saturate(d.y), 0.55));
                float s = saturate(dot(d, normalize(_SunDir.xyz)));
                c += _Sun.rgb * (pow(s, 12) * 0.35 + smoothstep(0.9975, 0.9985, s) * 1.4) * _Sun.a;
                float3 q = d * 90;
                float3 cell = floor(q);
                float star = step(0.991, Hash(cell)) * smoothstep(0.35, 0.05, length(frac(q) - 0.5));
                c += star * _Stars * saturate(d.y * 4);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
