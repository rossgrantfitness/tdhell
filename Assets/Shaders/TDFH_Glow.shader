// Unlit emissive surface (eyes, fire, gates, effects). Drawn in the transparent queue so it skips the depth/normals
// prepass: the ink outline is not drawn over glows, and bloom picks up their HDR color.
Shader "TDFH/Glow"
{
    Properties
    {
        _BaseColor("Color", Color) = (1,1,1,1)
        _UseVertexColor("Use Vertex Color", Float) = 0
        _Flash("Hit Flash", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On Cull Back Blend One Zero
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _UseVertexColor;
                half _Flash;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half4 color : COLOR; half fog : TEXCOORD0; };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 c = _BaseColor.rgb * lerp(half3(1,1,1), i.color.rgb, _UseVertexColor);
                return half4(MixFog(c, i.fog * 0.5 + 0.5), 1); // glows punch through half the fog
            }
            ENDHLSL
        }
    }
    FallBack Off
}
