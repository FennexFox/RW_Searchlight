using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using CoverCell = DirectedSearchlights.BeamShadowGeometry.CoverCell;

namespace DirectedSearchlights
{
    // The occupied squares that shade the sampled light. The drawing uses the same ones, except that it takes pawns
    // from where they are drawn.
    internal sealed class BeamShadowField
    {
        private List<CoverCell> cells = new List<CoverCell>();
        private List<CoverCell> nextCells = new List<CoverCell>();
        private readonly BeamShadowGeometry geometry = new BeamShadowGeometry();
        private BeamPose pose;
        private long snapshotRevision;
        // Set while the cover of a new pose has not been collected to the end of the beam. Until then only
        // the cover that can shade the beam up to this depth is known.
        private Map pendingMap;
        private float collectedDepth;
        private int collectedRows;
        private readonly float lampHeight;

        internal BeamShadowField(float lampHeight) => this.lampHeight = lampHeight;

        // Collects cover that is still pending. Read it on the main thread only.
        internal IReadOnlyList<CoverCell> Cells
        {
            get
            {
                Collect(pose.ReachDepth);
                return cells;
            }
        }

        internal float Transmission(float lane, float depth, int? receiverThingId)
        {
            Collect(depth);
            return cells.Count == 0 ? 1f : geometry.Transmission(pose, cells, lane, depth, receiverThingId, snapshotRevision);
        }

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
            => thing is Pawn pawn ? PawnStature.Height(pawn) : thing.def.fillPercent;

        internal float ShadowScale(Thing thing) => BeamShadowGeometry.ShadowScale(lampHeight, Height(thing));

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
            collectedDepth = -1f;
            collectedRows = 0;
            unchecked { snapshotRevision++; }
        }

        // Most pawns are lit no farther than the aim point, so look past it only when something there asks.
        private void Collect(float depth)
        {
            if (pendingMap == null || depth <= collectedDepth) return;
            Map map = pendingMap;
            collectedDepth = depth <= pose.BodyLength ? Mathf.Min(pose.ReachDepth, pose.BodyLength + 1f) : pose.ReachDepth;
            if (collectedDepth >= pose.ReachDepth) pendingMap = null;
            Capture(map, collectedDepth, cells);
            unchecked { snapshotRevision++; }
        }

        /// <summary>Collects the cover now, and returns whether it differs from the previous collection.</summary>
        internal bool Refresh(Map map, BeamPose newPose)
        {
            // There is no complete collection to compare with.
            bool wasPending = pendingMap != null;
            pendingMap = null;
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.ShadowRefreshCalls);
            using OpticsProfiler.Scope refreshScope = OpticsProfiler.Measure(OpticsProfileStage.ShadowRefresh);
#endif
            pose = newPose;
            nextCells.Clear();
            collectedRows = 0;
            if (pose.IsValid) Capture(map, pose.ReachDepth, nextCells);
            bool changed = wasPending || nextCells.Count != cells.Count;
            for (int i = 0; !changed && i < cells.Count; i++)
                changed = !cells[i].Equals(nextCells[i]);
            List<CoverCell> previous = cells;
            cells = nextCells;
            nextCells = previous;
            unchecked { snapshotRevision++; }
            return changed;
        }

        // Adds everything that can shade the beam up to a depth. Rows collected before are not searched again.
        private void Capture(Map map, float depth, List<CoverCell> found)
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
            // Cover can touch the beam even when its own cell center lies outside.
            float extendedWidth = Mathf.Abs(BeamPose.LensHalfWidth + pose.ReachDepth * pose.Spread);
            int steps = pose.LastScanRow(depth, 1f);
            float halfSpan = (Mathf.Max(BeamPose.LensHalfWidth, extendedWidth) + 0.707107f) / pose.ScanMajorMagnitude;
            int firstRow = collectedRows;
            collectedRows = Math.Max(collectedRows, steps + 1);
            for (int i = firstRow; i <= steps; i++)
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
                    CaptureCell(x, z, contents, found);
                }
            }
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.CoverCellsCaptured, found.Count);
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
        private void CaptureCell(int x, int z, List<Thing> contents, List<CoverCell> found)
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
            found.Add(new CoverCell(x, z, caster.thingIDNumber, 1f - opacity, scale, shared, caster is Pawn));
            while (taller != null)
            {
                height = Height(taller);
                scale = BeamShadowGeometry.ShadowScale(lampHeight, height);
                found.Add(new CoverCell(x, z, taller.thingIDNumber, 1f - tallerOpacity, scale, true, taller is Pawn));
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
