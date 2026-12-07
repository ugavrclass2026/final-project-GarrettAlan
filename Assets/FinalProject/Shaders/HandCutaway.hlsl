// Hand cutaway (Task 28): hides the pixels of towers, roofs and balconies near a giant's hands, so a
// giant reaching toward a wall sees a round hole open in it, growing as the hand gets closer.
//
// Each hand is a sphere, set every frame by HandCutaway.cs as a global vector: xyz = the hand's world
// position, w = the sphere's radius (0 = no hole for that hand). Where a wall crosses the sphere it is
// cut, so a hand still outside the wall opens a small hole that widens to the full radius as the hand
// reaches the wall. The outer _HandCutawayEdge meters of the sphere fade out with a fixed dither pattern
// instead of a hard edge (real transparency would need sorting and blending, which Quest can't afford).
//
// Included by HandCutawayLit.shader after a URP pass file; the include guards below pick the wrapper for
// that pass. Each wrapper rebuilds the pixel's world position from its screen position and depth (the
// same in every pass, with no change to URP's vertex shaders), discards it if it's in a hole, and
// otherwise runs URP's own fragment function. The ShadowCaster pass doesn't include this file, so a cut
// wall still casts its whole shadow.

#ifndef FINALPROJECT_HAND_CUTAWAY_INCLUDED
#define FINALPROJECT_HAND_CUTAWAY_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRendering.hlsl"

// Globals, outside UnityPerMaterial, so the SRP Batcher still batches these materials with Lit's.
float4 _HandCutawayHand0;
float4 _HandCutawayHand1;
float _HandCutawayEdge;

// 1 = keep the pixel, 0 = fully inside the hole, in between = in the faded edge.
float HandCutawayKeep(float3 positionWS, float4 hand)
{
    float radius = hand.w;
    if (radius <= 0.0)
        return 1.0;
    float edge = clamp(_HandCutawayEdge, 1e-4, radius);
    return saturate((distance(positionWS, hand.xyz) - (radius - edge)) / edge);
}

// Discards this pixel if it's inside a hand's hole. positionCS is the fragment's SV_POSITION.
void HandCutawayClip(float4 positionCS)
{
    if (_HandCutawayHand0.w <= 0.0 && _HandCutawayHand1.w <= 0.0)
        return;
    // Same reconstruction as URP's screen-space decals (ShaderPassDecal.hlsl): pixel position to
    // normalized screen position (undoing Quest's foveated rendering), then through the eye's inverse
    // view-projection with the pixel's own depth.
    float2 positionSS = FoveatedRemapNonUniformToLinearCS(positionCS.xy) * _ScreenSize.zw;
    float3 positionWS = ComputeWorldSpacePosition(positionSS, positionCS.z, UNITY_MATRIX_I_VP);
    float keep = min(HandCutawayKeep(positionWS, _HandCutawayHand0), HandCutawayKeep(positionWS, _HandCutawayHand1));
    // Fixed (not per-frame) noise, so the faded edge doesn't shimmer; kept inside (0, 1) so a pixel
    // with keep = 1 is never cut and one with keep = 0 always is.
    float noise = lerp(0.002, 0.998, InterleavedGradientNoise(positionCS.xy, 0));
    clip(keep - noise);
}

#if defined(UNIVERSAL_FORWARD_LIT_PASS_INCLUDED)
void HandCutawayLitPassFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HandCutawayClip(input.positionCS);
    LitPassFragment(input, outColor
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#endif

#if defined(UNIVERSAL_LIT_GBUFFER_PASS_INCLUDED)
GBufferFragOutput HandCutawayGBufferPassFragment(Varyings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HandCutawayClip(input.positionCS);
    return LitGBufferPassFragment(input);
}
#endif

#if defined(UNIVERSAL_DEPTH_ONLY_PASS_INCLUDED)
half HandCutawayDepthOnlyFragment(Varyings input) : SV_TARGET
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HandCutawayClip(input.positionCS);
    return DepthOnlyFragment(input);
}
#endif

#if defined(UNIVERSAL_FORWARD_LIT_DEPTH_NORMALS_PASS_INCLUDED)
void HandCutawayDepthNormalsFragment(
    Varyings input
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    HandCutawayClip(input.positionCS);
    DepthNormalsFragment(input, outNormalWS
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#endif

#endif // FINALPROJECT_HAND_CUTAWAY_INCLUDED
