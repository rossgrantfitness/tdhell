// Full-screen comic ink lines: edges where depth jumps (silhouettes) or the surface normal turns (creases).
// Run by a Full Screen Pass renderer feature before transparents, so glows and effects stay clean on top.
Shader "TDFH/InkOutline"
{
    Properties
    {
        _InkColor("Ink Color", Color) = (0.08, 0.03, 0.05, 1)
        _Thickness("Thickness (px at 1080p)", Float) = 1.4
        _DepthThreshold("Depth Threshold (relative)", Float) = 0.035
        _NormalThreshold("Normal Threshold", Float) = 0.35
        _FadeStart("Fade Start", Float) = 90
        _FadeEnd("Fade End", Float) = 170
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "InkOutline"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            half4 _InkColor;
            float _Thickness, _DepthThreshold, _NormalThreshold, _FadeStart, _FadeEnd;

            float Eye(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float2 o = max(1.0, _Thickness * _ScreenParams.y / 1080.0) / _ScreenParams.xy; // never under a pixel, or small windows lose their ink
                float2 u1 = uv + float2(o.x, o.y), u2 = uv + float2(-o.x, -o.y), u3 = uv + float2(o.x, -o.y), u4 = uv + float2(-o.x, o.y);

                float d0 = Eye(uv);
                // Ink goes on the nearer side of a depth jump, so lines hug the object instead of doubling.
                float dd = max(max(Eye(u1) - d0, Eye(u2) - d0), max(Eye(u3) - d0, Eye(u4) - d0));
                float depthEdge = step(_DepthThreshold * d0, dd);

                float3 n0 = SampleSceneNormals(uv);
                float nd = min(min(dot(n0, SampleSceneNormals(u1)), dot(n0, SampleSceneNormals(u2))),
                               min(dot(n0, SampleSceneNormals(u3)), dot(n0, SampleSceneNormals(u4))));
                float normalEdge = step(nd, 1 - _NormalThreshold);

                float edge = max(depthEdge, normalEdge) * (1 - saturate((d0 - _FadeStart) / max(_FadeEnd - _FadeStart, 1)));
                return half4(lerp(col.rgb, _InkColor.rgb, edge * _InkColor.a), col.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
