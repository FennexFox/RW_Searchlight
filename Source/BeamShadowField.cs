using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using CoverCell = DirectedSearchlights.BeamShadowGeometry.CoverCell;

namespace DirectedSearchlights
{
    // The same occupied squares feed the visual strips and the cell-center sampler.
    internal sealed class BeamShadowField
    {
        private List<CoverCell> cells = new List<CoverCell>();
        private List<CoverCell> nextCells = new List<CoverCell>();
        private readonly BeamShadowGeometry geometry = new BeamShadowGeometry();
        private BeamPose pose;
        private long snapshotRevision;
        // Set while the cover of a new pose has not been collected yet.
        private Map pendingMap;
        private readonly float lampHeight;

        internal BeamShadowField(float lampHeight) => this.lampHeight = lampHeight;

        // Collects cover that is still pending. Read it on the main thread only.
        internal IReadOnlyList<CoverCell> Cells
        {
            get
            {
                if (pendingMap != null) CapturePending();
                return cells;
            }
        }

        internal bool HasCover => Cells.Count != 0;

        internal float Transmission(float lane, float depth, int? receiverThingId)
            => geometry.Transmission(pose, Cells, lane, depth, receiverThingId, snapshotRevision);

        internal List<BeamShadowGeometry.Hit> VisualHits(float leftLane, float rightLane)
            => geometry.VisualHits(pose, Cells, leftLane, rightLane, snapshotRevision);

        internal static float Opacity(Thing thing)
        {
            ThingDef def = thing.def;
            if (thing is Pawn pawn)
            {
                float explicitCover = def.BaseBlockChance();
                return BeamShadowGeometry.PawnOpacity(explicitCover, pawn.BodySize);
            }

            switch (def.category)
            {
                case ThingCategory.Building:
                case ThingCategory.Plant:
                case ThingCategory.Item:
                    if (def.fillPercent <= 0f) return 0f;
                    return Mathf.Clamp01(thing.BaseBlockChance());
                default:
                    return 0f;
            }
        }

        // Partial cover is as tall as its fill percent, the convention Combat Extended uses for buildings.
        internal static float Height(Thing thing)
            => thing is Pawn pawn ? BeamShadowGeometry.PawnHeight(pawn.BodySize) : thing.def.fillPercent;

        internal bool CouldAffect(IntVec3 cell)
            => CouldAffect(cell.x - pose.OriginX, cell.z - pose.OriginZ);

        /// <summary>
        /// Moves to a pose whose cover differs anyway. The cover is collected when something asks for it,
        /// so a turning lamp that reaches no pawn and is not drawn never searches for any.
        /// </summary>
        internal void MoveTo(Map map, BeamPose newPose)
        {
            pose = newPose;
            cells.Clear();
            pendingMap = pose.IsValid ? map : null;
            unchecked { snapshotRevision++; }
        }

        private void CapturePending()
        {
            Map map = pendingMap;
            pendingMap = null;
            nextCells.Clear();
            Capture(map);
            List<CoverCell> previous = cells;
            cells = nextCells;
            nextCells = previous;
            unchecked { snapshotRevision++; }
        }

        /// <summary>Collects the cover now, and returns whether it differs from the previous collection.</summary>
        internal bool Refresh(Map map, BeamPose newPose)
        {
            // Nothing was collected to compare with.
            bool wasPending = pendingMap != null;
            pendingMap = null;
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.ShadowRefreshCalls);
            using OpticsProfiler.Scope refreshScope = OpticsProfiler.Measure(OpticsProfileStage.ShadowRefresh);
#endif
            pose = newPose;
            nextCells.Clear();
            if (pose.IsValid) Capture(map);
            bool changed = wasPending || nextCells.Count != cells.Count;
            for (int i = 0; !changed && i < cells.Count; i++)
                changed = !cells[i].Equals(nextCells[i]);
            List<CoverCell> previous = cells;
            cells = nextCells;
            nextCells = previous;
            unchecked { snapshotRevision++; }
            return changed;
        }

        private void Capture(Map map)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.ShadowCaptureCalls);
            using OpticsProfiler.Scope captureScope = OpticsProfiler.Measure(OpticsProfileStage.ShadowCapture);
#endif
            ThingGrid thingGrid = map.thingGrid;
            int sizeX = map.Size.x, sizeZ = map.Size.z;
            bool alongX = pose.ScanXMajor;
            int majorOrigin = alongX ? pose.OriginX : pose.OriginZ, minorOrigin = alongX ? pose.OriginZ : pose.OriginX;
            int majorSize = alongX ? sizeX : sizeZ, minorSize = alongX ? sizeZ : sizeX;
            int majorStep = alongX ? 1 : sizeX, minorStep = alongX ? sizeX : 1;
            // The cell-center scan ends at the focus. Cover can intersect the cap
            // and can touch the beam even when its own cell center lies outside.
            int steps = Mathf.CeilToInt(pose.Range + 2f * pose.CapDepth + 1f);
            float extendedWidth = Mathf.Abs(BeamPose.LensHalfWidth + (pose.BodyLength + pose.CapDepth) * pose.Spread);
            float halfSpan = (Mathf.Max(BeamPose.LensHalfWidth, extendedWidth) + 0.707107f) / pose.ScanMajorMagnitude;
            for (int i = 0; i <= steps; i++)
            {
                int major = i * pose.ScanMajorSign;
                float centerMinor = i * pose.ScanMinorComponent / pose.ScanMajorMagnitude;
                float rowSpan = Mathf.Min(halfSpan, pose.CoverRowHalfSpan(i));
                int minMinor = Mathf.CeilToInt(centerMinor - rowSpan);
                int maxMinor = Mathf.FloorToInt(centerMinor + rowSpan);
#if OPTICS_PROFILER
                OpticsProfiler.Add(OpticsProfileCounter.ShadowCellsScanned, Math.Max(0, maxMinor - minMinor + 1));
#endif
                // Keep the row on the map, then step through its cells by index.
                int majorCell = majorOrigin + major;
                if ((uint)majorCell >= (uint)majorSize) continue;
                minMinor = Math.Max(minMinor, -minorOrigin);
                maxMinor = Math.Min(maxMinor, minorSize - 1 - minorOrigin);
                int index = majorCell * majorStep + (minorOrigin + minMinor) * minorStep;
                for (int minor = minMinor; minor <= maxMinor; minor++, index += minorStep)
                {
                    List<Thing> contents = thingGrid.ThingsListAtFast(index);
                    if (contents == null || contents.Count == 0) continue;
#if OPTICS_PROFILER
                    OpticsProfiler.Add(OpticsProfileCounter.ShadowCellsWithThings);
#endif
                    // Most corridor cells are empty or hold only grass and filth. Avoid cone
                    // math and cover lookups until something here can cast a shadow.
                    if (!HoldsCover(contents)) continue;
                    int x = pose.ScanXMajor ? major : minor;
                    int z = pose.ScanXMajor ? minor : major;
                    IntVec3 cell = new IntVec3(pose.OriginX + x, 0, pose.OriginZ + z);
                    if (!CouldAffect(x, z) || !cell.CanBeSeenOverFast(map)) continue;
                    CaptureCell(x, z, contents);
                }
            }
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.CoverCellsCaptured, nextCells.Count);
#endif
        }

        // The game gives no cover for a thing without fill, except that pawns also shade by size.
        private static bool HoldsCover(List<Thing> contents)
        {
            for (int i = 0; i < contents.Count; i++)
            {
                ThingDef def = contents[i].def;
                if (def.fillPercent > 0f || def.category == ThingCategory.Pawn) return true;
            }
            return false;
        }

        // The strongest cover in a cell hides the others. A weaker thing counts only where it is
        // taller, because its shadow continues after the stronger one ends.
        private void CaptureCell(int x, int z, List<Thing> contents)
        {
            Thing caster = StrongestCover(contents, float.NegativeInfinity, out float opacity);
            if (caster == null) return;
            float height = Height(caster);
            float scale = BeamShadowGeometry.ShadowScale(lampHeight, height);
            Thing taller = null;
            float tallerOpacity = 0f;
            if (contents.Count > 1 && !float.IsPositiveInfinity(scale))
                taller = StrongestCover(contents, height, out tallerOpacity);
            bool shared = taller != null;
            nextCells.Add(new CoverCell(x, z, caster.thingIDNumber, 1f - opacity, scale, shared));
            while (taller != null)
            {
                height = Height(taller);
                scale = BeamShadowGeometry.ShadowScale(lampHeight, height);
                nextCells.Add(new CoverCell(x, z, taller.thingIDNumber, 1f - tallerOpacity, scale, true));
                taller = float.IsPositiveInfinity(scale) ? null : StrongestCover(contents, height, out tallerOpacity);
            }
        }

        private static Thing StrongestCover(List<Thing> contents, float aboveHeight, out float opacity)
        {
            opacity = 0f;
            Thing strongest = null;
            int thingId = int.MaxValue;
            for (int i = 0; i < contents.Count; i++)
            {
                Thing thing = contents[i];
                float cover = Opacity(thing);
                if (!BeamShadowGeometry.PreferCover(cover, thing.thingIDNumber, opacity, thingId) ||
                    (aboveHeight >= 0f && Height(thing) <= aboveHeight)) continue;
                opacity = cover;
                thingId = thing.thingIDNumber;
                strongest = thing;
            }
            return strongest;
        }

        private bool CouldAffect(int x, int z) => pose.CouldCoverAffect(x, z);
    }
}
