#version 450

// Draws one searchlight beam. The C# side is BeamRenderer and BeamShade.

layout(location = 0) in vec2 vWorld;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Lens;   // @default = vec4(0.0, 0.0, 0.0, 1.0)
    vec4 _Shape;  // @default = vec4(0.1, 0.03, 60.0, 2.0)
    vec4 _Ground; // @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _Air;    // @default = vec4(1.0, 1.0, 1.0, 0.16)
    vec4 _Cone;   // @default = vec4(2.0, 60.0, 0.03, 0.0)
    // How far north the head is drawn, and 1 for the pass above pawns and walls.
    vec4 _Raised; // @default = vec4(0.0, 0.0, 0.0, 0.0)
} u;

// Per lane, the depths where something shades the beam: start, end, share taken from the ground, share taken from the air.
layout(std430, set = 2, binding = 1) readonly buffer _Spans { vec4 spans[]; };
// The picture before any beam is drawn.
layout(set = 2, binding = 2) uniform sampler2D _GrabSearchlightScene;

#include "DS_BeamLight.glsl"

// Tests/BeamShadeReader.cs repeats the shadows on the CPU too. Change both together.
const int Lanes = 129;
const int MaxSpans = 24;

// Edges get softer with the distance from the thing that casts the shadow. Widths are in cells.
const float SoftBase = 0.04;
const float SoftGrowth = 0.025;
const float SoftMax = 0.5;
const float StartRamp = 0.12;
const float EndShare = 0.1;
const float EndMin = 0.1;
const float EndMax = 1.2;
// Light in the air from a raised head is drawn above whatever it passes over. In cells: a standing person and a wall.
const float AboveFrom = 1.0;
const float AboveTo = 2.0;

float EndFade(vec4 s) { return clamp(EndShare * (s.y - s.x), EndMin, EndMax); }

vec4 Span(int lane, int i) { return spans[lane * MaxSpans + i]; }

vec2 Column(int lane, float depth)
{
    vec2 light = vec2(1.0);
    for (int i = 0; i < MaxSpans; i++)
    {
        vec4 s = Span(lane, i);
        if (s.y <= 0.0) break;
        if (depth <= s.x) continue;
        float fade = EndFade(s);
        light *= 1.0 - s.zw * smoothstep(s.x, s.x + StartRamp, depth) * (1.0 - smoothstep(s.y - fade, s.y + fade, depth));
    }
    return light;
}

// Share of the light left on the ground and in the air.
vec2 Transmission(float lane, float depth, float halfWidth)
{
    float perCell = 0.5 * float(Lanes - 1) / max(0.02, halfWidth);
    float center = (lane + 1.0) * 0.5 * float(Lanes - 1);
    // The average distance to whatever shades this neighborhood sets the softness.
    float sum = 0.0, weight = 0.0;
    for (int k = -4; k <= 4; k++)
    {
        float offset = float(k) / 4.0;
        int column = clamp(int(floor(center + offset * SoftMax * perCell + 0.5)), 0, Lanes - 1);
        float near = 1.05 - abs(offset);
        for (int i = 0; i < MaxSpans; i++)
        {
            vec4 s = Span(column, i);
            if (s.y <= 0.0) break;
            if (depth <= s.x || depth >= s.y + EndFade(s)) continue;
            float w = near * near * max(s.z, s.w);
            sum += w * s.x;
            weight += w;
        }
    }
    if (weight <= 0.0) return vec2(1.0);
    float soft = min(SoftMax, SoftBase + SoftGrowth * max(0.0, depth - sum / weight)) * perCell;
    vec2 total = vec2(0.0);
    float norm = 0.0;
    for (int k = -4; k <= 4; k++)
    {
        float offset = float(k) / 4.0, w = 1.1 - offset * offset;
        float position = clamp(center + offset * soft, 0.0, float(Lanes - 1) - 0.001);
        int left = int(position);
        total += w * mix(Column(left, depth), Column(left + 1, depth), position - float(left));
        norm += w;
    }
    return total / norm;
}

// Half a color step of noise hides the bands an 8-bit image would show at night.
float Dither() { return (fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))) - 0.5) / 255.0; }

void main()
{
    vec2 local = vWorld - u._Lens.xy, forward = u._Lens.zw;
    float depth = dot(local, forward) - LensForward;
    float halfWidth = u._Shape.x + max(0.0, depth) * u._Shape.y;
    float lane = dot(local, vec2(forward.y, -forward.x)) / halfWidth;
    // The light in the air runs from the drawn head to the aim point. Only the picture is raised, not the lit ground.
    float airLane = lane, airDepth = depth, airHalfWidth = halfWidth, above = 0.0;
    if (u._Raised.x > 0.0)
    {
        vec2 raised = vec2(0.0, u._Raised.x), axis = forward * u._Cone.y - raised;
        float size = max(0.000001, length(axis));
        axis /= size;
        float along = dot(local - raised, axis) / size;
        airDepth = along * u._Cone.y - LensForward;
        airHalfWidth = u._Shape.x + max(0.0, airDepth) * u._Shape.y;
        airLane = dot(local - raised, vec2(axis.y, -axis.x)) / airHalfWidth;
        above = smoothstep(AboveFrom, AboveTo, u._Cone.x * (1.0 - along));
    }
    bool ground = u._Raised.y == 0.0 && depth >= 0.0 && halfWidth > 0.0 && abs(lane) < EdgeOuter;
    bool air = airDepth >= 0.0 && airHalfWidth > 0.0 && abs(airLane) < 1.0;
    if (!ground && !air) discard;
    // The beam in the air ends in a rounded cap at the aim point. On the ground it goes on.
    float beam = air ? Gradient(airLane, airDepth, u._Shape.z + u._Shape.w * sqrt(1.0 - airLane * airLane)) : 0.0;
    beam *= u._Raised.y > 0.0 ? above : 1.0 - above;
    float spot = ground ? Spot(lane, depth, 0.0) : 0.0;
    if (max(beam, spot) <= 0.001) discard;

    vec2 left = spot > 0.0 || u._Raised.x <= 0.0 ? Transmission(clamp(lane, -1.0, 1.0), depth, halfWidth) : vec2(0.0);
    float airLeft = u._Raised.x <= 0.0 ? left.y : beam > 0.0 ? Transmission(airLane, airDepth, airHalfWidth).y : 0.0;
    left = vec2(spot * left.x, max(beam * min(airLeft, AirAboveGround), spot * left.y));
    vec3 scene = texelFetch(_GrabSearchlightScene, ivec2(gl_FragCoord.xy), 0).rgb;
    // Lit ground shows its own color. The haze in the air covers whatever is below it.
    // Beams add up, because each starts from the picture without any of them.
    vec3 added = scene * u._Ground.rgb * left.x + (1.0 - scene) * u._Air.rgb * u._Air.a * left.y;
    outColor = vec4(max(vec3(0.0), added + Dither()), 1.0);
}
