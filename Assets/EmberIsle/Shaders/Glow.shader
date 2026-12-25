Shader "EmberIsle/Glow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1,0.6,0.2,1)
        [Toggle] _Round ("Round sprite (off = vertical beam)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half _Round;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv; o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half beam = (1 - i.uv.y) * (1 - i.uv.y);
                half disc = smoothstep(1, 0, length(i.uv * 2 - 1));
                half4 c = _Color * i.color;
                c.a *= lerp(beam, disc, _Round);
                return c;
            }
            ENDHLSL
        }
    }
}
