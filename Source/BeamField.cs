using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using RimWorld;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;

namespace DirectedSearchlights
{
    // Ticks publish optics. A visible draw consumes the latest complete snapshot.
    public sealed class BeamField : IDisposable
    {
        private const float AngularStep = 0.25f;
        private const float CornerOffset = 0.005f;
        private const int GradientStepsPerCell = 10;
        private const string CombatExtendedPackageId = "ceteam.combatextended";
        private static readonly Texture2D[] Gradients = new Texture2D[6 * GradientStepsPerCell + 1];
        private static readonly Texture2D[] ShadowGradients = new Texture2D[Gradients.Length];
        private static readonly VertexAttributeDescriptor[] VertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4)
        };

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct MeshVertex
        {
            public readonly Vector3 Position;
            public readonly Vector4 TextureCoordinate;

            public MeshVertex(Vector3 position, Vector2 uv)
            {
                Position = position;
                TextureCoordinate = new Vector4(uv.x, uv.y, 0f, 0f);
            }
        }

        private Mesh mesh;
        private bool meshDirty;
        private bool visualGeometryDirty;
        private bool needsVisualClipping;
        private Material material;
        private int gradientDiameterStep;
        private Map map;
        private IntVec3 origin;
        private float heading;
        private float range;
        private float diameter;
        private int lastRebuildTick = int.MinValue;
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
        internal int VisualRayTraceCount { get; private set; }
        internal int MeshPoseCount { get; private set; }
        private CellRect reachedBounds;
        private bool hasReachedBounds;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<float> lanes = new List<float>();
        private readonly List<int> triangles = new List<int>();
        private readonly Func<int, int, bool> currentMapTransparency;
        private readonly Func<int, int, bool> visualSnapshotTransparency;
        private HashSet<int> visualOpaqueCells = new HashSet<int>();
        private HashSet<int> nextOpaqueCells = new HashSet<int>();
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
        private readonly BeamShadowField shadows = new BeamShadowField();
        private readonly BeamShadowGeometry shadowGeometry = new BeamShadowGeometry();
        private bool preciseShadows;
        private bool shadowsDirty;
        internal int ShadowInvalidationRebuildCount { get; private set; }

        public IntVec3 CenterCell { get; private set; } = IntVec3.Invalid;
        internal int Revision { get; private set; }
        internal int SampleRevision { get; private set; }

        public BeamField()
        {
            // Reused by every simulated cell ray; avoid a closure allocation per sample.
            currentMapTransparency = IsCurrentMapCellTransparent;
            visualSnapshotTransparency = IsVisualSnapshotCellTransparent;
        }

        public void Update(Map newMap, IntVec3 newOrigin, float newHeading, float newRange, float newDiameter)
            => Update(newMap, newOrigin, newHeading, newRange, newDiameter, false);

        public void Update(Map newMap, IntVec3 newOrigin, float newHeading, float newRange, float newDiameter, bool preciseShadows)
            => Update(newMap, newOrigin, newHeading, newRange, newDiameter, preciseShadows, null, default);

        internal void Update(Map newMap, IntVec3 newOrigin, float newHeading, float newRange, float newDiameter,
            bool preciseShadows, Pawn pawnToTrack, Vector2 trackingOffset)
        {
            using OpticsProfiler.Scope updateScope = OpticsProfiler.Measure(OpticsProfileStage.Update);
            newHeading = Normalize(newHeading);
            newRange = Mathf.Max(0f, newRange);
            newDiameter = Mathf.Clamp(newDiameter, 2f, 6f);
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;

            Pawn nextTrackedPawn = preciseShadows ? pawnToTrack : null;
            IntVec3 nextTrackedCell = nextTrackedPawn?.Position ?? IntVec3.Invalid;
            Vector2 nextTrackingOffset = nextTrackedPawn == null ? default : trackingOffset;
            bool trackingChanged = !ReferenceEquals(trackedPawn, nextTrackedPawn) || trackedPawnCell != nextTrackedCell ||
                !trackedPawnOffset.Equals(nextTrackingOffset);
            trackedPawn = nextTrackedPawn;
            trackedPawnCell = nextTrackedCell;
            trackedPawnOffset = nextTrackingOffset;
            // Debouncing a tracked pose can leave its fractional focus outside
            // the retained beam, especially on a small outward step.
            bool sameAim = trackedPawn != null
                ? heading == newHeading && range == newRange
                : Mathf.Abs(Mathf.DeltaAngle(heading, newHeading)) < 0.01f && Mathf.Abs(range - newRange) < 0.01f;
            if (!shadowsDirty && this.preciseShadows == preciseShadows && map == newMap && origin == newOrigin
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
            map = newMap;
            origin = newOrigin;
            heading = newHeading;
            range = newRange;
            diameter = newDiameter;
            lastRebuildTick = tick;
            this.preciseShadows = preciseShadows;
            bool forceSampleRefresh = shadowsDirty || trackingChanged;
            if (shadowsDirty) ShadowInvalidationRebuildCount++;
            shadowsDirty = false;
            Rebuild(forceSampleRefresh);
        }

        internal bool InvalidateShadows(IntVec3 cell)
        {
            if (!preciseShadows || !shadows.CouldAffect(cell)) return false;
            shadowsDirty = true;
            return true;
        }

        // Test a cell on demand. The MVP has one endpoint, so tracing the entire
        // cone cell by cell every time a light turns would duplicate a lot of work.
        public bool Reaches(IntVec3 cell)
        {
            if (map == null || !cell.InBounds(map) || !pose.IsValid ||
                !pose.TryGetSampleRay(cell.x, cell.z, out _, out _, out float rayX, out float rayZ,
                    out float rayLength, out float offsetX, out float offsetZ)) return false;
            if (obstacles.Count == 0) return true;
            float reached = BeamGrid.Trace(origin.x, origin.z, rayX, rayZ, rayLength,
                currentMapTransparency, out _, out _, offsetX, offsetZ);
            return reached >= rayLength - 0.0001f;
        }

        public bool VisibleIn(CellRect view) => hasReachedBounds && reachedBounds.Overlaps(view);

        public void Draw()
        {
            using OpticsProfiler.Scope drawScope = OpticsProfiler.Measure(OpticsProfileStage.Draw);
            if (!hasReachedBounds) return;
            if (visualGeometryDirty) BuildVisualGeometry();
            if (triangles.Count == 0) return;
            if (material == null)
                material = new Material(ShaderDatabase.TransparentPostLight)
                {
                    color = new Color(1f, 0.96f, 0.68f, 0.28f)
                };
            // RimWorld initializes loaded maps on its long-event thread. Unity
            // mesh and texture allocation/upload belong to the main-thread draw callback.
            if (meshDirty)
            {
                using OpticsProfiler.Scope uploadScope = OpticsProfiler.Measure(OpticsProfileStage.MeshUpload);
                UploadMesh();
                material.mainTexture = shadows.HasCover
                    ? ShadowGradients[gradientDiameterStep] ?? (ShadowGradients[gradientDiameterStep] =
                        BeamShadowGradient.Create((float)gradientDiameterStep / GradientStepsPerCell))
                    : GradientTexture(gradientDiameterStep);
                meshDirty = false;
                OpticsProfiler.Add(OpticsProfileCounter.MeshUploads);
            }
            Graphics.DrawMesh(mesh, Matrix4x4.identity, material, 0);
            OpticsProfiler.Add(OpticsProfileCounter.DrawCalls);
        }

        private void UploadMesh()
        {
            if (mesh == null)
            {
                mesh = new Mesh();
                mesh.MarkDynamic();
            }

            // Write directly to the replacement mesh storage. The list-based setters
            // copy the vertices, expanded UVs and indices through managed arrays.
            Mesh.MeshDataArray writable = Mesh.AllocateWritableMeshData(1);
            bool applied = false;
            var bounds = new Bounds();
            try
            {
                Mesh.MeshData data = writable[0];
                data.SetVertexBufferParams(vertices.Count, VertexLayout);
                var vertexBuffer = data.GetVertexData<MeshVertex>();
                Vector3 min = vertices[0];
                Vector3 max = min;
                for (int i = 0; i < vertices.Count; i++)
                {
                    Vector3 vertex = vertices[i];
                    vertexBuffer[i] = new MeshVertex(vertex, uvs[i]);
                    min = Vector3.Min(min, vertex);
                    max = Vector3.Max(max, vertex);
                }

                if (vertices.Count > ushort.MaxValue || mesh.indexFormat == IndexFormat.UInt32)
                {
                    data.SetIndexBufferParams(triangles.Count, IndexFormat.UInt32);
                    var indexBuffer = data.GetIndexData<int>();
                    for (int i = 0; i < triangles.Count; i++) indexBuffer[i] = triangles[i];
                }
                else
                {
                    data.SetIndexBufferParams(triangles.Count, IndexFormat.UInt16);
                    var indexBuffer = data.GetIndexData<ushort>();
                    for (int i = 0; i < triangles.Count; i++) indexBuffer[i] = (ushort)triangles[i];
                }

                bounds.SetMinMax(min, max);
                data.subMeshCount = 1;
                data.SetSubMesh(0, new SubMeshDescriptor(0, triangles.Count)
                {
                    bounds = bounds,
                    vertexCount = vertices.Count
                }, MeshUpdateFlags.DontRecalculateBounds);
                Mesh.ApplyAndDisposeWritableMeshData(writable, mesh, MeshUpdateFlags.DontRecalculateBounds);
                applied = true;
            }
            finally
            {
                if (!applied) writable.Dispose();
            }
            mesh.bounds = bounds;
        }

        internal void SampleLight(Dictionary<int, byte> destination)
        {
            OpticsProfiler.Add(OpticsProfileCounter.SampleLightCalls);
            using OpticsProfiler.Scope sampleScope = OpticsProfiler.Measure(OpticsProfileStage.SampleLight);
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            destination.Clear();
            sampledPawnCells.Clear();
            if (!hasReachedBounds || map == null || !pose.IsValid) return;

            bool profile = OpticsProfiler.Enabled;
            long receiverSampleTests = 0, pawnCandidates = 0;
            if (trackedPawn != null && trackedPawnCell.InBounds(map))
            {
                if (profile) receiverSampleTests++;
                if (TrySampleIntensity(trackedPawnOffset.x, trackedPawnOffset.y, out byte trackedIntensity,
                    trackedPawn.thingIDNumber))
                {
                    // Ground glow is indexed by the occupied cell even while the
                    // pawn's subcell position has crossed its center or boundary.
                    PublishSample(destination, map.cellIndices.CellToIndex(trackedPawnCell), trackedIntensity);
                    if (combatExtendedActive) SampleNeighbors(trackedPawnCell, destination, ref receiverSampleTests);
                }
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (profile) pawnCandidates++;
                Pawn pawn = pawns[i];
                if (!pawn.Spawned || ReferenceEquals(pawn, trackedPawn)) continue;
                if (SampleCellCenter(pawn.Position, destination, ref receiverSampleTests) && combatExtendedActive)
                    SampleNeighbors(pawn.Position, destination, ref receiverSampleTests);
            }
            if (profile)
            {
                OpticsProfiler.Add(OpticsProfileCounter.PawnCandidates, pawnCandidates);
                OpticsProfiler.Add(OpticsProfileCounter.ReceiverSampleTests, receiverSampleTests);
            }
        }

        private void SampleNeighbors(IntVec3 center, Dictionary<int, byte> destination, ref long receiverSampleTests)
        {
            // CE reads surrounding cell centers with independent coverage rays.
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (dx != 0 || dz != 0)
                    SampleCellCenter(new IntVec3(center.x + dx, 0, center.z + dz), destination, ref receiverSampleTests);
        }

        private bool SampleCellCenter(IntVec3 cell, Dictionary<int, byte> destination, ref long receiverSampleTests)
        {
            if (OpticsProfiler.Enabled) receiverSampleTests++;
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
                float reached = BeamGrid.Trace(origin.x, origin.z, rayX, rayZ, rayLength,
                    currentMapTransparency, out _, out _, offsetX, offsetZ);
                if (reached < rayLength - 0.0001f) return false;
            }

            intensity = BeamLightField.IntensityAt(pose, lane, depth);
            if (shadows.HasCover)
            {
                float transmission = shadowGeometry.Transmission(pose, shadows.Cells, lane, depth,
                    receiverThingId, shadows.SnapshotRevision);
                intensity = BeamShadowGeometry.ApplyTransmission(intensity, transmission);
            }
            return true;
        }

        public void Dispose()
        {
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (material != null) UnityEngine.Object.Destroy(material);
            mesh = null;
            material = null;
            map = null;
            hasObstacleCache = false;
            lastRebuildTick = int.MinValue;
            hasReachedBounds = false;
            visualGeometryDirty = false;
            needsVisualClipping = false;
            meshDirty = false;
            pose = default;
            trackedPawn = null;
            trackedPawnCell = IntVec3.Invalid;
            trackedPawnOffset = default;
            preciseShadows = false;
            shadowsDirty = false;
            shadows.Clear();
            sampledPawnCells.Clear();
            visualOpaqueCells.Clear();
            nextOpaqueCells.Clear();
            retainedMap = null;
            sampledMap = null;
            hasSampleSnapshot = false;
            vertices.Clear();
            uvs.Clear();
            lanes.Clear();
            triangles.Clear();
            combatExtendedActive = false;
            CenterCell = IntVec3.Invalid;
        }

        private static Texture2D GradientTexture(int diameterStep)
        {
            Texture2D gradient = Gradients[diameterStep];
            if (gradient != null) return gradient;
            float aimDiameter = (float)diameterStep / GradientStepsPerCell;
            gradient = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            gradient.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float alpha = BeamGrid.GradientAlpha((x + 0.5f) / 64f, (y + 0.5f) / 64f, aimDiameter);
                gradient.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            gradient.Apply(false, true);
            Gradients[diameterStep] = gradient;
            return gradient;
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
            OpticsProfiler.Add(OpticsProfileCounter.RebuildCalls);
            using OpticsProfiler.Scope rebuildScope = OpticsProfiler.Measure(OpticsProfileStage.Rebuild);
            unchecked { Revision++; }
            hasReachedBounds = false;
            CenterCell = IntVec3.Invalid;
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
            float capDepth = pose.CapDepth;
            float bodyLength = pose.BodyLength;
            if (bodyLength <= 0f)
            {
                PublishOptics(forceSampleRefresh);
                return;
            }
            float spread = pose.Spread;
            // Short aims can hit the angle limit and be narrower than the configured diameter.
            gradientDiameterStep = Mathf.Clamp(Mathf.RoundToInt(2f * capDepth * GradientStepsPerCell),
                0, Gradients.Length - 1);
            // This envelope includes short-aim negative-Spread convergence. If
            // that bound changes, keep those poses on eager exact clipping until
            // the deferred blocker snapshot covers their wider lanes.
            pose.GetVisualBounds(out float visualMinX, out float visualMinZ,
                out float visualMaxX, out float visualMaxZ);
            int minX = Mathf.FloorToInt(visualMinX) - 1;
            int maxX = Mathf.CeilToInt(visualMaxX) + 1;
            int minZ = Mathf.FloorToInt(visualMinZ) - 1;
            int maxZ = Mathf.CeilToInt(visualMaxZ) + 1;
            IntVec3 centerLast;
            pose.GetLaneRay(0f, out float centerOffsetX, out float centerOffsetZ, out float centerRayX, out float centerRayZ);
            Trace(origin, centerRayX, centerRayZ, bodyLength, out centerLast, centerOffsetX, centerOffsetZ);
            if (centerLast != origin && centerLast.InBounds(map)) CenterCell = centerLast;
            reachedBounds = CellRect.FromLimits(minX, minZ, maxX, maxZ);
            hasReachedBounds = true;

            // Edifice membership includes natural rock. Snapshot transparency
            // for deferred visual traces while the simulation keeps its live map callback.
            int edificeRevision = map.GetComponent<SearchlightMap>().EdificeRevision;
            // In unobstructed space every strip reaches its analytical rounded tip.
            // Keep the supercover trace for beams touching blockers or the map edge.
            // A sub-cell focus narrower than the lens can send converging strips
            // across the axis beyond the focus, outside the ordinary sector.
            bool needsClipping = spread < 0f || minX < 0 || minZ < 0 || maxX >= map.Size.x || maxZ >= map.Size.z;
            bool profileObstacles = OpticsProfiler.Enabled;
            long obstacleCellsScanned = 0, obstacleCandidatesChecked = 0;
            using (OpticsProfiler.Measure(OpticsProfileStage.ObstacleScan))
            {
                if (!hasObstacleCache || cachedEdificeRevision != edificeRevision
                    || minX < obstacleBounds.minX || maxX > obstacleBounds.maxX
                    || minZ < obstacleBounds.minZ || maxZ > obstacleBounds.maxZ)
                {
                    obstacleBounds = reachedBounds.ExpandedBy(2);
                    obstacles.Clear();
                    for (int x = Mathf.Max(0, obstacleBounds.minX); x <= Mathf.Min(map.Size.x - 1, obstacleBounds.maxX); x++)
                    for (int z = Mathf.Max(0, obstacleBounds.minZ); z <= Mathf.Min(map.Size.z - 1, obstacleBounds.maxZ); z++)
                    {
                        if (profileObstacles) obstacleCellsScanned++;
                        IntVec3 cell = new IntVec3(x, 0, z);
                        if (cell != origin && cell.GetEdifice(map) != null) obstacles.Add(cell);
                    }
                    hasObstacleCache = true;
                    cachedEdificeRevision = edificeRevision;
                    ObstacleScanCount++;
                }

                foreach (IntVec3 cell in obstacles)
                {
                    if (profileObstacles) obstacleCandidatesChecked++;
                    int x = cell.x, z = cell.z;
                    if (x < minX || x > maxX || z < minZ || z > maxZ) continue;
                    bool transparent = cell.CanBeSeenOverFast(map);
                if (!transparent) nextOpaqueCells.Add(map.cellIndices.CellToIndex(cell));
                    if (!pose.IsPotentialBlockerCell(x - origin.x, z - origin.z)) continue;
                    if (transparent) continue;
                    needsClipping = true;
                    relevantBlockers.Add(cell);
                }
            }
            if (profileObstacles)
            {
                OpticsProfiler.Add(OpticsProfileCounter.ObstacleCellsScanned, obstacleCellsScanned);
                OpticsProfiler.Add(OpticsProfileCounter.ObstacleCandidatesChecked, obstacleCandidatesChecked);
            }
            hasPotentialBlockingLane = relevantBlockers.Count > 0 && needsClipping;
            needsVisualClipping = needsClipping;
            PublishOptics(forceSampleRefresh);
        }

        private void BuildVisualGeometry()
        {
            using OpticsProfiler.Scope visualBuildScope = OpticsProfiler.Measure(OpticsProfileStage.VisualBuild);
            visualGeometryDirty = false;
            if (!hasReachedBounds || map == null || !pose.IsValid)
            {
                triangles.Clear();
                meshDirty = false;
                return;
            }

            float halfAngle = pose.HalfAngle;
            float forwardX = pose.ForwardX;
            float forwardZ = pose.ForwardZ;
            float spread = pose.Spread;
            float bodyLength = pose.BodyLength;
            using (OpticsProfiler.Measure(OpticsProfileStage.LaneConstruction))
            {
                lanes.Clear();
                int stepsPerSide = Mathf.Max(12, Mathf.CeilToInt(halfAngle / AngularStep));
                for (int i = -stepsPerSide; i <= stepsPerSide; i++)
                    lanes.Add((float)i / stepsPerSide);

                // Corner event rays preserve sharp occlusion transitions; create them
                // only when the conservative view bounds require the visual mesh.
                foreach (IntVec3 cell in relevantBlockers)
                {
                    int x = cell.x, z = cell.z;
                    for (int ix = -1; ix <= 1; ix += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        float cornerX = x + ix * 0.5f - origin.x;
                        float cornerZ = z + iz * 0.5f - origin.z;
                        float depth = cornerX * forwardX + cornerZ * forwardZ - BeamPose.LensForward;
                        if (depth <= 0f) continue;
                        float halfWidth = BeamPose.LensHalfWidth + depth * spread;
                        if (halfWidth <= 0f) continue;
                        float lane = (cornerX * pose.RightX + cornerZ * pose.RightZ) / halfWidth;
                        if (Mathf.Abs(lane) > 1f) continue;
                        float nudge = CornerOffset / halfAngle;
                        lanes.Add(Mathf.Max(-1f, lane - nudge));
                        lanes.Add(lane);
                        lanes.Add(Mathf.Min(1f, lane + nudge));
                    }
                }
                if (shadows.HasCover) BeamShadowGeometry.AddCornerLanes(pose, shadows.Cells, lanes);
            }
            OpticsProfiler.Add(OpticsProfileCounter.LanesBuilt, lanes.Count);
            if (needsVisualClipping || shadows.HasCover)
            {
                using (OpticsProfiler.Measure(OpticsProfileStage.LaneSort)) lanes.Sort();
                OpticsProfiler.Add(OpticsProfileCounter.LaneSorts);
            }
            MeshPoseCount++;
            OpticsProfiler.Add(OpticsProfileCounter.MeshBuilds);
            vertices.Clear();
            uvs.Clear();
            triangles.Clear();
            float overlayHeight = AltitudeLayer.MoteLow.AltitudeFor();
            Vector3 lens = new Vector3(origin.x + 0.5f, overlayHeight, origin.z + 0.5f);
            if (shadows.HasCover)
            {
                BuildShadowedMesh(lens, needsVisualClipping);
                meshDirty = true;
                RecordMeshOutput();
                return;
            }

            float previous = float.NegativeInfinity;
            using (OpticsProfiler.Measure(OpticsProfileStage.LaneConstruction))
            {
                foreach (float lane in lanes)
                {
                    if (lane - previous < 0.00001f) continue;
                    previous = lane;
                    RenderLane strip = GetRenderLane(lens, lane, needsVisualClipping);
                    float bodyDepth = Mathf.Min(bodyLength, strip.Depth);
                    vertices.Add(strip.Start);
                    vertices.Add(strip.Start + strip.Ray * bodyDepth);
                    vertices.Add(strip.Start + strip.Ray * strip.Depth);
                    uvs.Add(new Vector2(strip.U, 0f));
                    uvs.Add(new Vector2(strip.U, BeamGrid.GradientV(bodyLength, strip.Limit, bodyDepth)));
                    uvs.Add(new Vector2(strip.U, BeamGrid.GradientV(bodyLength, strip.Limit, strip.Depth)));
                }
            }
            for (int a = 0; a + 5 < vertices.Count; a += 3)
            {
                // Join adjacent strips along the flat lens face.
                triangles.Add(a);
                triangles.Add(a + 4);
                triangles.Add(a + 3);
                triangles.Add(a);
                triangles.Add(a + 1);
                triangles.Add(a + 4);
                if (uvs[a + 2].y > BeamGrid.FocusV)
                {
                    triangles.Add(a + 1);
                    triangles.Add(a + 2);
                    triangles.Add(a + 5);
                }
                if (uvs[a + 5].y > BeamGrid.FocusV)
                {
                    triangles.Add(a + 1);
                    triangles.Add(a + 5);
                    triangles.Add(a + 4);
                }
            }
            meshDirty = true;
            RecordMeshOutput();
        }

        private void RecordMeshOutput()
        {
            OpticsProfiler.Add(OpticsProfileCounter.MeshVertices, vertices.Count);
            OpticsProfiler.Add(OpticsProfileCounter.MeshTriangles, triangles.Count / 3);
        }

        private RenderLane GetRenderLane(Vector3 lens, float lane, bool needsClipping)
        {
            pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
            Vector3 start = lens + new Vector3(offsetX, 0f, offsetZ);
            Vector3 ray = new Vector3(rayX, 0f, rayZ);
            float u = (lane + 1f) * 0.5f;
            float limit = BeamGrid.VisualRayLimit(pose.BodyLength, pose.CapDepth, u);
            float depth = limit;
            if (needsClipping)
            {
                float rayScale = ray.magnitude;
                Vector3 direction = ray / rayScale;
                float traveled = BeamGrid.Trace(origin.x, origin.z, direction.x, direction.z,
                    limit * rayScale, visualSnapshotTransparency, out _, out _, offsetX, offsetZ);
                depth = Mathf.Min(limit, traveled / rayScale);
                VisualRayTraceCount++;
            }

            return new RenderLane(start, ray, u, limit, depth);
        }

        private void BuildShadowedMesh(Vector3 lens, bool needsClipping)
        {
            using OpticsProfiler.Scope shadowedMeshScope = OpticsProfiler.Measure(OpticsProfileStage.BuildShadowedMesh);
            float leftLane = lanes[0];
            RenderLane left = GetRenderLane(lens, leftLane, needsClipping);
            for (int i = 1; i < lanes.Count; i++)
            {
                float rightLane = lanes[i];
                if (rightLane - leftLane < 0.00001f) continue;
                RenderLane right = GetRenderLane(lens, rightLane, needsClipping);
                float leftStart = 0f, rightStart = 0f;
                float transmission = 1f;
                int level = BeamShadowGradient.FullTransmission;

                // Between corner lanes the same cell faces bound the strips.
                // End one band at each object's exit before reducing the alpha.
                foreach (BeamShadowGeometry.Hit hit in shadowGeometry.VisualHits(pose, shadows.Cells,
                    leftLane, rightLane, shadows.SnapshotRevision))
                {
                    transmission *= hit.Cell.Transmission;
                    int nextLevel = BeamShadowGradient.Level(transmission);
                    if (nextLevel == level) continue;

                    float leftExit = Mathf.Clamp(BeamShadowGeometry.BoundaryExit(pose, hit.Cell, leftLane), leftStart, left.Depth);
                    float rightExit = Mathf.Clamp(BeamShadowGeometry.BoundaryExit(pose, hit.Cell, rightLane), rightStart, right.Depth);
                    AddShadowBand(left, right, leftStart, rightStart, leftExit, rightExit, level);
                    leftStart = leftExit;
                    rightStart = rightExit;
                    level = nextLevel;
                    if (level == 0) break;
                }
                AddShadowBand(left, right, leftStart, rightStart, left.Depth, right.Depth, level);
                leftLane = rightLane;
                left = right;
            }
        }

        private void AddShadowBand(RenderLane left, RenderLane right, float leftStart, float rightStart,
            float leftEnd, float rightEnd, int level)
        {
            // Gradient V has a slope change at the focus, even within one band.
            float leftFocus = Mathf.Clamp(pose.BodyLength, leftStart, leftEnd);
            float rightFocus = Mathf.Clamp(pose.BodyLength, rightStart, rightEnd);
            AddShadowQuad(left, right, leftStart, rightStart, leftFocus, rightFocus, level);
            AddShadowQuad(left, right, leftFocus, rightFocus, leftEnd, rightEnd, level);
        }

        private void AddShadowQuad(RenderLane left, RenderLane right, float leftStart, float rightStart,
            float leftEnd, float rightEnd, int level)
        {
            if (leftStart >= leftEnd && rightStart >= rightEnd) return;
            int a = vertices.Count;
            AddShadowVertex(left, leftStart, level);
            AddShadowVertex(left, leftEnd, level);
            AddShadowVertex(right, rightStart, level);
            AddShadowVertex(right, rightEnd, level);
            triangles.Add(a);
            triangles.Add(a + 3);
            triangles.Add(a + 2);
            triangles.Add(a);
            triangles.Add(a + 1);
            triangles.Add(a + 3);
        }

        private void AddShadowVertex(RenderLane lane, float depth, int level)
        {
            vertices.Add(lane.Start + lane.Ray * depth);
            uvs.Add(BeamShadowGradient.UV(lane.U, BeamGrid.GradientV(pose.BodyLength, lane.Limit, depth), level));
        }

        private readonly struct RenderLane
        {
            internal readonly Vector3 Start;
            internal readonly Vector3 Ray;
            internal readonly float U;
            internal readonly float Limit;
            internal readonly float Depth;

            internal RenderLane(Vector3 start, Vector3 ray, float u, float limit, float depth)
            {
                Start = start;
                Ray = ray;
                U = u;
                Limit = limit;
                Depth = depth;
            }
        }

        private void PublishOptics(bool forceSampleRefresh)
        {
            bool changed = shadows.Refresh(map, pose, preciseShadows) ||
                !hasSampleSnapshot || !ReferenceEquals(sampledMap, map) ||
                !SameSamplePose(sampledPose, pose) || previousRelevantBlockers.Count != relevantBlockers.Count;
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
            if (!visualGeometryDirty)
                visualGeometryDirty = changed || (needsVisualClipping && !visualOpaqueCells.SetEquals(nextOpaqueCells));
            var previousOpaqueCells = visualOpaqueCells;
            visualOpaqueCells = nextOpaqueCells;
            nextOpaqueCells = previousOpaqueCells;
            sampledMap = map;
            sampledPose = pose;
            previousRelevantBlockers.Clear();
            previousRelevantBlockers.AddRange(relevantBlockers);
            hasSampleSnapshot = true;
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

        private float Trace(IntVec3 from, float dx, float dz, float limit, out IntVec3 last,
            float offsetX = 0f, float offsetZ = 0f)
        {
            int x, z;
            float distance = BeamGrid.Trace(from.x, from.z, dx, dz, limit,
                currentMapTransparency, out x, out z, offsetX, offsetZ);
            last = new IntVec3(x, 0, z);
            return distance;
        }

        private bool IsCurrentMapCellTransparent(int x, int z) => Transparent(map, x, z);

        private bool IsVisualSnapshotCellTransparent(int x, int z)
        {
            IntVec3 cell = new IntVec3(x, 0, z);
            return cell.InBounds(map) && !visualOpaqueCells.Contains(map.cellIndices.CellToIndex(cell));
        }

        private static bool Transparent(Map map, int x, int z)
        {
            IntVec3 cell = new IntVec3(x, 0, z);
            return cell.InBounds(map) && cell.CanBeSeenOverFast(map);
        }
    }
}
