using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DirectedSearchlights
{
    /// <summary>
    /// What shades one drawn beam, as spans of depth on evenly spaced lanes. Walls found along the rays and
    /// pawns and cover from the list both end up here, and Shaders/DS_Beam.frag.glsl softens all of them alike.
    /// </summary>
    internal sealed class BeamShade
    {
        // The shader has the same two numbers.
        internal const int Lanes = 129;
        internal const int MaxSpans = 24;
        // Share of the light in the air that is still drawn where a tower's beam passes over dark ground.
        internal const float AirOverDarkGround = 0.5f;
        private const float Endless = 1000000f;
        private const float Tolerance = 0.0001f;
        private const int NoCell = int.MinValue;

        // One entry for the shader. An End of zero closes a lane's list.
        [StructLayout(LayoutKind.Sequential)]
        internal struct Span
        {
            internal float Start, End;
            // How much light the span takes from the ground and from the air above it.
            internal float Ground, Air;
        }

        private readonly Span[] spans = new Span[Lanes * MaxSpans];
        private readonly int[] counts = new int[Lanes];
        // The map cell and thing behind each span. Several things in one cell do not add up.
        private readonly int[] cells = new int[Lanes * MaxSpans];
        private readonly int[] things = new int[Lanes * MaxSpans];
        // The rays of the lanes, which are the same for everything that shades one pose.
        private readonly LaneRay[] rays = new LaneRay[Lanes];
        private BeamPose rayPose;
        private readonly Span[] group = new Span[MaxSpans];

        private struct LaneRay
        {
            internal float StartX, StartZ, RateX, RateZ;
            // One over the squared length of the rate, half a cell along its larger part, and two over the sum of its parts.
            internal float PerSquare, HalfCell, PerWidth;
        }

        internal Span[] Spans => spans;
        internal int Count(int lane) => counts[lane];

        internal static float LaneAt(int index) => 2f * index / (Lanes - 1) - 1f;

        internal void Clear() => Array.Clear(counts, 0, counts.Length);

        internal void CopyFrom(BeamShade other)
        {
            Array.Copy(other.counts, counts, counts.Length);
            for (int lane = 0; lane < Lanes; lane++)
            for (int i = lane * MaxSpans, stop = i + counts[lane]; i < stop; i++)
            {
                spans[i] = other.spans[i];
                cells[i] = other.cells[i];
                things[i] = other.things[i];
            }
        }

        /// <summary>The turret's beam ends here.</summary>
        internal void AddEnd(int lane, float depth)
            => Add(lane, new Span { Start = depth, End = Endless, Ground = 1f, Air = 1f }, NoCell, 0);

        /// <summary>Where a tower's light passes over dark ground. Lengths are along the ray.</summary>
        internal void AddRuns(int lane, List<DarkRun> runs, float rayScale)
        {
            // The dark ground first. There are few such runs, because each is longer than the one before.
            foreach (DarkRun run in runs)
                if (!run.Covered)
                    Add(lane, new Span
                    {
                        Start = run.Start / rayScale,
                        End = Math.Min(Endless, run.End / rayScale),
                        Ground = 1f,
                        Air = 1f - AirOverDarkGround
                    }, NoCell, 0);
            int covered = 0;
            foreach (DarkRun run in runs)
            {
                if (!run.Covered) continue;
                float end = Math.Min(Endless, run.End / rayScale);
                // When the list is full, roofs that follow each other share a span.
                if (counts[lane] == MaxSpans && covered > 0) spans[lane * MaxSpans + MaxSpans - 1].End = end;
                else Add(lane, new Span { Start = run.Start / rayScale, End = end, Air = 1f }, NoCell, 0);
                covered++;
            }
        }

        /// <summary>
        /// Adds the shadow of a one-cell square centered at a point relative to the lamp. The shadow has the width and
        /// length of the sampled light's. It starts below the middle of the thing instead of behind its cell, and its
        /// corners are rounded, except on a side where the next cell also holds cover.
        /// </summary>
        internal void AddCover(BeamPose pose, float x, float z, float opacity, float shadowScale, int cell, int thing,
            bool openLeft = true, bool openRight = true)
        {
            PrepareRays(pose);
            GetLanes(pose, x, z, out int first, out int last);
            for (int lane = first; lane <= last; lane++)
            {
                ref LaneRay ray = ref rays[lane];
                float rateX = ray.RateX, rateZ = ray.RateZ, dx = x - ray.StartX, dz = z - ray.StartZ;
                float enter = 0f, exit = float.PositiveInfinity;
                if (!Clip(dx, rateX, ref enter, ref exit) || !Clip(dz, rateZ, ref enter, ref exit) || exit <= enter + Tolerance)
                    continue;

                // Where the lane passes the middle of the thing, and how far to the side, from 0 to 1.
                float middle = (dx * rateX + dz * rateZ) * ray.PerSquare;
                float aside = (dz * rateX - dx * rateZ) * ray.PerWidth;
                float start = middle;
                if (aside > 0f ? openLeft : openRight)
                {
                    aside = Math.Min(1f, Math.Abs(aside));
                    float fourth = aside * aside * aside * aside;
                    exit = Math.Min(exit, middle + ray.HalfCell * (float)Math.Sqrt(Math.Sqrt(1f - fourth)));
                    start += 0.5f * (1f - (float)Math.Sqrt(1f - aside * aside));
                }
                // Rounding must not move a grazed corner out of the cell.
                exit = Math.Max(exit, enter);
                Add(lane, new Span
                {
                    Start = Math.Min(exit, Math.Max(start, enter)),
                    End = Math.Min(Endless, BeamShadowGeometry.ShadowEnd(exit, shadowScale)),
                    Ground = opacity,
                    Air = opacity
                }, cell, thing);
            }
        }

        /// <summary>
        /// In a cell with several things, the strongest counts until its shadow ends, then the next longer one.
        /// Their spans overlap, so give the stronger one only what it adds to the other.
        /// </summary>
        internal void ResolveSharedCells()
        {
            for (int lane = 0; lane < Lanes; lane++)
            for (int i = lane * MaxSpans, stop = i + counts[lane]; i < stop; i++)
            {
                if (cells[i] == NoCell) continue;
                int size = 0;
                for (int j = i; j < stop; j++)
                    if (cells[j] == cells[i]) group[size++] = spans[j];
                if (size == 1) continue;
                Resolve(size);
                int next = 0, cell = cells[i];
                for (int j = i; j < stop; j++)
                {
                    if (cells[j] != cell) continue;
                    spans[j] = group[next++];
                    cells[j] = NoCell;
                }
            }
        }

        private void Resolve(int size)
        {
            // Strongest first. A handful at most, so insertion is enough.
            for (int i = 1; i < size; i++)
            for (int j = i; j > 0 && group[j].Ground > group[j - 1].Ground; j--)
                (group[j], group[j - 1]) = (group[j - 1], group[j]);
            int kept = 0;
            for (int i = 1; i < size; i++)
            {
                if (group[i].End <= group[kept].End + Tolerance) { group[i].Ground = group[i].Air = 0f; continue; }
                float rest = 1f - group[i].Ground;
                group[kept].Ground = group[kept].Air = rest <= Tolerance ? 0f : 1f - (1f - group[kept].Ground) / rest;
                kept = i;
            }
        }

        /// <summary>Marks the end of every lane's list for the shader.</summary>
        internal void Close()
        {
            for (int lane = 0; lane < Lanes; lane++)
                if (counts[lane] < MaxSpans) spans[lane * MaxSpans + counts[lane]] = default;
        }

        private void PrepareRays(BeamPose pose)
        {
            if (rayPose.IsValid && rayPose.Heading == pose.Heading && rayPose.Range == pose.Range && rayPose.Diameter == pose.Diameter) return;
            rayPose = pose;
            for (int lane = 0; lane < Lanes; lane++)
            {
                ref LaneRay ray = ref rays[lane];
                pose.GetLaneRay(LaneAt(lane), out ray.StartX, out ray.StartZ, out ray.RateX, out ray.RateZ);
                float x = Math.Abs(ray.RateX), z = Math.Abs(ray.RateZ);
                ray.PerSquare = 1f / (x * x + z * z);
                ray.HalfCell = 0.5f / Math.Max(x, z);
                ray.PerWidth = 2f / (x + z);
            }
        }

        private static void GetLanes(BeamPose pose, float x, float z, out int first, out int last)
        {
            first = 0;
            last = Lanes - 1;
            // Lanes of a very short beam can cross.
            if (pose.Spread < 0f) return;
            float along = x * pose.ForwardX + z * pose.ForwardZ - BeamPose.LensForward;
            float across = x * pose.RightX + z * pose.RightZ;
            float extent = 0.5f * (Math.Abs(pose.ForwardX) + Math.Abs(pose.ForwardZ));
            float near = BeamPose.LensHalfWidth + Math.Max(0f, along - extent) * pose.Spread;
            float far = BeamPose.LensHalfWidth + Math.Max(0f, along + extent) * pose.Spread;
            float low = Math.Min((across - extent) / near, (across - extent) / far);
            float high = Math.Max((across + extent) / near, (across + extent) / far);
            first = (int)Math.Max(0f, Math.Min(Lanes, (float)Math.Floor((low + 1f) * 0.5f * (Lanes - 1))));
            last = (int)Math.Max(-1f, Math.Min(Lanes - 1, (float)Math.Ceiling((high + 1f) * 0.5f * (Lanes - 1))));
        }

        private static bool Clip(float distance, float rate, ref float enter, ref float exit)
        {
            if (Math.Abs(rate) < 0.00001f) return Math.Abs(distance) < 0.5f;
            float a = (distance - 0.5f) / rate, b = (distance + 0.5f) / rate;
            enter = Math.Max(enter, Math.Min(a, b));
            exit = Math.Min(exit, Math.Max(a, b));
            return true;
        }

        private void Add(int lane, Span span, int cell, int thing)
        {
            int first = lane * MaxSpans, slot = first + counts[lane];
            // A thing covering several cells shades once, from the farthest.
            if (thing != 0)
                for (int i = first; i < slot; i++)
                {
                    if (things[i] != thing) continue;
                    if (span.End > spans[i].End || (span.End == spans[i].End && span.Start > spans[i].Start)) spans[i] = span;
                    return;
                }
            if (counts[lane] == MaxSpans && !(span.Ground > 0f && JoinRoofs(first, out slot)))
            {
                // Leave out the shadow that takes the least light over its length. What stops the light always stays.
                int weakest = first;
                for (int i = first + 1; i < first + MaxSpans; i++)
                    if (Weight(spans[i]) < Weight(spans[weakest])) weakest = i;
                if (Weight(spans[weakest]) >= Weight(span)) return;
                slot = weakest;
            }
            else if (counts[lane] < MaxSpans) counts[lane]++;
            spans[slot] = span;
            cells[slot] = cell;
            things[slot] = thing;
        }

        // Makes room in a full list for a shadow on the ground. The two roofs closest to each other share a span,
        // which only takes the light in the air between them.
        private bool JoinRoofs(int first, out int freed)
        {
            freed = -1;
            int before = -1, joined = -1;
            float gap = float.PositiveInfinity;
            // Roofs are listed in the order the light meets them.
            for (int i = first; i < first + MaxSpans; i++)
            {
                if (spans[i].Ground > 0f || spans[i].Air < 1f) continue;
                if (before >= 0 && spans[i].Start - spans[before].End < gap)
                {
                    gap = spans[i].Start - spans[before].End;
                    joined = before;
                    freed = i;
                }
                before = i;
            }
            if (freed < 0) return false;
            spans[joined].End = spans[freed].End;
            return true;
        }

        private static float Weight(Span span)
        {
            float share = Math.Max(span.Ground, span.Air);
            return share >= 1f ? float.PositiveInfinity : share * (span.End - span.Start);
        }
    }
}
