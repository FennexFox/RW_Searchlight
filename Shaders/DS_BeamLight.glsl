// What DS_Beam.frag.glsl and DS_PawnLight.frag.glsl have in common. Include it below the uniforms u.
// Tests/BeamShadeReader.cs repeats it on the CPU. Change both together.

const float LensForward = 35.0 / 128.0;

// The edge of the lit ground, as a share of the cone's half angle. The sampled light ends at 1.
const float EdgeInner = 0.5;
const float EdgeOuter = 1.1;
// Where the light is cut off, in multiples of the aim distance.
const float FadeFrom = 1.8;
const float FadeTo = 2.0;
// Share of the light in the air that is drawn where the beam passes above dark ground.
const float AirAboveGround = 0.5;

// The beam's brightness with nothing in its way.
float Gradient(float lane, float depth, float limit)
{
    float body = u._Shape.z, radial, along = min(1.0, depth / body);
    if (depth <= body) radial = min(1.0, 0.55 + along * 2.25) * (1.0 - 0.5 * along);
    else
    {
        float remaining = clamp((limit - depth) / max(0.001, limit - body), 0.0, 1.0);
        radial = 0.5 * remaining * remaining * (3.0 - 2.0 * remaining);
    }
    // A six-cell cross-section halves the brightness.
    float spread = 2.0 * u._Shape.w * along / 6.0;
    return clamp(radial * (1.0 - lane * lane) / (1.0 + spread * spread), 0.0, 1.0);
}

// Share of the lamp's light that something at a height above the ground gets. The lamp hangs at a height and its cone
// points down at the aim point. Past that point the light thins out. BeamPose.ConeShare and Falloff do the same for the
// sampled light.
float Landing(float lane, float along, float height)
{
    float h = u._Cone.x, d = u._Cone.y, drop = h - height;
    float vertical = (drop * d - h * along) / ((along * d + drop * h) * u._Cone.z);
    float light = 1.0 - smoothstep(EdgeInner, EdgeOuter, length(vec2(lane, vertical)));
    if (along > d) light *= pow((d * d + h * h) / (along * along + h * h), 1.5) * (1.0 - smoothstep(FadeFrom, FadeTo, along / d));
    return light;
}

// Brightness of the ground, or of something at a height above it, with nothing in the way.
float Spot(float lane, float depth, float height)
{
    return Gradient(0.0, min(depth, u._Shape.z), u._Shape.z + 1.0) * Landing(lane, depth + LensForward, height);
}
