using System;

// Repeats the shading of Shaders/DS_Beam.frag.glsl and DS_BeamLight.glsl on the CPU, from the same numbers the shader gets, so
// that tests can ask how much light is drawn at a point. The geometry tests check that it holds the same constants.
internal sealed class BeamShadeReader
{
    internal const int Lanes = 129, MaxSpans = 24;
    internal const float LensForward = 35f / 128f;
    internal const float SoftBase = 0.04f, SoftGrowth = 0.025f, SoftMax = 0.5f;
    internal const float StartRamp = 0.12f, EndShare = 0.1f, EndMin = 0.1f, EndMax = 1.2f;
    internal const float EdgeInner = 0.5f, EdgeOuter = 1.1f, FadeFrom = 1.8f, FadeTo = 2f, AirAboveGround = 0.5f;

    private readonly float[] texels;
    private readonly float lensHalfWidth, spread, bodyLength, capDepth, lampHeight, range, slope;

    // Texels hold start, end, ground and air for each span, lane after lane.
    internal BeamShadeReader(float[] texels, float lensHalfWidth, float spread, float bodyLength, float capDepth,
        float lampHeight, float range, float slope)
    {
        this.texels = texels;
        this.lensHalfWidth = lensHalfWidth;
        this.spread = spread;
        this.bodyLength = bodyLength;
        this.capDepth = capDepth;
        this.lampHeight = lampHeight;
        this.range = range;
        this.slope = slope;
    }

    internal static float EndFade(float start, float end) => Clamp(EndShare * (end - start), EndMin, EndMax);

    // Brightness of the ground at a point relative to the lamp. Zero where no light lands.
    internal float GroundLight(float x, float z, float forwardX, float forwardZ)
    {
        float depth = x * forwardX + z * forwardZ - LensForward;
        float halfWidth = lensHalfWidth + Math.Max(0f, depth) * spread;
        float lane = (x * forwardZ - z * forwardX) / halfWidth;
        if (depth < 0f || halfWidth <= 0f || Math.Abs(lane) >= EdgeOuter) return 0f;
        return Gradient(0f, Math.Min(depth, bodyLength)) * Landing(lane, depth + LensForward) * Transmission(Clamp(lane, -1f, 1f), depth, out _);
    }

    // Share of the light left on the ground and in the air.
    internal float Transmission(float lane, float depth, out float air)
    {
        float perCell = 0.5f * (Lanes - 1) / Math.Max(0.02f, lensHalfWidth + Math.Max(0f, depth) * spread);
        float center = (lane + 1f) * 0.5f * (Lanes - 1);
        float sum = 0f, weight = 0f;
        for (int k = -4; k <= 4; k++)
        {
            float offset = k / 4f, near = 1.05f - Math.Abs(offset);
            int column = (int)Clamp((float)Math.Floor(center + offset * SoftMax * perCell + 0.5f), 0f, Lanes - 1);
            for (int i = column * MaxSpans * 4, stop = i + MaxSpans * 4; i < stop && texels[i + 1] > 0f; i += 4)
            {
                float start = texels[i], end = texels[i + 1];
                if (depth <= start || depth >= end + EndFade(start, end)) continue;
                float w = near * near * Math.Max(texels[i + 2], texels[i + 3]);
                sum += w * start;
                weight += w;
            }
        }
        air = 1f;
        if (weight <= 0f) return 1f;
        float soft = Math.Min(SoftMax, SoftBase + SoftGrowth * Math.Max(0f, depth - sum / weight)) * perCell;
        float ground = 0f, norm = 0f;
        air = 0f;
        for (int k = -4; k <= 4; k++)
        {
            float offset = k / 4f, w = 1.1f - offset * offset;
            float position = Clamp(center + offset * soft, 0f, Lanes - 1.001f);
            int left = (int)position;
            float leftGround = Column(left, depth, out float leftAir), rightGround = Column(left + 1, depth, out float rightAir);
            ground += w * (leftGround + (rightGround - leftGround) * (position - left));
            air += w * (leftAir + (rightAir - leftAir) * (position - left));
            norm += w;
        }
        air /= norm;
        return ground / norm;
    }

    internal float Landing(float lane, float along, float height = 0f)
    {
        float h = lampHeight, d = range, drop = h - height;
        float vertical = (drop * d - h * along) / ((along * d + drop * h) * slope);
        float light = 1f - Smooth(EdgeInner, EdgeOuter, (float)Math.Sqrt(lane * lane + vertical * vertical));
        if (along > d) light *= (float)Math.Pow((d * d + h * h) / (along * along + h * h), 1.5) * (1f - Smooth(FadeFrom, FadeTo, along / d));
        return light;
    }

    internal float Gradient(float lane, float depth)
    {
        float along = Math.Min(1f, depth / bodyLength), radial;
        float limit = bodyLength + capDepth * (float)Math.Sqrt(Math.Max(0f, 1f - lane * lane));
        if (depth <= bodyLength) radial = Math.Min(1f, 0.55f + along * 2.25f) * (1f - 0.5f * along);
        else
        {
            float remaining = Clamp((limit - depth) / Math.Max(0.001f, limit - bodyLength), 0f, 1f);
            radial = 0.5f * remaining * remaining * (3f - 2f * remaining);
        }
        float width = 2f * capDepth * along / 6f;
        return Clamp(radial * (1f - lane * lane) / (1f + width * width), 0f, 1f);
    }

    private float Column(int lane, float depth, out float air)
    {
        float ground = 1f;
        air = 1f;
        for (int i = lane * MaxSpans * 4, stop = i + MaxSpans * 4; i < stop && texels[i + 1] > 0f; i += 4)
        {
            float start = texels[i], end = texels[i + 1];
            if (depth <= start) continue;
            float fade = EndFade(start, end);
            float dark = Smooth(start, start + StartRamp, depth) * (1f - Smooth(end - fade, end + fade, depth));
            ground *= 1f - texels[i + 2] * dark;
            air *= 1f - texels[i + 3] * dark;
        }
        return ground;
    }

    private static float Smooth(float low, float high, float x)
    {
        float t = Clamp((x - low) / (high - low), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Clamp(float value, float low, float high) => Math.Max(low, Math.Min(high, value));
}
