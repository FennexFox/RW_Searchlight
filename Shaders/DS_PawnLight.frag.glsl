#version 450

// Lights a pawn by how far it reaches into a beam, from the head down. The beam itself lies below pawns and does not
// light them. This draws only on marked pixels, see DS_PawnMark.frag.glsl. The C# side is PawnLight.

layout(location = 0) in vec2 vWorld;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Lens;   // @default = vec4(0.0, 0.0, 0.0, 1.0)
    vec4 _Shape;  // @default = vec4(0.1, 0.03, 60.0, 2.0)
    vec4 _Ground; // @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _Cone;   // @default = vec4(2.0, 60.0, 0.03, 0.0)
    vec4 _Pawn;   // @default = vec4(0.0, 1.0, 0.0, 1.0)
    vec4 _Body;   // @default = vec4(1.0, 0.0, 0.0, 0.0)
} u;

layout(set = 2, binding = 1) uniform sampler2D _GrabSearchlightScene;

#include "DS_BeamLight.glsl"

// The light fades out beside the pawn, so that it leaves no edge on another pawn there.
const float SideFade = 0.25;

void main()
{
    float lane = u._Pawn.x, depth = u._Pawn.y, body = 0.0;
    if (u._Body.z > 0.5)
        // Lying down, the picture does not show height. Spread the light evenly.
        for (int i = 0; i < 5; i++) body += 0.2 * Spot(lane, depth, u._Body.x * (float(i) + 0.5) / 5.0);
    else body = Spot(lane, depth, u._Body.x * clamp((vWorld.y - u._Pawn.z) / u._Pawn.w, 0.0, 1.0));

    // The pawn stands on the axis of its square.
    vec2 forward = u._Lens.zw;
    float middle = u._Lens.x + (depth + LensForward) * forward.x + lane * (u._Shape.x + depth * u._Shape.y) * forward.y;
    float light = body * u._Body.y * (1.0 - smoothstep(u._Body.w, u._Body.w + SideFade, abs(vWorld.x - middle)));
    if (light <= 0.001) discard;
    vec3 scene = texelFetch(_GrabSearchlightScene, ivec2(gl_FragCoord.xy), 0).rgb;
    outColor = vec4(scene * u._Ground.rgb * light, 1.0);
}
