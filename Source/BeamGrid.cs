using System;
using System.Collections.Generic;

namespace DirectedSearchlights
{
    // Pure grid traversal shared by aiming, mesh clipping and isolated tests.
    internal static class BeamGrid
    {
        internal static float HalfAngle(float range, float diameter)
        {
            if (range <= 0f) return 0f;
            diameter = Math.Max(2f, Math.Min(6f, diameter));
            return Math.Min(12f, (float)(Math.Atan2(diameter * 0.5f, range) * 180.0 / Math.PI));
        }

        internal static float Trace(int originX, int originZ, float dx, float dz, float limit,
            Func<int, int, bool> transparent, out int lastX, out int lastZ, float offsetX = 0f, float offsetZ = 0f)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.RayTraceCalls);
            using OpticsProfiler.Scope traceScope = OpticsProfiler.Measure(OpticsProfileStage.BeamTrace);
#endif
            int x = originX, z = originZ;
            lastX = x;
            lastZ = z;
            int stepX = dx > 0f ? 1 : -1;
            int stepZ = dz > 0f ? 1 : -1;
            float nextX = Math.Abs(dx) < 0.000001f ? float.PositiveInfinity : (0.5f - stepX * offsetX) / Math.Abs(dx);
            float nextZ = Math.Abs(dz) < 0.000001f ? float.PositiveInfinity : (0.5f - stepZ * offsetZ) / Math.Abs(dz);
            float deltaX = Math.Abs(dx) < 0.000001f ? float.PositiveInfinity : 1f / Math.Abs(dx);
            float deltaZ = Math.Abs(dz) < 0.000001f ? float.PositiveInfinity : 1f / Math.Abs(dz);
            while (true)
            {
                float t = Math.Min(nextX, nextZ);
                if (t > limit) return limit;
#if OPTICS_PROFILER
                // A blocked corner can stop before its third test, so this is an upper bound.
                OpticsProfiler.AddUnshared(OpticsProfileCounter.RayCellTests, Math.Abs(nextX - nextZ) < 0.00001f ? 3 : 1);
#endif
                if (Math.Abs(nextX - nextZ) < 0.00001f)
                {
                    if (!transparent(x + stepX, z)) return t;
                    if (!transparent(x, z + stepZ)) return t;
                    if (!transparent(x + stepX, z + stepZ)) return t;
                    x += stepX; z += stepZ;
                    nextX += deltaX; nextZ += deltaZ;
                }
                else if (nextX < nextZ)
                {
                    x += stepX;
                    if (!transparent(x, z)) return t;
                    nextX += deltaX;
                }
                else
                {
                    z += stepZ;
                    if (!transparent(x, z)) return t;
                    nextZ += deltaZ;
                }
                lastX = x;
                lastZ = z;
            }
        }

        /// <summary>
        /// Follow the light of a lamp taller than a wall along the ground, and return whether it reaches the end of
        /// the ray. Behind a wall the ground is dark out to the wall's far side times the shadow scale. Past a wall
        /// a roof does the same, because it is as high as a wall. Runs, when given, receives every dark stretch of the ray.
        /// </summary>
        /// <param name="shadowOffset">Distance along the ray that the scaled end of a shadow gains because the ray starts
        /// at the lens, ahead of the lamp's center.</param>
        internal static bool TraceOver(int originX, int originZ, float dx, float dz, float limit,
            Func<int, int, BeamCell> cellAt, float shadowScale, float shadowOffset = 0f,
            float offsetX = 0f, float offsetZ = 0f, List<DarkRun> runs = null)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.RayTraceCalls);
            using OpticsProfiler.Scope traceScope = OpticsProfiler.Measure(OpticsProfileStage.BeamTrace);
#endif
            runs?.Clear();
            int x = originX, z = originZ;
            int stepX = dx > 0f ? 1 : -1;
            int stepZ = dz > 0f ? 1 : -1;
            float nextX = Math.Abs(dx) < 0.000001f ? float.PositiveInfinity : (0.5f - stepX * offsetX) / Math.Abs(dx);
            float nextZ = Math.Abs(dz) < 0.000001f ? float.PositiveInfinity : (0.5f - stepZ * offsetZ) / Math.Abs(dz);
            float deltaX = Math.Abs(dx) < 0.000001f ? float.PositiveInfinity : 1f / Math.Abs(dx);
            float deltaZ = Math.Abs(dz) < 0.000001f ? float.PositiveInfinity : 1f / Math.Abs(dz);
            bool lit = true, pastWall = false;
            // While it is dark, where that began and where the light resumes.
            float darkFrom = 0f, darkUntil = 0f;
            while (true)
            {
                float entry = Math.Min(nextX, nextZ);
                if (entry > limit)
                {
                    if (!lit) runs?.Add(new DarkRun(darkFrom, darkUntil, false));
                    return lit;
                }
                bool corner = Math.Abs(nextX - nextZ) < 0.00001f;
                bool acrossX = nextX < nextZ;
#if OPTICS_PROFILER
                // A blocked corner can stop before its third test, so this is an upper bound.
                OpticsProfiler.AddUnshared(OpticsProfileCounter.RayCellTests, corner ? 3 : 1);
#endif
                BeamCell cell;
                bool touchesWall = false;
                if (corner)
                {
                    // As in Trace, a ray through a corner also touches the cells on both sides.
                    BeamCell sideX = cellAt(x + stepX, z), sideZ = cellAt(x, z + stepZ);
                    cell = sideX == BeamCell.Solid || sideZ == BeamCell.Solid ? BeamCell.Solid : cellAt(x + stepX, z + stepZ);
                    touchesWall = sideX == BeamCell.Wall || sideZ == BeamCell.Wall;
                    x += stepX; z += stepZ;
                    nextX += deltaX; nextZ += deltaZ;
                }
                else if (acrossX)
                {
                    x += stepX;
                    nextX += deltaX;
                    cell = cellAt(x, z);
                }
                else
                {
                    z += stepZ;
                    nextZ += deltaZ;
                    cell = cellAt(x, z);
                }

                float exit = Math.Min(nextX, nextZ);
                pastWall |= touchesWall || cell == BeamCell.Wall;
                bool roofed = pastWall && cell == BeamCell.Roofed;
                if (lit && (touchesWall || roofed || cell >= BeamCell.Wall))
                {
                    lit = false;
                    darkFrom = darkUntil = entry;
                }
                if (cell == BeamCell.Solid)
                {
                    runs?.Add(new DarkRun(darkFrom, float.PositiveInfinity, false));
                    runs?.Add(new DarkRun(entry, float.PositiveInfinity, true));
                    return false;
                }
                if (touchesWall) darkUntil = Math.Max(darkUntil, entry * shadowScale + shadowOffset);
                if (cell == BeamCell.Wall || roofed) darkUntil = Math.Max(darkUntil, exit * shadowScale + shadowOffset);
                if (roofed && runs != null) AddCovered(runs, entry, exit);
                // Without runs to list, a shadow that covers the end settles the answer.
                if (runs == null && !lit && darkUntil > limit) return false;
                if (!lit && darkUntil < exit && darkUntil <= limit)
                {
                    lit = true;
                    runs?.Add(new DarkRun(darkFrom, darkUntil, false));
                }
            }
        }

        // A roof over several cells in a row is one run.
        private static void AddCovered(List<DarkRun> runs, float entry, float exit)
        {
            int last = runs.Count - 1;
            if (last >= 0 && runs[last].Covered && runs[last].End >= entry) runs[last] = new DarkRun(runs[last].Start, exit, true);
            else runs.Add(new DarkRun(entry, exit, true));
        }
    }
}
