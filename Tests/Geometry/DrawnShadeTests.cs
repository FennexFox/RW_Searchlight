using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using DirectedSearchlights;

// Compares the drawn shadows with the sampled light. They may differ only
// - within the soft edge on either side of the sampled edge,
// - in the caster's own cell, where the drawn shadow starts below the middle of the thing,
// - at the rounded end corners, on the outer 30% of the shadow's width.
// A pawn between two cells is drawn where it is seen, while the light is sampled by cell.
static partial class Program
{
    const float CornerFrom = 0.7f;

    static BeamShadeReader Read(BeamPose pose, BeamShade shade)
    {
        shade.Close();
        return new BeamShadeReader(MemoryMarshal.Cast<BeamShade.Span, float>(shade.Spans).ToArray(),
            BeamPose.LensHalfWidth, pose.Spread, pose.BodyLength, pose.CapDepth, pose.LampHeight, pose.Range, pose.Slope);
    }

    static BeamShadeReader Draw(BeamPose pose, params BeamShadowGeometry.CoverCell[] cells)
    {
        var shade = new BeamShade();
        foreach (var cell in cells)
            shade.AddCover(pose, cell.X, cell.Z, 1f - cell.Transmission, cell.ShadowScale, cell.Z * 1000 + cell.X, cell.ThingId);
        shade.ResolveSharedCells();
        return Read(pose, shade);
    }

    static void RunDrawnShadeTests()
    {
        CheckShaderConstants();
        CheckMiddleOfSoftEdges();
        CheckSharedCells();
        CheckMovingPawn();
        CheckLightInTheAir();
        CheckFullLanes();

        var random = new Random(2311);
        BeamShadowGeometry.CoverCell Cover(int x, int z, int id, float transmission, float height, float lamp)
            => new BeamShadowGeometry.CoverCell(x, z, id, transmission, BeamShadowGeometry.ShadowScale(lamp, height));
        int points = 0, away = 0, dark = 0, wrong = 0;
        for (int scene = 0; scene < 3000; scene++)
        {
            float lamp = scene % 2 == 0 ? 2f : 6f;
            // The first scene has two shadow ends that cross. A mesh of strips drew a wrong sliver there.
            var pose = scene == 0 ? new BeamPose(0, 0, 61.95f, 60f, 6f)
                : new BeamPose(0, 0, 360f * (float)random.NextDouble(), 60f, 2f + 4f * (float)random.NextDouble(), lamp);
            var cells = new BeamShadowGeometry.CoverCell[scene == 0 ? 2 : 4];
            if (scene == 0) { cells[0] = Cover(10, 5, 1, 0.65f, 1f, 2f); cells[1] = Cover(15, 8, 2, 0.5f, 0.5f, 2f); }
            else for (int i = 0; i < cells.Length; i++)
            {
                BeamShadowGeometry.CoverCell cell;
                do
                {
                    float at = 6f + 24f * (float)random.NextDouble(), side = 2f * (float)random.NextDouble() - 1f;
                    cell = Cover((int)Math.Round(at * pose.ForwardX + side * pose.RightX), (int)Math.Round(at * pose.ForwardZ + side * pose.RightZ),
                        i + 1, 0.3f + 0.4f * (float)random.NextDouble(), 0.3f + (float)random.NextDouble(), lamp);
                } while (Array.Exists(cells, other => other.ThingId != 0 && other.X == cell.X && other.Z == cell.Z));
                cells[i] = cell;
            }
            BeamShadeReader drawn = Draw(pose, cells);
            float nearest = float.PositiveInfinity;
            foreach (var cell in cells)
                nearest = Math.Min(nearest, cell.X * pose.ForwardX + cell.Z * pose.ForwardZ - BeamPose.LensForward - 0.75f);
            for (int n = 0; n < 60; n++)
            {
                float lane = 1.96f * (float)random.NextDouble() - 0.98f, depth = 5f + (pose.ReachDepth - 5f) * (float)random.NextDouble();
                float darkest = 1f, brightest = 1f;
                foreach (var cell in cells) AddRange(pose, cell, lane, depth, nearest, ref darkest, ref brightest);
                float light = drawn.Transmission(lane, depth, out float air);
                points++;
                if (darkest == brightest) { away++; if (darkest < 1f) dark++; }
                if (light < darkest - 0.002f || light > brightest + 0.002f || Math.Abs(air - light) > 0.0001f) wrong++;
            }
        }
        Console.WriteLine($"Drawn shadows: {points} points, {away} away from edges, {dark} of them shaded, {wrong} outside the rule.");
        Check(points > 100000 && away > points / 2 && dark > 3000 && wrong == 0, "drawn shadows match the sampled light except where the rule allows");
    }

    // The darkest and brightest that one thing's shadow may be drawn at a point.
    static void AddRange(BeamPose pose, BeamShadowGeometry.CoverCell cell, float lane, float depth, float nearest, ref float darkest, ref float brightest)
    {
        float halfWidth = BeamPose.LensHalfWidth + depth * pose.Spread;
        float soft = Math.Min(BeamShadeReader.SoftMax, BeamShadeReader.SoftBase + BeamShadeReader.SoftGrowth * Math.Max(0f, depth - nearest));
        // The shadow is stored on evenly spaced lanes.
        float reach = soft / halfWidth + 2f / (BeamShade.Lanes - 1);
        bool canBeDark = false, canBeLit = false;
        for (int i = -20; i <= 20; i++)
        {
            float beside = Math.Max(-1f, Math.Min(1f, lane + reach * i / 20f));
            pose.GetLaneRay(beside, out float sx, out float sz, out float rx, out float rz);
            float ax = (cell.X - 0.5f - sx) / rx, bx = (cell.X + 0.5f - sx) / rx, az = (cell.Z - 0.5f - sz) / rz, bz = (cell.Z + 0.5f - sz) / rz;
            float enter = Math.Max(Math.Min(ax, bx), Math.Min(az, bz)), exit = Math.Min(Math.Max(ax, bx), Math.Max(az, bz));
            // A lane that only grazes a corner may count either way.
            if (exit <= enter + 0.001f) canBeLit = true;
            if (exit <= enter) continue;
            float end = BeamShadowGeometry.ShadowEnd(exit, cell.ShadowScale), fade = BeamShadeReader.EndFade(enter, end);
            float aside = 2f * Math.Abs((cell.X - sx) * rz - (cell.Z - sz) * rx) / (Math.Abs(rx) + Math.Abs(rz));
            float corner = cell.ShadowScale * (aside > CornerFrom ? 0.75f : 0.05f);
            if (depth > enter && depth < end + fade) canBeDark = true;
            if (depth < exit + BeamShadeReader.StartRamp || depth > end - fade - corner) canBeLit = true;
        }
        if (canBeDark) darkest *= cell.Transmission;
        if (!canBeLit) brightest *= cell.Transmission;
    }

    // Both languages hold these numbers.
    static void CheckShaderConstants()
    {
        string folder = AppContext.BaseDirectory;
        while (folder != null && !File.Exists(Path.Combine(folder, "Shaders", "DS_BeamLight.glsl"))) folder = Path.GetDirectoryName(folder);
        Check(folder != null, "the shader source is next to the tests");
        if (folder == null) return;
        string source = File.ReadAllText(Path.Combine(folder, "Shaders", "DS_BeamLight.glsl")) +
            File.ReadAllText(Path.Combine(folder, "Shaders", "DS_Beam.frag.glsl"));
        void Same(string name, float expected)
        {
            Match match = Regex.Match(source, "const (?:int|float) " + name + " = ([0-9.]+)(?: / ([0-9.]+))?;");
            float value = match.Success ? float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : float.NaN;
            if (match.Groups[2].Success) value /= float.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            Check(value == expected, $"the shader's {name} is {expected}");
        }
        Same("Lanes", BeamShade.Lanes);
        Same("MaxSpans", BeamShade.MaxSpans);
        Same("LensForward", BeamPose.LensForward);
        Same("SoftBase", BeamShadeReader.SoftBase);
        Same("SoftGrowth", BeamShadeReader.SoftGrowth);
        Same("SoftMax", BeamShadeReader.SoftMax);
        Same("StartRamp", BeamShadeReader.StartRamp);
        Same("EndShare", BeamShadeReader.EndShare);
        Same("EndMin", BeamShadeReader.EndMin);
        Same("EndMax", BeamShadeReader.EndMax);
        Same("EdgeInner", BeamShadeReader.EdgeInner);
        Same("EdgeOuter", BeamPose.DrawnEdge);
        Same("FadeFrom", BeamPose.FadeFrom);
        Same("FadeTo", BeamPose.FadeTo);
        Same("AirAboveGround", BeamShade.AirOverDarkGround);
        Check(BeamShadeReader.EdgeOuter == BeamPose.DrawnEdge && BeamShadeReader.FadeFrom == BeamPose.FadeFrom &&
              BeamShadeReader.FadeTo == BeamPose.FadeTo, "the test reader uses the same edges");
        Check(BeamShade.Lanes == BeamShadeReader.Lanes && BeamShade.MaxSpans == BeamShadeReader.MaxSpans &&
              BeamPose.LensForward == BeamShadeReader.LensForward, "the test reader uses the same layout");
    }

    // For things standing still, half the shadow's darkness lies on the edge of the sampled shadow.
    static void CheckMiddleOfSoftEdges()
    {
        var random = new Random(77);
        int sides = 0;
        for (int n = 0; n < 400; n++)
        {
            var pose = new BeamPose(0, 0, 360f * (float)random.NextDouble(), 60f, 6f);
            int distance = random.Next(12, 28);
            var cell = new BeamShadowGeometry.CoverCell((int)Math.Round(distance * pose.ForwardX), (int)Math.Round(distance * pose.ForwardZ), 1, 0.5f, 2f);
            BeamShadeReader drawn = Draw(pose, cell);
            // The side edges of the sampled shadow run along the lanes through the outermost corners.
            float low = 1f, high = -1f;
            for (int dx = -1; dx <= 1; dx += 2)
            for (int dz = -1; dz <= 1; dz += 2)
            {
                float x = cell.X + 0.5f * dx, z = cell.Z + 0.5f * dz;
                float corner = (x * pose.RightX + z * pose.RightZ) /
                    (BeamPose.LensHalfWidth + (x * pose.ForwardX + z * pose.ForwardZ - BeamPose.LensForward) * pose.Spread);
                low = Math.Min(low, corner);
                high = Math.Max(high, corner);
            }
            float depth = 1.5f * distance, halfWidth = BeamPose.LensHalfWidth + depth * pose.Spread;
            for (int side = 0; side < 2; side++)
            {
                float edge = side == 0 ? low : high, outward = side == 0 ? -1f : 1f;
                if (Math.Abs(edge) > 0.8f) continue;
                float crossing = float.NaN;
                for (float offset = -0.4f; offset <= 0.4f && float.IsNaN(crossing); offset += 0.005f)
                    if (drawn.Transmission(edge + outward * offset / halfWidth, depth, out _) >= 0.75f) crossing = offset;
                // Half the spacing of the stored lanes, plus the step above.
                Check(Math.Abs(crossing) <= halfWidth / (BeamShade.Lanes - 1) + 0.012f,
                    $"heading {pose.Heading}: the middle of a side edge is {crossing} cells from the sampled edge");
                sides++;
            }
        }
        Check(sides > 400, "side edges were tested");

        foreach (float heading in new[] { 0f, 90f, 180f, 270f })
        foreach (float scale in new[] { 1.2f, 4f / 3f, 2f })
        {
            var pose = new BeamPose(0, 0, heading, 60f, 6f);
            var cell = new BeamShadowGeometry.CoverCell((int)Math.Round(20 * pose.ForwardX), (int)Math.Round(20 * pose.ForwardZ), 1, 0.5f, scale);
            float end = BeamShadowGeometry.ShadowEnd(20.5f - BeamPose.LensForward, scale);
            Check(Math.Abs(Draw(pose, cell).Transmission(0f, end, out _) - 0.75f) < 0.03f, $"heading {heading}, scale {scale}: the middle of the end lies on the sampled end");
        }

        var north = new BeamPose(0, 0, 0f, 60f, 6f);
        BeamShadeReader person = Draw(north, new BeamShadowGeometry.CoverCell(0, 20, 1, 0.65f, 2f));
        Check(person.Transmission(0f, 19.9f - BeamPose.LensForward, out _) == 1f &&
              Math.Abs(person.Transmission(0f, 20.25f - BeamPose.LensForward, out _) - 0.65f) < 0.01f,
            "a shadow starts below the middle of the thing that casts it");
    }

    static void CheckSharedCells()
    {
        var pose = new BeamPose(0, 0, 0f, 60f, 4f);
        var chunk = new BeamShadowGeometry.CoverCell(0, 12, 1, 0.5f, BeamShadowGeometry.ShadowScale(2f, 0.5f), true);
        var person = new BeamShadowGeometry.CoverCell(0, 12, 2, 0.65f, BeamShadowGeometry.ShadowScale(2f, 1f), true);
        var item = new BeamShadowGeometry.CoverCell(0, 12, 3, 0.9f, BeamShadowGeometry.ShadowScale(2f, 0.4f), true);
        foreach (BeamShadeReader drawn in new[] { Draw(pose, chunk, person, item), Draw(pose, item, person, chunk) })
            Check(Math.Abs(drawn.Transmission(0f, 14f, out _) - 0.5f) < 0.001f && Math.Abs(drawn.Transmission(0f, 20f, out _) - 0.65f) < 0.001f &&
                  drawn.Transmission(0f, 27f, out _) == 1f, "things in one cell do not add up when drawn");

        var wide = new[] { TallCover(0, 12, 4, 0.5f), TallCover(0, 13, 4, 0.5f) };
        BeamShadeReader once = Draw(pose, wide);
        Check(Math.Abs(once.Transmission(0f, 20f, out _) - 0.5f) < 0.001f && once.Transmission(0f, 12.5f - BeamPose.LensForward, out _) == 1f,
            "a thing over several cells is drawn with one shadow from its farthest cell");
    }

    // Walking past sideways must change the picture a little at a time.
    static void CheckMovingPawn()
    {
        var pose = new BeamPose(0, 0, 20f, 60f, 6f);
        float largest = 0f, previous = -1f, total = 0f;
        for (float step = -3f; step <= 3f; step += 0.01f)
        {
            var shade = new BeamShade();
            shade.AddCover(pose, 20f * pose.ForwardX + step * pose.RightX, 20f * pose.ForwardZ + step * pose.RightZ, 0.35f, 2f, 1, 0);
            float light = Read(pose, shade).Transmission(0.1f, 30f, out _);
            if (previous >= 0f) { largest = Math.Max(largest, Math.Abs(light - previous)); total += Math.Abs(light - previous); }
            previous = light;
        }
        // One stored lane is a fortieth of a cell here.
        Check(total > 0.65f && total < 0.75f && largest < 0.05f, $"a walking pawn's shadow moves smoothly ({total}, {largest})");
    }

    static void CheckLightInTheAir()
    {
        var pose = new BeamPose(0, 0, 0f, 40f, 4f);
        BeamShadeReader Tower(Func<int, BeamCell> cellAt)
        {
            var shade = new BeamShade();
            var runs = new List<DarkRun>();
            for (int lane = 0; lane < BeamShade.Lanes; lane++)
            {
                pose.GetLaneRay(BeamShade.LaneAt(lane), out float ox, out float oz, out float rx, out float rz);
                float scale = (float)Math.Sqrt(rx * rx + rz * rz);
                BeamGrid.TraceOver(0, 0, rx / scale, rz / scale, 45f, (x, z) => cellAt(z), 1.5f, BeamPose.LensForward * scale * 0.5f, ox, oz, runs);
                shade.AddRuns(lane, runs, scale);
            }
            return Read(pose, shade);
        }
        bool Is(BeamShadeReader drawn, float z, float ground, float air)
            => Math.Abs(drawn.Transmission(0f, z - BeamPose.LensForward, out float left) - ground) < 0.001f && Math.Abs(left - air) < 0.001f;
        const float faint = BeamShade.AirOverDarkGround;
        BeamShadeReader wall = Tower(z => z == 20 ? BeamCell.Wall : BeamCell.Open);
        Check(Is(wall, 19f, 1f, 1f) && Is(wall, 20f, 0f, faint) && Is(wall, 25f, 0f, faint) && Is(wall, 34f, 1f, 1f),
            "light passes in the air over a wall and its dark strip, and the ground there stays dark");
        BeamShadeReader room = Tower(z => z == 10 || z == 18 ? BeamCell.Wall : z > 10 && z < 18 ? BeamCell.Roofed : BeamCell.Open);
        Check(Is(room, 14f, 0f, 0f) && Is(room, 21f, 0f, faint), "no light is drawn over a roof past a wall");
        BeamShadeReader ends = Tower(z => z == 10 ? BeamCell.Wall : z > 13 && z < 19 ? BeamCell.Roofed : BeamCell.Open);
        Check(Is(ends, 12f, 0f, faint) && Is(ends, 16f, 0f, 0f) && Is(ends, 23f, 0f, faint) && Is(ends, 30f, 1f, 1f),
            "past a wall a roof shades the ground behind it, and light passes over that in the air");
        BeamShadeReader rock = Tower(z => z == 10 ? BeamCell.Wall : z == 13 ? BeamCell.Solid : BeamCell.Open);
        Check(Is(rock, 12f, 0f, faint) && Is(rock, 14f, 0f, 0f) && Is(rock, 30f, 0f, 0f), "no light is drawn past rock");
        BeamShadeReader open = Tower(z => z < 9 ? BeamCell.Roofed : BeamCell.Open);
        Check(Is(open, 5f, 1f, 1f), "a roof reached without crossing a wall is drawn lit");

        var turret = new BeamShade();
        for (int lane = 0; lane < BeamShade.Lanes; lane++) turret.AddEnd(lane, 10f);
        turret.AddCover(pose, 0f, 5f, 0.35f, 2f, 1, 1);
        BeamShadeReader stopped = Read(pose, turret);
        Check(Is(stopped, 8f, 0.65f, 0.65f) && Is(stopped, 12f, 0f, 0f), "nothing is drawn past the wall that stops a turret's beam");
    }

    // More shadows in one lane than there is room for must not bring back light that is stopped.
    static void CheckFullLanes()
    {
        var pose = new BeamPose(0, 0, 0f, 40f, 4f, 6f);
        foreach (int roofs in new[] { 12, 26 })
        {
            var shade = new BeamShade();
            var runs = new List<DarkRun>();
            for (int lane = 0; lane < BeamShade.Lanes; lane++)
            {
                pose.GetLaneRay(BeamShade.LaneAt(lane), out float ox, out float oz, out float rx, out float rz);
                float scale = (float)Math.Sqrt(rx * rx + rz * rz);
                BeamGrid.TraceOver(0, 0, rx / scale, rz / scale, pose.ReachDepth, (x, z) => z == 7 ? BeamCell.Wall :
                    z >= 10 && z < 10 + 2 * roofs && z % 2 == 0 ? BeamCell.Roofed : BeamCell.Open, 1.5f, BeamPose.LensForward * scale * 0.5f, ox, oz, runs);
                shade.AddRuns(lane, runs, scale);
            }
            shade.AddCover(pose, 0f, 30f, 0.5f, 1.5f, 1, 1);
            BeamShadeReader drawn = Read(pose, shade);
            bool dark = true, noAir = true;
            for (float z = 7f; z < 12f + 2 * roofs; z += 0.25f) dark &= drawn.Transmission(0f, z - BeamPose.LensForward, out _) < 0.001f;
            // A span shared by many roofs has a softer end, which can reach the last one.
            for (int z = 10; z < (roofs < BeamShade.MaxSpans ? 10 : 8) + 2 * roofs; z += 2)
            {
                drawn.Transmission(0f, z - BeamPose.LensForward, out float air);
                noAir &= air < 0.001f;
            }
            Check(dark && noAir, $"the ground stays dark past {roofs} separate roofs, and no light is drawn over them");
        }

        // Roofs that fill the list must leave room for shadows on the lit ground past them.
        foreach (float opacity in new[] { 1f, 0.5f })
        {
            var roofed = new BeamShade();
            var runs = new List<DarkRun> { new DarkRun(7f, 40f, false) };
            for (int i = 0; i < BeamShade.MaxSpans - 1; i++) runs.Add(new DarkRun(8f + i, 8.5f + i, true));
            for (int lane = 0; lane < BeamShade.Lanes; lane++) roofed.AddRuns(lane, runs, 1f);
            roofed.AddCover(pose, 0f, 45f, opacity, 1.2f, 1, 1);
            BeamShadeReader drawn = Read(pose, roofed);
            bool noAir = true;
            for (int i = 0; i < BeamShade.MaxSpans - 1; i++)
            {
                drawn.Transmission(0f, 8.25f + i, out float air);
                noAir &= air < 0.001f;
            }
            Check(Math.Abs(drawn.Transmission(0f, 50f, out _) - (1f - opacity)) < 0.001f && drawn.Transmission(0f, 42.5f, out _) > 0.99f &&
                  drawn.Transmission(0f, 30f, out _) < 0.001f && noAir, $"a shadow of {opacity} past many roofs is drawn");
        }

        // Low things in a row, whose shadows do not touch.
        var row = new List<BeamShadowGeometry.CoverCell>();
        for (int z = 8; z <= 65; z += 3) row.Add(new BeamShadowGeometry.CoverCell(0, z, z, 0.6f, 1.01f));
        BeamShadeReader many = Draw(pose, row.ToArray());
        bool shaded = true, lit = true;
        foreach (var cell in row)
        {
            shaded &= Math.Abs(many.Transmission(0f, cell.Z + 0.3f - BeamPose.LensForward, out _) - 0.6f) < 0.02f;
            lit &= many.Transmission(0f, cell.Z + 2f - BeamPose.LensForward, out _) > 0.99f;
        }
        Check(row.Count == 20 && shaded && lit, "every one of twenty separate shadows in a lane is drawn");

        var full = new BeamShade();
        for (int i = 0; i < BeamShade.MaxSpans; i++) full.AddCover(pose, 0f, 8f + i, 0.1f, 1.01f, i, 0);
        full.AddCover(pose, 0f, 40f, 0.5f, 1.3f, 99, 0);
        Check(Math.Abs(Read(pose, full).Transmission(0f, 45f, out _) - 0.5f) < 0.001f, "a full lane keeps the shadow that takes more light");
    }

    // Away from soft edges, the ground drawn behind walls and roofs is exactly the traced one.
    static void CompareDrawnRuns(BeamPose pose, Random random, Action<float, float> trace, List<DarkRun> runs, float scale,
        ref int compared, ref int dark, ref int mismatches)
    {
        var shade = new BeamShade();
        float RayScale(float lane)
        {
            pose.GetLaneRay(lane, out _, out _, out float rx, out float rz);
            return (float)Math.Sqrt(rx * rx + rz * rz);
        }
        for (int lane = 0; lane < BeamShade.Lanes; lane++)
        {
            trace(BeamShade.LaneAt(lane), pose.ReachDepth);
            shade.AddRuns(lane, runs, RayScale(BeamShade.LaneAt(lane)));
        }
        BeamShadeReader drawn = Read(pose, shade);
        for (int n = 0; n < 400; n++)
        {
            float lane = 1.96f * (float)random.NextDouble() - 0.98f, depth = pose.ReachDepth * (float)random.NextDouble();
            float halfWidth = BeamPose.LensHalfWidth + depth * pose.Spread;
            float soft = Math.Min(BeamShadeReader.SoftMax, BeamShadeReader.SoftBase + BeamShadeReader.SoftGrowth * depth);
            float reach = soft / halfWidth + 2f / (BeamShade.Lanes - 1);
            bool canBeDark = false, canBeLit = false;
            for (int i = -40; i <= 40 && !(canBeDark && canBeLit); i++)
            {
                float beside = Math.Max(-1f, Math.Min(1f, lane + reach * i / 40f));
                trace(beside, pose.ReachDepth);
                float rayScale = RayScale(beside);
                bool lit = true;
                foreach (DarkRun run in runs)
                {
                    if (run.Covered) continue;
                    float start = run.Start / rayScale, end = Math.Min(1000000f, run.End / rayScale), fade = BeamShadeReader.EndFade(start, end);
                    if (depth > start && depth < end + fade) canBeDark = true;
                    if (depth >= start + BeamShadeReader.StartRamp && depth <= end - fade) lit = false;
                }
                canBeLit |= lit;
            }
            if (canBeDark && canBeLit) continue;
            compared++;
            if (canBeDark) dark++;
            if (Math.Abs(drawn.Transmission(lane, depth, out _) - (canBeDark ? 0f : 1f)) > 0.002f) mismatches++;
        }
    }
}
