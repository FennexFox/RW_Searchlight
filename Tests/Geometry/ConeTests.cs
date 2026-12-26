using System;
using DirectedSearchlights;

// Which ground the cone of a lamp lights, checked against angles measured at the lamp.
static partial class Program
{
    static void RunConeTests()
    {
        // The first and last lit cell in front of the lamp, for the default width.
        (int, int) Lit(float lamp, float aim, float height)
        {
            var pose = new BeamPose(0, 0, 0f, aim, 4f, lamp);
            int first = 0, last = 0;
            for (int z = 1; z <= 130; z++)
            {
                if (!pose.TryGetLane(0f, z, out float lane, out float depth) || BeamLightField.IntensityAt(pose, lane, depth, height) == 0) continue;
                if (first == 0) first = z;
                Check(last == 0 || last == z - 1, "the lit ground has no gaps");
                last = z;
            }
            return (first, last);
        }
        Check(Lit(6f, 10f, 0f) == (7, 16) && Lit(6f, 30f, 0f).Item1 == 23 && Lit(6f, 60f, 0f).Item1 == 45, "a tower's light starts where its cone meets the ground");
        Check(Lit(2f, 10f, 0f).Item1 == 5 && Lit(2f, 30f, 0f).Item1 == 15 && Lit(2f, 60f, 0f).Item1 == 30, "a turret's light starts at half its aim distance");
        Check(Lit(6f, 30f, 1f).Item1 == 19 && Lit(2f, 30f, 1f).Item1 == 8 && Lit(2f, 30f, 2f).Item1 == 1, "a person is lit nearer than the ground, and a tall thing nearer still");
        Check(Lit(6f, 30f, 1f).Item2 <= Lit(6f, 30f, 0f).Item2 && Lit(2f, 30f, 1f).Item2 == Lit(2f, 30f, 0f).Item2, "past the aim point a person is lit no farther than the ground");

        byte At(float lamp, float share)
        {
            var pose = new BeamPose(0, 0, 0f, 60f, 4f, lamp);
            return BeamLightField.IntensityAt(pose, 0f, 60f * share - BeamPose.LensForward);
        }
        Check(At(2f, 1f) == 36 && At(2f, 1.25f) == 18 && At(2f, 1.5f) == 10 && At(2f, 2f) == 0 && At(6f, 1f) == 36 && At(6f, 1.25f) == 13 && At(6f, 1.5f) == 2,
            "the light thins out past the aim point");

        // Walking toward the lit ground, a person is lit from the head down.
        var walk = new BeamPose(0, 0, 0f, 30f, 4f, 2f);
        float Part(float z, float height = 1f) => walk.LitPart(0f, z - BeamPose.LensForward, height);
        Check(Part(7f) == 0f && Math.Abs(Part(11.2f) - 0.5f) < 0.01f && Part(15f) == 1f && Part(45f) == 1f && Part(11.2f, 0f) == 0f && Part(15f, 0f) == 1f,
            "the lit part of a person grows from the head to the feet");
        int before = 0;
        for (int z = 1; z <= 15; z++)
        {
            int light = BeamLightField.IntensityAt(walk, 0f, z - BeamPose.LensForward, 1f);
            Check(light >= before, "a person gets brighter on the way to the lit ground");
            before = light;
        }

        var random = new Random(612);
        int lit = 0, dark = 0;
        float largest = 0f, beyond = 0f, body = 0f;
        for (int i = 0; i < 200000; i++)
        {
            float lamp = i % 2 == 0 ? 2f : 6f, range = 3f + 57f * (float)random.NextDouble();
            var pose = new BeamPose(0, 0, 0f, range, 2f + 4f * (float)random.NextDouble(), lamp);
            float along = 0.4f + 2.1f * range * (float)random.NextDouble(), height = i % 3 == 0 ? 0f : 3f * (float)random.NextDouble();
            // The thing covers the angles between its foot and its top.
            double axis = Math.Atan2(lamp, range), foot = Math.Atan2(lamp, along), top = Math.Atan2(lamp - height, along);
            double away = axis > foot ? axis - foot : axis < top ? top - axis : 0.0, half = pose.HalfAngle * Math.PI / 180.0;
            if (Math.Abs(away - half) < 0.0001 || Math.Abs(along - 2f * range) < 0.01f) continue;
            bool expected = away < half && along < 2f * range, inside = pose.TryGetLane(0f, along, out float lane, out float depth);
            float share = pose.ConeShare(lane, depth, height);
            bool found = inside && share <= 1f;
            if (found != expected) Check(false, $"lamp {lamp}, range {range}, distance {along}, height {height}: lit is {expected}");
            if (expected) lit++; else dark++;
            if (height > 0f)
            {
                // Count the heights inside the cone.
                int above = 0;
                for (int n = 0; n < 100; n++) if (Math.Abs(Math.Atan2(lamp - height * (n + 0.5f) / 100f, along) - axis) <= half) above++;
                if (Math.Abs(pose.LitPart(lane, depth, height) - above / 100f) > 0.021f) Check(false, $"lamp {lamp}, range {range}, distance {along}, height {height}: {above}% is in the light");
            }

            // The light drawn on a body, averaged over its height, against the light the game counts.
            if (height > 0f && inside && along < 2f * range)
            {
                var onBody = new BeamShadeReader(Array.Empty<float>(), BeamPose.LensHalfWidth, pose.Spread, pose.BodyLength, pose.CapDepth, lamp, range, pose.Slope);
                float seen = 0f, best = Math.Min(1f, share);
                for (int n = 0; n < 20; n++) seen += 0.05f * onBody.Landing(lane, along, height * (n + 0.5f) / 20f);
                float counted = share > 1f ? 0f : (0.2f + 0.8f * (1f - best * best)) * pose.LitPart(lane, depth, height) * pose.Falloff(depth);
                body = Math.Max(body, Math.Abs(seen - counted));
            }

            // The picture and the game agree on how bright the ground is. Only the profile across the edge differs.
            if (height > 0f || !inside) continue;
            float side = 1.2f * (float)random.NextDouble();
            share = pose.ConeShare(side, depth);
            var drawn = new BeamShadeReader(Array.Empty<float>(), BeamPose.LensHalfWidth, pose.Spread, pose.BodyLength, pose.CapDepth, lamp, range, pose.Slope);
            float picture = drawn.Landing(side, along), game = share > 1f ? 0f : (0.2f + 0.8f * (1f - share * share)) * pose.Falloff(depth);
            if (share > 1f) beyond = Math.Max(beyond, picture);
            else largest = Math.Max(largest, Math.Abs(picture - game));
            if (share >= BeamPose.DrawnEdge + 0.001f && picture > 0f) Check(false, "nothing is drawn past the soft edge");
        }
        Console.WriteLine($"Cone: {lit} lit and {dark} dark points; drawn and sampled brightness differ by at most {largest:F3}, and {beyond:F3} is drawn past the edge. On a body they differ by at most {body:F3}.");
        Check(lit > 50000 && dark > 50000, "the cone tests cover lit and dark points");
        Check(largest < 0.25f && beyond < 0.08f, "the drawn ground is as bright as the sampled light");
    }
}
