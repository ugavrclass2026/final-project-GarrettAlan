// A hider's circle on the spectator screen (Task 35, SpectatorHiderMarkers): a disc in the hider's color
// with a white rim and a thin dark outline, drawn on a camera-facing quad on top of everything (no depth
// test, overlay queue), so the crowd sees hiders through towers and bridges. Spectator only (desktop, no
// stereo needed); the color comes per marker through a MaterialPropertyBlock (_BaseColor).
Shader "FinalProject/SpectatorMarker"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 0.5, 0, 1)
        _Fill ("Fill opacity", Range(0, 1)) = 0.85
        _RimInner ("Rim inner radius (0-1)", Range(0, 1)) = 0.7
        _RimOuter ("Rim outer radius (0-1)", Range(0, 1)) = 0.88
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SpectatorMarker"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Fill;
                half _RimInner;
                half _RimOuter;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = length(input.uv - 0.5) * 2.0; // 0 at the center, 1 at the quad's inscribed circle
                float aa = max(fwidth(r), 1e-4);
                half inside = 1.0 - smoothstep(1.0 - aa, 1.0, r);
                half rim = smoothstep(_RimInner - aa, _RimInner, r) * (1.0 - smoothstep(_RimOuter - aa, _RimOuter, r));
                half outline = smoothstep(_RimOuter - aa, _RimOuter, r);

                half3 color = _BaseColor.rgb;
                half alpha = _Fill;
                color = lerp(color, half3(1, 1, 1), rim);
                alpha = lerp(alpha, 1.0, rim);
                color = lerp(color, half3(0.05, 0.05, 0.05), outline);
                alpha = lerp(alpha, 0.9, outline);
                return half4(color, alpha * inside);
            }
            ENDHLSL
        }
    }
}
