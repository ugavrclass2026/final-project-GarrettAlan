// Darkened edges of the view for tiny players when a giant comes close (Task 32, GiantProximityVignette).
// Drawn on a quad in front of the camera like ScreenFade.shader (no depth test, drawn last, single-pass
// instanced / multiview stereo for Quest), just below the fade. The quad is 8x as wide as its distance,
// so `r = |uv - 0.5| * 8` is the tangent of the angle from straight ahead: clear inside _Inner, fully
// _Color.a dark outside _Outer.
Shader "FinalProject/Vignette"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0, 0, 0.9)
        _Inner ("Clear radius (tan of angle)", Float) = 2
        _Outer ("Dark radius (tan of angle)", Float) = 2.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay+90" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Vignette"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Inner;
                float _Outer;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float r = length(input.uv - 0.5) * 8.0;
                half a = smoothstep(_Inner, max(_Outer, _Inner + 0.01), r) * _Color.a;
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
