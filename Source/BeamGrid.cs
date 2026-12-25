using System;
using System.Collections.Generic;

namespace DirectedSearchlights
{
    // Pure grid traversal shared by aiming, mesh clipping and isolated tests.
    internal static class BeamGrid
    {
        internal const float FocusV = 0.75f;

        internal static float HalfAngle(float range, float diameter)
        {
            if (range <= 0f) return 0f;
            diameter = Math.Max(2f, Math.Min(6f, diameter));
            return Math.Min(12f, (float)(Math.Atan2(diameter * 0.5f, range) * 180.0 / Math.PI));
        }

        internal static float VisualRayLimit(float range, float capDepth, float u)
        {
            float lateral = u * 2f - 1f;
            return range + capDepth * (float)Math.Sqrt(Math.Max(0f, 1f - lateral * lateral));
        }

        // Keep the focus at one texture coordinate even when a wall shortens the ray.
        internal static float GradientV(float range, float visualLimit, float distance)
        {
            if (distance <= range) return FocusV * (distance / range);
            return FocusV + (1f - FocusV) * ((distance - range) / (visualLimit - range));
        }

        internal static float GradientAlpha(float u, float v, float aimDiameter)
        {
            float lateral = Math.Abs(u * 2f - 1f);
            float radial;
            if (v <= FocusV)
            {
                float distance = v / FocusV;
                radial = Math.Min(1f, 0.55f + distance * 2.25f) * (1f - 0.5f * distance);
            }
            else
            {
                float remaining = Math.Max(0f, (1f - v) / (1f - FocusV));
                radial = 0.5f * remaining * remaining * (3f - 2f * remaining);
            }
            // Use a softened inverse-area curve for the overlay. A six-cell
            // cross-section halves the alpha, preserving a visible center at
            // full spread. The rounded cap continues the aim point's fade.
            float diameter = aimDiameter * Math.Min(1f, v / FocusV);
            float spread = diameter / 6f;
            float alpha = radial * (1f - lateral * lateral) / (1f + spread * spread);
            return Math.Max(0f, Math.Min(1f, alpha));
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
                OpticsProfiler.Add(OpticsProfileCounter.RayCellTests, Math.Abs(nextX - nextZ) < 0.00001f ? 3 : 1);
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
        /// the ray. Behind a wall the ground is dark out to the wall's far side times the shadow scale, and roofed
        /// ground past a wall is dark throughout. Edges, when given, receives every change from lit to dark or back.
        /// </summary>
        /// <param name="shadowOffset">Distance along the ray that the scaled end of a shadow gains because the ray starts
        /// at the lens, ahead of the lamp's center.</param>
        internal static bool TraceOver(int originX, int originZ, float dx, float dz, float limit,
            Func<int, int, BeamCell> cellAt, float shadowScale, float shadowOffset = 0f,
            float offsetX = 0f, float offsetZ = 0f, List<LightEdge> edges = null)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.RayTraceCalls);
            using OpticsProfiler.Scope traceScope = OpticsProfiler.Measure(OpticsProfileStage.BeamTrace);
#endif
            edges?.Clear();
            int x = originX, z = originZ;
            int stepX = dx > 0f ? 1 : -1;
            int stepZ = dz > 0f ? 1 : -1;
            float nextX = Math.Abs(dx) < 0.000001f ? float.PositiveInfinity : (0.5f - stepX * offsetX) / Math.Abs(dx);
            float nextZ = Math.Abs(dz) < 0.000001f ? float.PositiveInfinity : (0.5f - stepZ * offsetZ) / Math.Abs(dz);
            float deltaX = Math.Abs(dx) < 0.000001f ? float.PositiveInfinity : 1f / Math.Abs(dx);
            float deltaZ = Math.Abs(dz) < 0.000001f ? float.PositiveInfinity : 1f / Math.Abs(dz);
            bool lit = true, pastWall = false;
            // While it is dark, where the light resumes and the face that sets it.
            float darkUntil = 0f, darkFace = 0f;
            bool darkFaceAcrossX = false, darkFromShadow = false;
            while (true)
            {
                float entry = Math.Min(nextX, nextZ);
                if (entry > limit) return lit;
                bool corner = Math.Abs(nextX - nextZ) < 0.00001f;
                bool acrossX = nextX < nextZ;
                float face = acrossX ? x - originX + 0.5f * stepX : z - originZ + 0.5f * stepZ;
#if OPTICS_PROFILER
                // A blocked corner can stop before its third test, so this is an upper bound.
                OpticsProfiler.Add(OpticsProfileCounter.RayCellTests, corner ? 3 : 1);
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
                bool exitAcrossX = nextX < nextZ;
                float exitFace = exitAcrossX ? x - originX + 0.5f * stepX : z - originZ + 0.5f * stepZ;
                pastWall |= touchesWall || cell == BeamCell.Wall;
                bool roofed = pastWall && cell == BeamCell.Roofed;
                if (lit && (touchesWall || roofed || cell >= BeamCell.Wall))
                {
                    lit = false;
                    darkUntil = entry;
                    edges?.Add(new LightEdge(entry, false, acrossX, face, false));
                }
                if (cell == BeamCell.Solid) return false;
                if (touchesWall && entry * shadowScale + shadowOffset > darkUntil)
                {
                    darkUntil = entry * shadowScale + shadowOffset;
                    darkFaceAcrossX = acrossX;
                    darkFace = face;
                    darkFromShadow = true;
                }
                if (cell == BeamCell.Wall && exit * shadowScale + shadowOffset > darkUntil)
                {
                    darkUntil = exit * shadowScale + shadowOffset;
                    darkFaceAcrossX = exitAcrossX;
                    darkFace = exitFace;
                    darkFromShadow = true;
                }
                else if (roofed && exit > darkUntil)
                {
                    darkUntil = exit;
                    darkFaceAcrossX = exitAcrossX;
                    darkFace = exitFace;
                    darkFromShadow = false;
                }
                // Without edges to list, a shadow that covers the end settles the answer.
                if (edges == null && !lit && darkUntil > limit) return false;
                if (!lit && darkUntil < exit && darkUntil <= limit)
                {
                    lit = true;
                    edges?.Add(new LightEdge(darkUntil, true, darkFaceAcrossX, darkFace, darkFromShadow));
                }
            }
        }
    }
}
