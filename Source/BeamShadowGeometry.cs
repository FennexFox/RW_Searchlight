using System;
using System.Collections.Generic;

namespace DirectedSearchlights
{
    internal sealed class BeamShadowGeometry
    {
        private const float GeometryTolerance = 0.00001f;
        private const float SaturatedIntensity = 0.5f / 3.6f * 255f;
        private const float LanePrefilterTolerance = 0.002f;
        private const int DirectScanThreshold = 24;
        private const int LaneBinCount = 64;
        private readonly Dictionary<int, Hit> hitsByThing = new Dictionary<int, Hit>();
        private readonly List<Hit> orderedHits = new List<Hit>();
        private readonly bool recordCandidateStatistics;
        private int[] laneBinCounts;
        private int[] laneBinOffsets;
        private int[] laneBinWriteCursors;
        private float[] minimumLaneByCell = Array.Empty<float>();
        private float[] maximumLaneByCell = Array.Empty<float>();
        private int[] firstLaneBinByCell = Array.Empty<int>();
        private int[] lastLaneBinByCell = Array.Empty<int>();
        private int[] laneBinCells = Array.Empty<int>();
        private IReadOnlyList<CoverCell> indexedCells;
        private long indexedSnapshotRevision = long.MinValue;
        private BeamPose indexedPose;
        private bool hasLaneBinIndex;

        internal int LastCoverCellsExamined { get; private set; }
        internal int LastIntersectionTests { get; private set; }

        internal BeamShadowGeometry(bool recordCandidateStatistics = false)
        {
            this.recordCandidateStatistics = recordCandidateStatistics;
        }

        internal static float PawnOpacity(float explicitCover, float bodySize)
            => explicitCover > 0f ? Math.Min(1f, explicitCover) : Math.Min(0.9f, 0.35f * Math.Max(0f, bodySize));

        internal static bool PreferCover(float candidateOpacity, int candidateThingId, float opacity, int thingId)
            => candidateOpacity > opacity || (candidateOpacity > 0f && candidateOpacity == opacity && candidateThingId < thingId);

        internal static byte ApplyTransmission(byte intensity, float transmission)
            => transmission >= 1f ? intensity : (byte)Math.Floor(Math.Min(SaturatedIntensity, intensity) * transmission + 0.5f);

        internal float Transmission(BeamPose pose, IReadOnlyList<CoverCell> cells, float lane, float depth,
            int? receiverThingId = null, long snapshotRevision = long.MinValue)
        {
            CollectHits(pose, cells, lane, snapshotRevision);
            float transmission = 1f;
            foreach (Hit hit in hitsByThing.Values)
                if (depth > hit.Exit + GeometryTolerance && hit.Cell.ThingId != receiverThingId)
                    transmission *= hit.Cell.Transmission;
            return transmission;
        }

        internal static void AddCornerLanes(BeamPose pose, IReadOnlyList<CoverCell> cells, List<float> lanes)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                CoverCell cell = cells[i];
                for (int dx = -1; dx <= 1; dx += 2)
                for (int dz = -1; dz <= 1; dz += 2)
                {
                    float x = cell.X + 0.5f * dx;
                    float z = cell.Z + 0.5f * dz;
                    float depth = x * pose.ForwardX + z * pose.ForwardZ - BeamPose.LensForward;
                    if (depth < 0f) continue;
                    float halfWidth = BeamPose.LensHalfWidth + depth * pose.Spread;
                    if (Math.Abs(halfWidth) <= GeometryTolerance) continue;
                    float lane = (x * pose.RightX + z * pose.RightZ) / halfWidth;
                    if (Math.Abs(lane) < 1f) lanes.Add(lane);
                }
            }
        }

        internal List<Hit> VisualHits(BeamPose pose, IReadOnlyList<CoverCell> cells, float leftLane, float rightLane,
            long snapshotRevision = long.MinValue)
        {
            OpticsProfiler.Add(OpticsProfileCounter.VisualHitsCalls);
            using OpticsProfiler.Scope visualHitsScope = OpticsProfiler.Measure(OpticsProfileStage.VisualHits);
            CollectHits(pose, cells, 0.5f * (leftLane + rightLane), snapshotRevision);
            orderedHits.Clear();
            foreach (Hit hit in hitsByThing.Values) orderedHits.Add(hit);
            orderedHits.Sort(CompareHits);
            OpticsProfiler.Add(OpticsProfileCounter.VisualCoverHits, orderedHits.Count);
            return orderedHits;
        }

        internal static float BoundaryExit(BeamPose pose, CoverCell cell, float lane)
        {
            // A strip approaches the corner from the interior. Even though
            // tangent rays transmit fully, that limiting exit ends the strip.
            var ray = new LaneRay(pose, lane);
            return ray.GetExit(cell, false, out float exit) ? exit : 0f;
        }

        private void CollectHits(BeamPose pose, IReadOnlyList<CoverCell> cells, float lane, long snapshotRevision)
        {
            OpticsProfiler.Add(OpticsProfileCounter.CollectHitsCalls);
            using OpticsProfiler.Scope collectHitsScope = OpticsProfiler.Measure(OpticsProfileStage.CollectHits);
            hitsByThing.Clear();
            var ray = new LaneRay(pose, lane);
            bool profile = OpticsProfiler.Enabled;
            // Convergent poses and unversioned callers stay on the exact scan.
            bool indexed = pose.IsValid && cells.Count > DirectScanThreshold && snapshotRevision != long.MinValue &&
                lane >= -1.01f && lane <= 1.01f && pose.Spread >= 0f &&
                EnsureLaneBinIndex(pose, cells, snapshotRevision);
            long coverCellsExamined = 0, intersectionTests = 0, hits = 0;
            int exactTests = 0;
            if (indexed)
            {
                int bin = LaneBin(lane);
                int first = laneBinOffsets[bin];
                int end = laneBinOffsets[bin + 1];
                coverCellsExamined = end - first;
                for (int candidate = first; candidate < end; candidate++)
                {
                    int cellIndex = laneBinCells[candidate];
                    if (lane < minimumLaneByCell[cellIndex] || lane > maximumLaneByCell[cellIndex]) continue;
                    if (recordCandidateStatistics) exactTests++;
                    if (profile) intersectionTests++;
                    CoverCell cell = cells[cellIndex];
                    if (!ray.GetExit(cell, true, out float exit)) continue;
                    if (profile) hits++;
                    if (!hitsByThing.TryGetValue(cell.ThingId, out Hit hit) || exit > hit.Exit)
                        hitsByThing[cell.ThingId] = new Hit(cell, exit);
                }
            }
            else
            {
                coverCellsExamined = cells.Count;
                for (int i = 0; i < cells.Count; i++)
                {
                    CoverCell cell = cells[i];
                    if (recordCandidateStatistics) exactTests++;
                    if (profile) intersectionTests++;
                    if (!ray.GetExit(cell, true, out float exit)) continue;
                    if (profile) hits++;
                    if (!hitsByThing.TryGetValue(cell.ThingId, out Hit hit) || exit > hit.Exit)
                        hitsByThing[cell.ThingId] = new Hit(cell, exit);
                }
            }
            if (recordCandidateStatistics)
            {
                LastCoverCellsExamined = (int)coverCellsExamined;
                LastIntersectionTests = exactTests;
            }
            if (profile)
            {
                OpticsProfiler.Add(OpticsProfileCounter.ShadowCoverCandidates, coverCellsExamined);
                OpticsProfiler.Add(OpticsProfileCounter.ShadowIntersectionTests, intersectionTests);
                OpticsProfiler.Add(OpticsProfileCounter.ShadowHits, hits);
            }
        }

        private bool EnsureLaneBinIndex(BeamPose pose, IReadOnlyList<CoverCell> cells, long snapshotRevision)
        {
            // Refresh revisions distinguish the mutable/recycled cover lists; the pose
            // is part of the key because lane intervals depend on its projection.
            if (hasLaneBinIndex && ReferenceEquals(indexedCells, cells) &&
                indexedSnapshotRevision == snapshotRevision && SamePose(indexedPose, pose)) return true;

            EnsureLaneBinBuffers();
            EnsureCellCapacity(cells.Count);
            Array.Clear(laneBinCounts, 0, laneBinCounts.Length);
            int totalEntries = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                if (!TryGetCellLaneInterval(pose, cells[i], out float minimumLane, out float maximumLane))
                {
                    firstLaneBinByCell[i] = -1;
                    lastLaneBinByCell[i] = -1;
                    minimumLaneByCell[i] = float.PositiveInfinity;
                    maximumLaneByCell[i] = float.NegativeInfinity;
                    continue;
                }

                minimumLaneByCell[i] = minimumLane;
                maximumLaneByCell[i] = maximumLane;
                int firstBin = LaneBin(Math.Max(-1f, minimumLane - LanePrefilterTolerance));
                int lastBin = LaneBin(Math.Min(1f, maximumLane + LanePrefilterTolerance));
                firstLaneBinByCell[i] = firstBin;
                lastLaneBinByCell[i] = lastBin;
                for (int bin = firstBin; bin <= lastBin; bin++)
                {
                    laneBinCounts[bin]++;
                    totalEntries++;
                }
            }

            laneBinOffsets[0] = 0;
            for (int bin = 0; bin < LaneBinCount; bin++)
            {
                laneBinOffsets[bin + 1] = laneBinOffsets[bin] + laneBinCounts[bin];
                laneBinWriteCursors[bin] = laneBinOffsets[bin];
            }
            EnsureLaneBinCellCapacity(totalEntries);
            for (int i = 0; i < cells.Count; i++)
            {
                int firstBin = firstLaneBinByCell[i];
                int lastBin = lastLaneBinByCell[i];
                if (firstBin < 0) continue;
                for (int bin = firstBin; bin <= lastBin; bin++)
                    laneBinCells[laneBinWriteCursors[bin]++] = i;
            }

            indexedCells = cells;
            indexedSnapshotRevision = snapshotRevision;
            indexedPose = pose;
            hasLaneBinIndex = true;
            return true;
        }

        private void EnsureCellCapacity(int count)
        {
            if (minimumLaneByCell.Length >= count) return;
            int capacity = Math.Max(count, Math.Max(32, minimumLaneByCell.Length * 2));
            Array.Resize(ref minimumLaneByCell, capacity);
            Array.Resize(ref maximumLaneByCell, capacity);
            Array.Resize(ref firstLaneBinByCell, capacity);
            Array.Resize(ref lastLaneBinByCell, capacity);
        }

        private void EnsureLaneBinBuffers()
        {
            if (laneBinCounts != null) return;
            laneBinCounts = new int[LaneBinCount];
            laneBinOffsets = new int[LaneBinCount + 1];
            laneBinWriteCursors = new int[LaneBinCount];
        }

        private void EnsureLaneBinCellCapacity(int count)
        {
            if (laneBinCells.Length >= count) return;
            int capacity = Math.Max(count, Math.Max(128, laneBinCells.Length * 2));
            Array.Resize(ref laneBinCells, capacity);
        }

        private static bool TryGetCellLaneInterval(BeamPose pose, CoverCell cell,
            out float minimumLane, out float maximumLane)
        {
            minimumLane = maximumLane = 0f;
            float along = cell.X * pose.ForwardX + cell.Z * pose.ForwardZ;
            float lateral = cell.X * pose.RightX + cell.Z * pose.RightZ;
            float halfAlong = 0.5f * (Math.Abs(pose.ForwardX) + Math.Abs(pose.ForwardZ));
            float halfLateral = 0.5f * (Math.Abs(pose.RightX) + Math.Abs(pose.RightZ));
            float nearDepth = along - halfAlong - BeamPose.LensForward;
            float farDepth = along + halfAlong - BeamPose.LensForward;
            if (farDepth < -GeometryTolerance) return false;
            nearDepth = Math.Max(0f, nearDepth);
            farDepth = Math.Max(nearDepth, farDepth);

            float nearWidth = BeamPose.LensHalfWidth + nearDepth * pose.Spread;
            float farWidth = BeamPose.LensHalfWidth + farDepth * pose.Spread;
            if (nearWidth <= GeometryTolerance || farWidth <= GeometryTolerance ||
                float.IsNaN(nearWidth) || float.IsNaN(farWidth)) return false;

            float minimumLateral = lateral - halfLateral;
            float maximumLateral = lateral + halfLateral;
            float a = minimumLateral / nearWidth;
            float b = minimumLateral / farWidth;
            float c = maximumLateral / nearWidth;
            float d = maximumLateral / farWidth;
            minimumLane = Math.Min(Math.Min(a, b), Math.Min(c, d)) - LanePrefilterTolerance;
            maximumLane = Math.Max(Math.Max(a, b), Math.Max(c, d)) + LanePrefilterTolerance;
            return !float.IsNaN(minimumLane) && !float.IsNaN(maximumLane) &&
                maximumLane >= -1f - LanePrefilterTolerance && minimumLane <= 1f + LanePrefilterTolerance;
        }

        private static int LaneBin(float lane)
            => Math.Max(0, Math.Min(LaneBinCount - 1,
                (int)Math.Floor((lane + 1f) * 0.5f * LaneBinCount)));

        private static bool SamePose(BeamPose left, BeamPose right)
            => left.OriginX == right.OriginX && left.OriginZ == right.OriginZ &&
               left.Heading == right.Heading && left.Range == right.Range && left.Diameter == right.Diameter;

        private static int CompareHits(Hit left, Hit right) => left.Exit.CompareTo(right.Exit);

        internal readonly struct CoverCell
        {
            internal readonly int X;
            internal readonly int Z;
            internal readonly int ThingId;
            internal readonly float Transmission;

            internal CoverCell(int x, int z, int thingId, float transmission)
            {
                X = x;
                Z = z;
                ThingId = thingId;
                Transmission = transmission;
            }

            internal bool Equals(CoverCell other)
                => X == other.X && Z == other.Z && ThingId == other.ThingId && Transmission == other.Transmission;
        }

        internal readonly struct Hit
        {
            internal readonly CoverCell Cell;
            internal readonly float Exit;

            internal Hit(CoverCell cell, float exit)
            {
                Cell = cell;
                Exit = exit;
            }
        }

        private readonly struct LaneRay
        {
            private readonly float startX, startZ;
            private readonly float rateX, rateZ;

            internal float StartX => startX;
            internal float StartZ => startZ;
            internal float RateX => rateX;
            internal float RateZ => rateZ;

            internal LaneRay(BeamPose pose, float lane)
            {
                pose.GetLaneRay(lane, out startX, out startZ, out rateX, out rateZ);
            }

            internal bool GetExit(CoverCell cell, bool excludeTangencies, out float exit)
            {
                float entry = 0f;
                exit = float.PositiveInfinity;
                if (!IntersectAxis(startX, rateX, cell.X, excludeTangencies, ref entry, ref exit) ||
                    !IntersectAxis(startZ, rateZ, cell.Z, excludeTangencies, ref entry, ref exit))
                    return false;

                return excludeTangencies ? exit > entry + GeometryTolerance : exit >= entry - GeometryTolerance;
            }

            private static bool IntersectAxis(float start, float rate, int cell, bool excludeTangencies,
                ref float entry, ref float exit)
            {
                float min = cell - 0.5f - start;
                float max = cell + 0.5f - start;
                if (Math.Abs(rate) <= GeometryTolerance)
                    return excludeTangencies
                        ? min < -GeometryTolerance && max > GeometryTolerance
                        : min <= GeometryTolerance && max >= -GeometryTolerance;

                float a = min / rate;
                float b = max / rate;
                entry = Math.Max(entry, Math.Min(a, b));
                exit = Math.Min(exit, Math.Max(a, b));
                return true;
            }
        }
    }
}
