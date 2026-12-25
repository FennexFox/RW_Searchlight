using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    // One lamp's beam optics: pose, blockers, shadows and light samples. Ticks publish
    // here, and BeamRenderer draws the latest complete snapshot.
    public sealed class BeamField
    {
        private const string CombatExtendedPackageId = "ceteam.combatextended";
        private Map map;
        private SearchlightMap searchlights;
        private IntVec3 origin;
        private float heading;
        private float range;
        private float diameter;
        private int lastRebuildTick = int.MinValue;
        private bool needsVisualClipping;
        private readonly List<IntVec3> relevantBlockers = new List<IntVec3>();
        private readonly List<IntVec3> previousRelevantBlockers = new List<IntVec3>();
        private readonly List<IntVec3> retainedRayEdifices = new List<IntVec3>();
        private Map retainedMap;
        private IntVec3 retainedFrom, retainedTo;
        private int retainedRevision;
        internal int RetainedRayTraceCount { get; private set; }
        private CellRect reachedBounds;
        private bool hasReachedBounds;
        private readonly Func<int, int, bool> currentMapTransparency;
        private readonly Func<int, int, bool> visualSnapshotTransparency;
        // For a lamp taller than a wall, how the light passes over the cells under the beam.
        private readonly float wallShadowScale;
        private readonly float lampHeight;
        private readonly Func<int, int, BeamCell> currentMapCell;
        // The end of the ray being sampled, relative to the lamp.
        private bool sampledPastWall;
        // The map's own grid, kept for those rays.
        private Building[] edifices;
        private int mapSizeX, mapSizeZ;
        private int publishedSurroundings;
        // Opaque cells in scan order, published every tick. Only a mesh build looks cells up, so the set is filled then.
        private List<int> visualOpaqueCells = new List<int>();
        private List<int> nextOpaqueCells = new List<int>();
        private readonly HashSet<int> visualOpaqueLookup = new HashSet<int>();
        // Whether light reaches a cell, and up to which height that was asked.
        private readonly Dictionary<int, (float Height, bool Reached)> sampledPawnCells = new Dictionary<int, (float, bool)>();
        private bool combatExtendedActive;
        private BeamPose pose;
        private Pawn trackedPawn;
        private IntVec3 trackedPawnCell = IntVec3.Invalid;
        private Vector2 trackedPawnOffset;
        private BeamPose sampledPose;
        private Map sampledMap;
        private bool hasSampleSnapshot;
        private bool hasPotentialBlockingLane;
        // How far along the beam the first cell that can block it lies.
        private float nearestBlocker;
        private readonly BeamShadowField shadows;
        private bool shadowsDirty;
        internal int ShadowInvalidationRebuildCount { get; private set; }

        internal int SampleRevision { get; private set; }
        // Changes whenever the drawn geometry has to be rebuilt.
        internal int VisualRevision { get; private set; }
        internal BeamPose Pose => pose;
        internal BeamShadowField Shadows => shadows;
        internal bool NeedsVisualClipping => needsVisualClipping;
        internal bool HasReachedBounds => hasReachedBounds;
        internal bool LightsOverWalls => !float.IsPositiveInfinity(wallShadowScale);
        internal float WallShadowScale => wallShadowScale;
        // Opaque cells as of the last publish, so a draw never mixes in later map changes.
        // Only for a lamp that does not light over walls. Call PrepareSnapshot first.
        internal Func<int, int, bool> SnapshotTransparency => visualSnapshotTransparency;

        public BeamField(float lampHeight = Building_Searchlight.TurretLampHeight)
        {
            this.lampHeight = lampHeight;
            shadows = new BeamShadowField(lampHeight);
            wallShadowScale = BeamShadowGeometry.ShadowScale(lampHeight, BeamShadowGeometry.WallHeight);
            // Reused by every simulated cell ray; avoid a closure allocation per sample.
            currentMapTransparency = IsCurrentMapCellTransparent;
            visualSnapshotTransparency = IsVisualSnapshotCellTransparent;
            currentMapCell = CurrentMapCell;
        }

        public void Update(Map newMap, IntVec3 newOrigin, float newHeading, float newRange, float newDiameter)
            => Update(newMap, newOrigin, newHeading, newRange, newDiameter, null, default);

        internal void Update(Map newMap, IntVec3 newOrigin, float newHeading, float newRange, float newDiameter,
            Pawn pawnToTrack, Vector2 trackingOffset)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope updateScope = OpticsProfiler.Measure(OpticsProfileStage.Update);
#endif
            newHeading = Normalize(newHeading);
            newRange = Mathf.Max(0f, newRange);
            newDiameter = Mathf.Clamp(newDiameter, 2f, 6f);
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;

            IntVec3 nextTrackedCell = pawnToTrack?.Position ?? IntVec3.Invalid;
            Vector2 nextTrackingOffset = pawnToTrack == null ? default : trackingOffset;
            bool trackingChanged = !ReferenceEquals(trackedPawn, pawnToTrack) || trackedPawnCell != nextTrackedCell ||
                !trackedPawnOffset.Equals(nextTrackingOffset);
            trackedPawn = pawnToTrack;
            trackedPawnCell = nextTrackedCell;
            trackedPawnOffset = nextTrackingOffset;
            // Debouncing a tracked pose can leave its fractional focus outside
            // the retained beam, especially on a small outward step.
            bool sameAim = trackedPawn != null
                ? heading == newHeading && range == newRange
                : Mathf.Abs(Mathf.DeltaAngle(heading, newHeading)) < 0.01f && Mathf.Abs(range - newRange) < 0.01f;
            if (!shadowsDirty && map == newMap && origin == newOrigin
                && sameAim && Mathf.Abs(diameter - newDiameter) < 0.01f
                && (tick == lastRebuildTick || (tick + origin.x * 7 + origin.z) % 15 != 0))
            {
                if (trackingChanged) unchecked { SampleRevision++; }
                return;
            }

            if (map != newMap)
                combatExtendedActive = newMap != null &&
                    LoadedModManager.RunningModsListForReading.Any(mod =>
                        string.Equals(mod.PackageIdPlayerFacing, CombatExtendedPackageId, StringComparison.OrdinalIgnoreCase));
            if (map != newMap) searchlights = newMap?.GetComponent<SearchlightMap>();
            if (map != newMap)
            {
                edifices = newMap?.edificeGrid.InnerArray;
                mapSizeX = newMap?.Size.x ?? 0;
                mapSizeZ = newMap?.Size.z ?? 0;
            }
            map = newMap;
            origin = newOrigin;
            heading = newHeading;
            range = newRange;
            diameter = newDiameter;
            lastRebuildTick = tick;
            bool forceSampleRefresh = shadowsDirty || trackingChanged;
            if (shadowsDirty) ShadowInvalidationRebuildCount++;
            shadowsDirty = false;
            Rebuild(forceSampleRefresh);
        }

        internal bool InvalidateShadows(IntVec3 cell)
        {
            if (!shadows.CouldAffect(cell)) return false;
            shadowsDirty = true;
            return true;
        }

        public bool VisibleIn(CellRect view) => hasReachedBounds && reachedBounds.Overlaps(view);

        internal void SampleLight(Dictionary<int, byte> destination)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.SampleLightCalls);
            using OpticsProfiler.Scope sampleScope = OpticsProfiler.Measure(OpticsProfileStage.SampleLight);
#endif
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            destination.Clear();
            sampledPawnCells.Clear();
            if (!hasReachedBounds || map == null || !pose.IsValid) return;

            if (trackedPawn != null && trackedPawnCell.InBounds(map))
            {
#if OPTICS_PROFILER
                OpticsProfiler.Add(OpticsProfileCounter.ReceiverSampleTests);
#endif
                float height = BeamShadowField.Height(trackedPawn);
                if (TrySampleIntensity(trackedPawnOffset.x, trackedPawnOffset.y, height, out byte trackedIntensity,
                    trackedPawn.thingIDNumber))
                {
                    // Ground glow is indexed by the occupied cell even while the
                    // pawn's subcell position has crossed its center or boundary.
                    PublishSample(destination, map.cellIndices.CellToIndex(trackedPawnCell), trackedIntensity);
                    if (combatExtendedActive) SampleNeighbors(trackedPawnCell, height, destination);
                }
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.PawnCandidates, pawns.Count);
#endif
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (!pawn.Spawned || ReferenceEquals(pawn, trackedPawn)) continue;
                // Most pawns are nowhere near the beam. Their height matters only inside it.
                IntVec3 cell = pawn.Position;
                if (!pose.TryGetLane(cell.x - origin.x, cell.z - origin.z, out _, out _)) continue;
                float height = BeamShadowField.Height(pawn);
                if (SampleCellCenter(cell, height, destination) && combatExtendedActive)
                    SampleNeighbors(cell, height, destination);
            }
        }

        private void SampleNeighbors(IntVec3 center, float height, Dictionary<int, byte> destination)
        {
            // CE averages the light of the cells around its target. Ask how much would fall on the pawn there, not on
            // the ground, or a pawn whose body is lit above dark ground would count as standing in the dark.
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (dx != 0 || dz != 0)
                    SampleCellCenter(new IntVec3(center.x + dx, 0, center.z + dz), height, destination);
        }

        private bool SampleCellCenter(IntVec3 cell, float height, Dictionary<int, byte> destination)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.ReceiverSampleTests);
#endif
            if (!reachedBounds.Contains(cell) || !cell.InBounds(map)) return false;
            int index = map.cellIndices.CellToIndex(cell);
            if (sampledPawnCells.TryGetValue(index, out (float Height, bool Reached) sampled) && sampled.Height == height)
                return sampled.Reached;

            bool reached = TrySampleIntensity(cell.x - origin.x, cell.z - origin.z, height, out byte intensity);
            sampledPawnCells[index] = (height, reached);
            PublishSample(destination, index, intensity);
            return reached;
        }

        private static void PublishSample(Dictionary<int, byte> destination, int index, byte intensity)
        {
            if (intensity > 0 && (!destination.TryGetValue(index, out byte existing) || intensity > existing))
                destination[index] = intensity;
        }

        private bool TrySampleIntensity(float relativeX, float relativeZ, float height, out byte intensity, int? receiverThingId = null)
        {
            intensity = 0;
            if (!pose.TryGetLane(relativeX, relativeZ, out float lane, out float depth)) return false;
            // Settle what the light passes above before looking for walls and shadows.
            byte unshaded = BeamLightField.IntensityAt(pose, lane, depth, height);
            if (unshaded == 0) return false;
            if (!Reaches(relativeX, relativeZ, lane, depth)) return false;

            intensity = unshaded;
            float transmission = shadows.Transmission(lane, depth, receiverThingId);
            if (transmission < 1f) intensity = BeamShadowGeometry.ApplyTransmission(intensity, transmission);
            return true;
        }

        /// <summary>The share of the light that walls, roofs and shadows let through to a pawn at a point.</summary>
        internal float ShareReaching(float relativeX, float relativeZ, Pawn pawn)
            => pose.TryGetLane(relativeX, relativeZ, out float lane, out float depth) && Reaches(relativeX, relativeZ, lane, depth)
                ? shadows.Transmission(lane, depth, pawn.thingIDNumber) : 0f;

        // Whether walls, roofs and rock let the light through to a point.
        private bool Reaches(float relativeX, float relativeZ, float lane, float depth)
        {
            // A ray that ends in front of every blocker needs no tracing. One cell covers the extent of a blocker.
            if (hasPotentialBlockingLane && depth + BeamPose.LensForward + 1f >= nearestBlocker)
            {
                if (!pose.GetSampleRay(relativeX, relativeZ, lane, out float rayX, out float rayZ,
                    out float rayLength, out float offsetX, out float offsetZ)) return false;
                if (LightsOverWalls)
                {
                    float rayScale = depth > 0f ? rayLength / depth : 1f;
                    sampledPastWall = false;
                    if (!BeamGrid.TraceOver(origin.x, origin.z, rayX, rayZ, rayLength, currentMapCell, wallShadowScale,
                        WallShadowOffset(rayScale), offsetX, offsetZ)) return false;
                }
                else
                {
                    float reached = BeamGrid.Trace(origin.x, origin.z, rayX, rayZ, rayLength,
                        currentMapTransparency, out _, out _, offsetX, offsetZ);
                    if (reached < rayLength - 0.0001f) return false;
                }
            }
            return true;
        }

        // Shadow lengths count from the lamp's center, and rays start at the lens.
        internal float WallShadowOffset(float rayScale) => BeamPose.LensForward * rayScale * (wallShadowScale - 1f);

        /// <summary>
        /// Prepares the opaque cells of the last publish for tracing the drawn beam, for a lamp that lights over walls
        /// together with the roofs. Returns the depth past which nothing is in the way.
        /// </summary>
        internal float PrepareSnapshot(BeamCells cells)
        {
            float farthest = 0f;
            if (LightsOverWalls) farthest = CaptureRoofs(cells);
            else visualOpaqueLookup.Clear();
            foreach (int key in visualOpaqueCells)
            {
                // Cells that the light passes over are inverted, see ScanBlockers.
                int index = key < 0 ? ~key : key, x = index % mapSizeX, z = index / mapSizeX;
                if (LightsOverWalls) cells.Set(x, z, key < 0 ? BeamCell.Wall : BeamCell.Solid);
                else visualOpaqueLookup.Add(index);
                farthest = Math.Max(farthest, (x - origin.x) * pose.ForwardX + (z - origin.z) * pose.ForwardZ);
            }
            // The edge of the map ends the light too.
            bool insideMap = reachedBounds.minX >= 0 && reachedBounds.minZ >= 0 && reachedBounds.maxX < mapSizeX && reachedBounds.maxZ < mapSizeZ;
            // Past the center of the farthest cell, add its own extent.
            return insideMap ? Math.Min(pose.ReachDepth, farthest + 1f) : pose.ReachDepth;
        }

        // Copies the roofs over the cells that ScanBlockers searches, and returns how far they go.
        private float CaptureRoofs(BeamCells cells)
        {
            cells.Reset(reachedBounds.minX, reachedBounds.minZ, reachedBounds.Width, reachedBounds.Height);
            RoofGrid roofs = map.roofGrid;
            float farthest = 0f;
            int last = pose.LastScanRow(pose.ReachDepth, 1f);
            for (int row = -1; row <= last; row++)
            {
                int major = row * pose.ScanMajorSign;
                float center = row * pose.ScanMinorComponent / pose.ScanMajorMagnitude, span = pose.BlockerRowHalfSpan(row);
                for (int minor = Mathf.CeilToInt(center - span), end = Mathf.FloorToInt(center + span); minor <= end; minor++)
                {
                    int x = pose.ScanXMajor ? major : minor, z = pose.ScanXMajor ? minor : major;
                    int cellX = origin.x + x, cellZ = origin.z + z;
                    if ((uint)cellX >= (uint)mapSizeX || (uint)cellZ >= (uint)mapSizeZ) continue;
                    bool roofed = roofs.Roofed(cellZ * mapSizeX + cellX);
                    cells.Set(cellX, cellZ, roofed ? BeamCell.Roofed : BeamCell.Open);
                    if (roofed) farthest = Math.Max(farthest, x * pose.ForwardX + z * pose.ForwardZ);
                }
            }
            return farthest;
        }

        // Whether a lamp of this height can light the ground at a cell. A lamp taller than a wall
        // shines over it, so this differs from the low line of sight below.
        public static bool LightReaches(Map map, IntVec3 from, IntVec3 to, float lampHeight)
        {
            if (lampHeight <= BeamShadowGeometry.WallHeight) return Clear(map, from, to);
            if (map == null || !from.InBounds(map) || !to.InBounds(map)) return false;
            float dx = to.x - from.x;
            float dz = to.z - from.z;
            float length = Mathf.Sqrt(dx * dx + dz * dz);
            return length < 0.0001f || BeamGrid.TraceOver(from.x, from.z, dx / length, dz / length, length,
                (x, z) => CellAt(map, x, z), BeamShadowGeometry.ShadowScale(lampHeight, BeamShadowGeometry.WallHeight));
        }

        // Supercover traversal checks both touching cells at a grid corner. An open
        // door remains transparent because Verse's CanBeSeenOver owns that rule.
        public static bool Clear(Map map, IntVec3 from, IntVec3 to)
            => Clear(map, from, to, (x, z) => Transparent(map, x, z));

        internal bool ClearRetainedRay(Map map, IntVec3 from, IntVec3 to, int revision)
        {
            if (retainedMap == map && retainedFrom == from && retainedTo == to && retainedRevision == revision)
            {
                // Doors may change transparency between thing ticks without changing the edifice grid.
                foreach (IntVec3 cell in retainedRayEdifices)
                    if (!cell.CanBeSeenOverFast(map)) return false;
                return true;
            }
            return TraceRetainedRay(map, from, to, revision);
        }

        private bool TraceRetainedRay(Map map, IntVec3 from, IntVec3 to, int revision)
        {
            RetainedRayTraceCount++;
            retainedRayEdifices.Clear();
            bool clear = Clear(map, from, to, (x, z) =>
            {
                var cell = new IntVec3(x, 0, z);
                Building edifice = cell.GetEdifice(map);
                if (edifice == null) return true;
                retainedRayEdifices.Add(cell);
                return edifice.CanBeSeenOver();
            });
            retainedMap = clear ? map : null;
            retainedFrom = from;
            retainedTo = to;
            retainedRevision = revision;
            return clear;
        }

        private static bool Clear(Map map, IntVec3 from, IntVec3 to, Func<int, int, bool> transparent)
        {
            if (map == null || !from.InBounds(map) || !to.InBounds(map)) return false;
            float dx = to.x - from.x;
            float dz = to.z - from.z;
            float length = Mathf.Sqrt(dx * dx + dz * dz);
            if (length < 0.0001f) return true;
            return BeamGrid.Trace(from.x, from.z, dx / length, dz / length, length + 0.0001f,
                transparent, out _, out _) >= length - 0.0001f;
        }

        private void Rebuild(bool forceSampleRefresh)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.RebuildCalls);
            using OpticsProfiler.Scope rebuildScope = OpticsProfiler.Measure(OpticsProfileStage.Rebuild);
#endif
            hasReachedBounds = false;
            pose = default;
            relevantBlockers.Clear();
            nextOpaqueCells.Clear();
            hasPotentialBlockingLane = false;
            nearestBlocker = float.PositiveInfinity;
            needsVisualClipping = false;
            if (map == null || !origin.InBounds(map) || range <= 0f)
            {
                PublishOptics(forceSampleRefresh);
                return;
            }

            pose = new BeamPose(origin.x, origin.z, heading, range, diameter, lampHeight);
            if (pose.BodyLength <= 0f)
            {
                PublishOptics(forceSampleRefresh);
                return;
            }
            pose.GetVisualBounds(out float visualMinX, out float visualMinZ,
                out float visualMaxX, out float visualMaxZ);
            int minX = Mathf.FloorToInt(visualMinX) - 1;
            int maxX = Mathf.CeilToInt(visualMaxX) + 1;
            int minZ = Mathf.FloorToInt(visualMinZ) - 1;
            int maxZ = Mathf.CeilToInt(visualMaxZ) + 1;
            reachedBounds = CellRect.FromLimits(minX, minZ, maxX, maxZ);
            hasReachedBounds = true;

            // Edifice membership includes natural rock. Snapshot transparency
            // for deferred visual traces while the simulation keeps its live map callback.
            // Keep the supercover trace for beams touching blockers or the map edge.
            // A sub-cell focus narrower than the lens can send converging strips
            // across the axis beyond the focus, outside the ordinary sector.
            bool needsClipping = pose.Spread < 0f || minX < 0 || minZ < 0 || maxX >= map.Size.x || maxZ >= map.Size.z;
            if (ScanBlockers()) needsClipping = true;
            hasPotentialBlockingLane = relevantBlockers.Count > 0;
            needsVisualClipping = needsClipping;
            PublishOptics(forceSampleRefresh);
        }

        // Collects the opaque cells under and next to the beam, and returns whether any can clip it.
        private bool ScanBlockers()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope scanScope = OpticsProfiler.Measure(OpticsProfileStage.ObstacleScan);
#endif
            bool alongX = pose.ScanXMajor;
            int majorOrigin = alongX ? origin.x : origin.z, minorOrigin = alongX ? origin.z : origin.x;
            int majorSize = alongX ? mapSizeX : mapSizeZ, minorSize = alongX ? mapSizeZ : mapSizeX;
            int majorStep = alongX ? 1 : mapSizeX, minorStep = alongX ? mapSizeX : 1;
            int last = pose.LastScanRow(pose.ReachDepth, 1f);
            for (int row = -1; row <= last; row++)
            {
                int major = row * pose.ScanMajorSign, majorCell = majorOrigin + major;
                if ((uint)majorCell >= (uint)majorSize) continue;
                float center = row * pose.ScanMinorComponent / pose.ScanMajorMagnitude, span = pose.BlockerRowHalfSpan(row);
                int minor = Math.Max(Mathf.CeilToInt(center - span), -minorOrigin);
                int end = Math.Min(Mathf.FloorToInt(center + span), minorSize - 1 - minorOrigin);
                int index = majorCell * majorStep + (minorOrigin + minor) * minorStep;
#if OPTICS_PROFILER
                OpticsProfiler.Add(OpticsProfileCounter.ObstacleCellsScanned, Math.Max(0, end - minor + 1));
#endif
                for (; minor <= end; minor++, index += minorStep)
                {
                    Building edifice = edifices[index];
                    if (edifice == null || (major == 0 && minor == 0) || edifice.CanBeSeenOver()) continue;
                    // One list holds both kinds of opaque cell. Those the light passes over are inverted.
                    nextOpaqueCells.Add(!LightsOverWalls || edifice.def.mineable ? index : ~index);
                    int x = alongX ? major : minor, z = alongX ? minor : major;
                    if (!pose.IsPotentialBlockerCell(x, z)) continue;
                    relevantBlockers.Add(new IntVec3(origin.x + x, 0, origin.z + z));
                    nearestBlocker = Math.Min(nearestBlocker, x * pose.ForwardX + z * pose.ForwardZ);
                }
            }
            return relevantBlockers.Count > 0;
        }

        private void PublishOptics(bool forceSampleRefresh)
        {
            // A roof, or rock in place of a wall, changes how light passes without changing the blocker list.
            int surroundings = LightsOverWalls && relevantBlockers.Count > 0
                ? unchecked(searchlights.EdificeRevision + searchlights.RoofRevision) : 0;
            bool changed = !hasSampleSnapshot || !ReferenceEquals(sampledMap, map) || !SameSamplePose(sampledPose, pose);
            if (changed) shadows.MoveTo(map, pose);
            else changed = shadows.Refresh(map, pose);
            changed |= publishedSurroundings != surroundings || previousRelevantBlockers.Count != relevantBlockers.Count;
            if (!changed)
            {
                for (int i = 0; i < relevantBlockers.Count; i++)
                {
                    if (previousRelevantBlockers[i].Equals(relevantBlockers[i])) continue;
                    changed = true;
                    break;
                }
            }

            // Receiver movement can require a new contribution even when the
            // optical field itself is identical to the previous tick.
            if (changed || forceSampleRefresh) unchecked { SampleRevision++; }
            if (changed || (needsVisualClipping && !SameCells(visualOpaqueCells, nextOpaqueCells)))
                unchecked { VisualRevision++; }
            List<int> previousOpaqueCells = visualOpaqueCells;
            visualOpaqueCells = nextOpaqueCells;
            nextOpaqueCells = previousOpaqueCells;
            publishedSurroundings = surroundings;
            sampledMap = map;
            sampledPose = pose;
            previousRelevantBlockers.Clear();
            previousRelevantBlockers.AddRange(relevantBlockers);
            hasSampleSnapshot = true;
        }

        private static bool SameCells(List<int> left, List<int> right)
        {
            if (left.Count != right.Count) return false;
            for (int i = 0; i < left.Count; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        private static bool SameSamplePose(BeamPose left, BeamPose right)
        {
            if (left.IsValid != right.IsValid) return false;
            if (!left.IsValid) return true;
            return left.OriginX == right.OriginX && left.OriginZ == right.OriginZ &&
                left.Heading == right.Heading && left.Range == right.Range && left.Diameter == right.Diameter;
        }

        private static float Normalize(float angle)
        {
            angle %= 360f;
            return angle < 0f ? angle + 360f : angle;
        }

        private bool IsCurrentMapCellTransparent(int x, int z) => Transparent(map, x, z);

        private bool IsVisualSnapshotCellTransparent(int x, int z)
        {
            return (uint)x < (uint)mapSizeX && (uint)z < (uint)mapSizeZ && !visualOpaqueLookup.Contains(z * mapSizeX + x);
        }

        // The cell for one sampled ray. Roofs shade only past a wall, so until then a cell needs a single array read.
        private BeamCell CurrentMapCell(int x, int z)
        {
            if ((uint)x >= (uint)mapSizeX || (uint)z >= (uint)mapSizeZ) return BeamCell.Solid;
            int index = z * mapSizeX + x;
            Building edifice = edifices[index];
            if (edifice != null && !edifice.CanBeSeenOver())
            {
                sampledPastWall = true;
                return edifice.def.mineable ? BeamCell.Solid : BeamCell.Wall;
            }
            return sampledPastWall && map.roofGrid.Roofed(index) ? BeamCell.Roofed : BeamCell.Open;
        }

        private static BeamCell CellAt(Map map, int x, int z)
        {
            IntVec3 cell = new IntVec3(x, 0, z);
            if (!cell.InBounds(map)) return BeamCell.Solid;
            if (!cell.CanBeSeenOverFast(map)) return IsRock(map, cell) ? BeamCell.Solid : BeamCell.Wall;
            return cell.Roofed(map) ? BeamCell.Roofed : BeamCell.Open;
        }

        // The game marks rock, ore, smoothed rock and collapsed rock as mineable.
        private static bool IsRock(Map map, IntVec3 cell) => cell.GetEdifice(map)?.def.mineable ?? false;

        private static bool Transparent(Map map, int x, int z)
        {
            IntVec3 cell = new IntVec3(x, 0, z);
            return cell.InBounds(map) && cell.CanBeSeenOverFast(map);
        }
    }
}
