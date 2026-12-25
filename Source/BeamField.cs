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
        private CellRect obstacleBounds;
        private int cachedEdificeRevision;
        private readonly List<IntVec3> obstacles = new List<IntVec3>();
        private readonly List<IntVec3> relevantBlockers = new List<IntVec3>();
        private readonly List<IntVec3> previousRelevantBlockers = new List<IntVec3>();
        private readonly List<IntVec3> retainedRayEdifices = new List<IntVec3>();
        private Map retainedMap;
        private IntVec3 retainedFrom, retainedTo;
        private int retainedRevision;
        private bool hasObstacleCache;
        internal int ObstacleScanCount { get; private set; }
        internal int RetainedRayTraceCount { get; private set; }
        private CellRect reachedBounds;
        private bool hasReachedBounds;
        private readonly Func<int, int, bool> currentMapTransparency;
        private readonly Func<int, int, bool> visualSnapshotTransparency;
        // For a lamp taller than a wall, how the light passes over the cells under the beam.
        private readonly float wallShadowScale;
        private readonly Func<int, int, BeamCell> currentMapCell;
        // The end of the ray being sampled, relative to the lamp.
        private float sampledX, sampledZ;
        // The map's own grid, kept for those rays.
        private Building[] edifices;
        private int mapSizeX, mapSizeZ;
        private readonly Func<int, int, BeamCell> visualSnapshotCell;
        private int publishedSurroundings;
        // Opaque cells in scan order, published every tick. Only a mesh build looks cells up, so the set is filled then.
        private List<int> visualOpaqueCells = new List<int>();
        private List<int> nextOpaqueCells = new List<int>();
        private readonly HashSet<int> visualOpaqueLookup = new HashSet<int>();
        private readonly Dictionary<int, bool> sampledPawnCells = new Dictionary<int, bool>();
        private bool combatExtendedActive;
        private BeamPose pose;
        private Pawn trackedPawn;
        private IntVec3 trackedPawnCell = IntVec3.Invalid;
        private Vector2 trackedPawnOffset;
        private BeamPose sampledPose;
        private Map sampledMap;
        private bool hasSampleSnapshot;
        private bool hasPotentialBlockingLane;
        private readonly BeamShadowField shadows;
        private bool shadowsDirty;
        internal int ShadowInvalidationRebuildCount { get; private set; }

        internal int SampleRevision { get; private set; }
        // Changes whenever the drawn geometry has to be rebuilt.
        internal int VisualRevision { get; private set; }
        internal BeamPose Pose => pose;
        internal BeamShadowField Shadows => shadows;
        internal IReadOnlyList<IntVec3> Blockers => relevantBlockers;
        internal bool NeedsVisualClipping => needsVisualClipping;
        internal bool HasReachedBounds => hasReachedBounds;
        internal bool LightsOverWalls => !float.IsPositiveInfinity(wallShadowScale);
        internal float WallShadowScale => wallShadowScale;
        // Opaque cells as of the last publish, so a draw never mixes in later map changes.
        // Call PrepareSnapshot first.
        internal Func<int, int, bool> SnapshotTransparency => visualSnapshotTransparency;

        public BeamField(float lampHeight = Building_Searchlight.TurretLampHeight)
        {
            shadows = new BeamShadowField(lampHeight);
            wallShadowScale = BeamShadowGeometry.ShadowScale(lampHeight, BeamShadowGeometry.WallHeight);
            // Reused by every simulated cell ray; avoid a closure allocation per sample.
            currentMapTransparency = IsCurrentMapCellTransparent;
            visualSnapshotTransparency = IsVisualSnapshotCellTransparent;
            currentMapCell = CurrentMapCell;
            visualSnapshotCell = VisualSnapshotCell;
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
            if (map != newMap || origin != newOrigin || newRange <= 0f) hasObstacleCache = false;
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
                if (TrySampleIntensity(trackedPawnOffset.x, trackedPawnOffset.y, out byte trackedIntensity,
                    trackedPawn.thingIDNumber))
                {
                    // Ground glow is indexed by the occupied cell even while the
                    // pawn's subcell position has crossed its center or boundary.
                    PublishSample(destination, map.cellIndices.CellToIndex(trackedPawnCell), trackedIntensity);
                    if (combatExtendedActive) SampleNeighbors(trackedPawnCell, destination);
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
                if (SampleCellCenter(pawn.Position, destination) && combatExtendedActive)
                    SampleNeighbors(pawn.Position, destination);
            }
        }

        private void SampleNeighbors(IntVec3 center, Dictionary<int, byte> destination)
        {
            // CE reads surrounding cell centers with independent coverage rays.
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (dx != 0 || dz != 0)
                    SampleCellCenter(new IntVec3(center.x + dx, 0, center.z + dz), destination);
        }

        private bool SampleCellCenter(IntVec3 cell, Dictionary<int, byte> destination)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.ReceiverSampleTests);
#endif
            if (!reachedBounds.Contains(cell) || !cell.InBounds(map)) return false;
            int index = map.cellIndices.CellToIndex(cell);
            if (sampledPawnCells.TryGetValue(index, out bool reached)) return reached;

            reached = TrySampleIntensity(cell.x - origin.x, cell.z - origin.z, out byte intensity);
            sampledPawnCells.Add(index, reached);
            PublishSample(destination, index, intensity);
            return reached;
        }

        private static void PublishSample(Dictionary<int, byte> destination, int index, byte intensity)
        {
            if (intensity > 0 && (!destination.TryGetValue(index, out byte existing) || intensity > existing))
                destination[index] = intensity;
        }

        private bool TrySampleIntensity(float relativeX, float relativeZ, out byte intensity, int? receiverThingId = null)
        {
            intensity = 0;
            if (!pose.TryGetLane(relativeX, relativeZ, out float lane, out float depth)) return false;
            if (hasPotentialBlockingLane)
            {
                if (!pose.GetSampleRay(relativeX, relativeZ, lane, out float rayX, out float rayZ,
                    out float rayLength, out float offsetX, out float offsetZ)) return false;
                if (LightsOverWalls)
                {
                    float rayScale = depth > 0f ? rayLength / depth : 1f;
                    sampledX = relativeX;
                    sampledZ = relativeZ;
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

            intensity = BeamLightField.IntensityAt(pose, lane, depth);
            if (shadows.HasCover)
            {
                float transmission = shadows.Transmission(lane, depth, receiverThingId);
                intensity = BeamShadowGeometry.ApplyTransmission(intensity, transmission);
            }
            return true;
        }

        // Shadow lengths count from the lamp's center, and rays start at the lens.
        internal float WallShadowOffset(float rayScale) => BeamPose.LensForward * rayScale * (wallShadowScale - 1f);

        internal void PrepareSnapshot()
        {
            visualOpaqueLookup.Clear();
            for (int i = 0; i < visualOpaqueCells.Count; i++) visualOpaqueLookup.Add(visualOpaqueCells[i]);
        }

        // Copies the cells under the beam for the mesh. Opaque cells are those of the last publish.
        internal void CaptureCells(BeamCells cells)
            => cells.Fill(reachedBounds.minX, reachedBounds.minZ, reachedBounds.Width, reachedBounds.Height, visualSnapshotCell);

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
            needsVisualClipping = false;
            if (map == null || !origin.InBounds(map) || range <= 0f)
            {
                PublishOptics(forceSampleRefresh);
                return;
            }

            pose = new BeamPose(origin.x, origin.z, heading, range, diameter);
            if (pose.BodyLength <= 0f)
            {
                PublishOptics(forceSampleRefresh);
                return;
            }
            // This envelope includes short-aim negative-Spread convergence. If
            // that bound changes, keep those poses on eager exact clipping until
            // the deferred blocker snapshot covers their wider lanes.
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
            int edificeRevision = searchlights.EdificeRevision;
            // In unobstructed space every strip reaches its analytical rounded tip.
            // Keep the supercover trace for beams touching blockers or the map edge.
            // A sub-cell focus narrower than the lens can send converging strips
            // across the axis beyond the focus, outside the ordinary sector.
            bool needsClipping = pose.Spread < 0f || minX < 0 || minZ < 0 || maxX >= map.Size.x || maxZ >= map.Size.z;
            if (ScanBlockers(minX, minZ, maxX, maxZ, edificeRevision)) needsClipping = true;
            hasPotentialBlockingLane = relevantBlockers.Count > 0;
            needsVisualClipping = needsClipping;
            PublishOptics(forceSampleRefresh);
        }

        // Collects the opaque cells in the beam's bounds, and returns whether any can clip it.
        private bool ScanBlockers(int minX, int minZ, int maxX, int maxZ, int edificeRevision)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope scanScope = OpticsProfiler.Measure(OpticsProfileStage.ObstacleScan);
#endif
            if (!hasObstacleCache || cachedEdificeRevision != edificeRevision
                || minX < obstacleBounds.minX || maxX > obstacleBounds.maxX
                || minZ < obstacleBounds.minZ || maxZ > obstacleBounds.maxZ)
            {
                obstacleBounds = reachedBounds.ExpandedBy(2);
                obstacles.Clear();
                for (int x = Mathf.Max(0, obstacleBounds.minX); x <= Mathf.Min(map.Size.x - 1, obstacleBounds.maxX); x++)
                for (int z = Mathf.Max(0, obstacleBounds.minZ); z <= Mathf.Min(map.Size.z - 1, obstacleBounds.maxZ); z++)
                {
                    IntVec3 cell = new IntVec3(x, 0, z);
                    if (cell != origin && cell.GetEdifice(map) != null) obstacles.Add(cell);
                }
#if OPTICS_PROFILER
                OpticsProfiler.Add(OpticsProfileCounter.ObstacleCellsScanned,
                    CellRect.WholeMap(map).ClipInsideRect(obstacleBounds).Area);
#endif
                hasObstacleCache = true;
                cachedEdificeRevision = edificeRevision;
                ObstacleScanCount++;
            }

#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.ObstacleCandidatesChecked, obstacles.Count);
#endif
            foreach (IntVec3 cell in obstacles)
            {
                int x = cell.x, z = cell.z;
                if (x < minX || x > maxX || z < minZ || z > maxZ) continue;
                int index = z * mapSizeX + x;
                Building edifice = edifices[index];
                if (edifice == null || edifice.CanBeSeenOver()) continue;
                nextOpaqueCells.Add(!LightsOverWalls || edifice.def.mineable ? index : ~index);
                if (pose.IsPotentialBlockerCell(x - origin.x, z - origin.z)) relevantBlockers.Add(cell);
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
            IntVec3 cell = new IntVec3(x, 0, z);
            return cell.InBounds(map) && !visualOpaqueLookup.Contains(OpaqueKey(map, cell, true));
        }

        // The cell for a ray that only asks whether its end is lit. A roof darkens nothing but its own
        // cell, so roofs matter next to the end alone, and most cells need a single array read.
        private BeamCell CurrentMapCell(int x, int z)
        {
            if ((uint)x >= (uint)mapSizeX || (uint)z >= (uint)mapSizeZ) return BeamCell.Solid;
            int index = z * mapSizeX + x;
            Building edifice = edifices[index];
            if (edifice != null && !edifice.CanBeSeenOver())
                return edifice.def.mineable ? BeamCell.Solid : BeamCell.Wall;
            return Mathf.Abs(x - origin.x - sampledX) <= 1f && Mathf.Abs(z - origin.z - sampledZ) <= 1f &&
                map.roofGrid.Roofed(index) ? BeamCell.Roofed : BeamCell.Open;
        }

        private BeamCell VisualSnapshotCell(int x, int z)
        {
            IntVec3 cell = new IntVec3(x, 0, z);
            if (!cell.InBounds(map) || visualOpaqueLookup.Contains(OpaqueKey(map, cell, true))) return BeamCell.Solid;
            if (visualOpaqueLookup.Contains(OpaqueKey(map, cell, false))) return BeamCell.Wall;
            return cell.Roofed(map) ? BeamCell.Roofed : BeamCell.Open;
        }

        // One list holds both kinds of opaque cell: those that end the light and those it passes over.
        private static int OpaqueKey(Map map, IntVec3 cell, bool solid)
        {
            int index = map.cellIndices.CellToIndex(cell);
            return solid ? index : ~index;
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
