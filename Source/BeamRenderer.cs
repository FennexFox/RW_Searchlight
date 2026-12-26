using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;
using CoverCell = DirectedSearchlights.BeamShadowGeometry.CoverCell;

namespace DirectedSearchlights
{
    // Draws one lamp's published beam. The mesh is only the beam's outline. What shades it goes to the shader
    // in a small buffer, so a walking pawn's shadow needs no new mesh. RimWorld initializes loaded maps on its
    // long-event thread, so Unity meshes, materials and buffers are created only in the main-thread draw callback.
    internal sealed class BeamRenderer : IDisposable
    {
        private const string ShaderName = "DS_Beam";
        private const int OutlineStep = 4;
        // How strongly the lamp lights the ground under a white sky, and the color of the haze in its light.
        private static readonly Color LampLight = new Color(0.66f, 0.60f, 0.47f);
        private static readonly Color Haze = new Color(1f, 0.96f, 0.68f, 0.16f);
        // Daylight outshines the lamp.
        private const float DaylightShare = 0.4f;
        // A pawn has moved when it is drawn this far, in cells, from its last shadow.
        private const float MoveTolerance = 0.004f;
        private static readonly int SpansId = Shader.PropertyToID("_Spans");
        private static readonly int LensId = Shader.PropertyToID("_Lens");
        private static readonly int ShapeId = Shader.PropertyToID("_Shape");
        private static readonly int GroundId = Shader.PropertyToID("_Ground");
        private static readonly int ConeId = Shader.PropertyToID("_Cone");
        private static readonly int AirId = Shader.PropertyToID("_Air");
        private static readonly int RaisedId = Shader.PropertyToID("_Raised");
        // From the mesh's own altitude to above the head of a tower.
        private static readonly float HighAltitude = AltitudeLayer.MoteOverhead.AltitudeFor(6f) - AltitudeLayer.MoteLow.AltitudeFor();
        private static bool shaderMissing;
        private static readonly VertexAttributeDescriptor[] VertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3)
        };

        private readonly BeamField beam;
        // How far north of the lamp's cell its head is drawn. The light in the air starts there.
        private readonly float headOffset;
        private readonly PawnLight pawnLight;
        private readonly BeamCells cells = new BeamCells();
        private readonly List<DarkRun> runs = new List<DarkRun>();
        private readonly HashSet<int> coverCells = new HashSet<int>();
        // Walls and things that stand still, and the same with the pawns of this frame.
        private readonly BeamShade still = new BeamShade();
        private readonly BeamShade shade = new BeamShade();
        private List<PawnShadow> pawnShadows = new List<PawnShadow>();
        private List<PawnShadow> nextPawnShadows = new List<PawnShadow>();
        private readonly List<Vector2> corners = new List<Vector2>(), hull = new List<Vector2>();
        private bool sharedCells;
        private Mesh mesh;
        private Material material;
        // For a raised head, the part of the beam that passes above pawns and walls.
        private Material highMaterial;
        // The engine makes a new texture for every change of a texture, but only copies into a buffer.
        private ComputeBuffer spanBuffer;
        private int builtRevision;
        // Whether the buffer holds the latest shade. A failed frame is tried again.
        private bool uploaded;
        // Copied from the beam when its shade is built.
        private BeamPose pose;
        private Color ground;

        internal int VisualRayTraceCount { get; private set; }
        internal int MeshPoseCount { get; private set; }

        internal BeamRenderer(BeamField beam, float headOffset)
        {
            this.beam = beam;
            this.headOffset = headOffset;
            pawnLight = new PawnLight(beam);
        }

        internal void Draw(Map map, List<DrawnPawn> pawns)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope drawScope = OpticsProfiler.Measure(OpticsProfileStage.Draw);
#endif
            if (!beam.HasReachedBounds || !EnsureResources()) return;
            bool rebuilt = builtRevision != beam.VisualRevision;
            if (rebuilt)
            {
                uploaded = false;
                Rebuild(map);
            }
            if (CollectPawns(map, pawns) || !uploaded)
            {
                uploaded = false;
                Combine();
                Upload();
                uploaded = true;
            }
            UpdateGroundLight(map.skyManager);
            Graphics.DrawMesh(mesh, Matrix4x4.identity, material, 0);
            if (highMaterial != null) Graphics.DrawMesh(mesh, Matrix4x4.Translate(new Vector3(0f, HighAltitude, 0f)), highMaterial, 0);
            if (pawnLight.Material != null) pawnLight.Draw(map, pose, pawns);
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.DrawCalls);
#endif
        }

        public void Dispose()
        {
            ReleaseResources();
            pawnLight.Dispose();
        }

        private void ReleaseResources()
        {
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (material != null) UnityEngine.Object.Destroy(material);
            if (highMaterial != null) UnityEngine.Object.Destroy(highMaterial);
            spanBuffer?.Dispose();
            mesh = null;
            material = null;
            highMaterial = null;
            spanBuffer = null;
        }

        private bool EnsureResources()
        {
            // The mesh comes last, so it stands for all of them.
            if (mesh != null) return true;
            if (shaderMissing) return false;
            Shader shader = DefDatabase<ShaderDef>.GetNamedSilentFail(ShaderName)?.Shader;
            if (shader == null)
            {
                shaderMissing = true;
                Log.Error("[Directed Searchlights] The beam shader " + ShaderName + " is missing, so beams are not drawn. Lighting still works.");
                return false;
            }
            // Nothing is left over from a frame that failed halfway.
            ReleaseResources();
            material = new Material(shader);
            spanBuffer = new ComputeBuffer(BeamShade.MaxSpans * BeamShade.Lanes, 16);
            material.SetBuffer(SpansId, spanBuffer);
            pawnLight.EnsureResources();
            material.SetVector(AirId, Haze);
            material.SetVector(RaisedId, new Vector4(headOffset, 0f, 0f, 0f));
            if (headOffset > 0f)
            {
                highMaterial = new Material(shader);
                highMaterial.SetBuffer(SpansId, spanBuffer);
                highMaterial.SetVector(AirId, Haze);
                highMaterial.SetVector(RaisedId, new Vector4(headOffset, 1f, 0f, 0f));
            }
            builtRevision = beam.VisualRevision - 1;
            ground = default;
            var outline = new Mesh();
            outline.MarkDynamic();
            mesh = outline;
            return true;
        }

        private void Rebuild(Map map)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope visualBuildScope = OpticsProfiler.Measure(OpticsProfileStage.VisualBuild);
            OpticsProfiler.Add(OpticsProfileCounter.MeshBuilds);
#endif
            MeshPoseCount++;
            pose = beam.Pose;
            BuildOutline();
            SetVector(LensId, new Vector4(pose.OriginX + 0.5f, pose.OriginZ + 0.5f, pose.ForwardX, pose.ForwardZ));
            SetVector(ShapeId, new Vector4(BeamPose.LensHalfWidth, pose.Spread, pose.BodyLength, pose.CapDepth));
            SetVector(ConeId, new Vector4(pose.LampHeight, pose.Range, pose.Slope, 0f));

            still.Clear();
            if (beam.NeedsVisualClipping)
            {
                float clearPast = beam.PrepareSnapshot(cells);
                for (int lane = 0; lane < BeamShade.Lanes; lane++) AddWalls(lane, clearPast);
            }
            AddCover(map);
            builtRevision = beam.VisualRevision;
        }

        private void AddWalls(int index, float clearPast)
        {
            float lane = BeamShade.LaneAt(index);
            pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
            float rayScale = Mathf.Sqrt(rayX * rayX + rayZ * rayZ);
            float limit = clearPast * rayScale;
            VisualRayTraceCount++;
            if (beam.LightsOverWalls)
            {
                BeamGrid.TraceOver(pose.OriginX, pose.OriginZ, rayX / rayScale, rayZ / rayScale, limit, cells.At,
                    beam.WallShadowScale, beam.WallShadowOffset(rayScale), offsetX, offsetZ, runs);
                still.AddRuns(index, runs, rayScale);
                return;
            }
            float reached = BeamGrid.Trace(pose.OriginX, pose.OriginZ, rayX / rayScale, rayZ / rayScale, limit,
                beam.SnapshotTransparency, out _, out _, offsetX, offsetZ);
            if (reached < limit) still.AddEnd(index, reached / rayScale);
        }

        // Pawns are added every frame, from where they are drawn.
        private void AddCover(Map map)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope shadeCoverScope = OpticsProfiler.Measure(OpticsProfileStage.ShadeCover);
#endif
            IReadOnlyList<CoverCell> cover = beam.Shadows.Cells;
            coverCells.Clear();
            sharedCells = false;
            for (int i = 0; i < cover.Count; i++)
                if (!cover[i].IsPawn && !coverCells.Add(CellIndex(map, cover[i].X, cover[i].Z))) sharedCells = true;
            // The cell to the right of a beam, along the axis closest to it.
            int rightX = Mathf.Abs(pose.RightX) >= Mathf.Abs(pose.RightZ) ? Math.Sign(pose.RightX) : 0;
            int rightZ = rightX == 0 ? Math.Sign(pose.RightZ) : 0;
            for (int i = 0; i < cover.Count; i++)
            {
                CoverCell cell = cover[i];
                if (cell.IsPawn) continue;
                still.AddCover(pose, cell.X, cell.Z, 1f - cell.Transmission, cell.ShadowScale, CellIndex(map, cell.X, cell.Z), cell.ThingId,
                    !coverCells.Contains(CellIndex(map, cell.X - rightX, cell.Z - rightZ)),
                    !coverCells.Contains(CellIndex(map, cell.X + rightX, cell.Z + rightZ)));
            }
        }

        private int CellIndex(Map map, int x, int z) => (pose.OriginZ + z) * map.Size.x + pose.OriginX + x;

        // Lists the pawns that shade the beam now, and returns whether anything moved.
        private bool CollectPawns(Map map, List<DrawnPawn> pawns)
        {
            nextPawnShadows.Clear();
            for (int i = 0; i < pawns.Count; i++)
            {
                DrawnPawn drawn = pawns[i];
                float x = drawn.X - pose.OriginX, z = drawn.Z - pose.OriginZ;
                if (!pose.CouldShade(x, z)) continue;
                IntVec3 cell = drawn.Pawn.Position;
                if ((cell.x == pose.OriginX && cell.z == pose.OriginZ) || !cell.CanBeSeenOverFast(map)) continue;
                float opacity = BeamShadowField.Opacity(drawn.Pawn);
                if (opacity <= 0f) continue;
                nextPawnShadows.Add(new PawnShadow(x, z, opacity, beam.Shadows.ShadowScale(drawn.Pawn), map.cellIndices.CellToIndex(cell)));
            }
            bool changed = nextPawnShadows.Count != pawnShadows.Count;
            for (int i = 0; !changed && i < pawnShadows.Count; i++) changed = pawnShadows[i].DiffersFrom(nextPawnShadows[i]);
            // Otherwise keep the old list, so that slow steps add up.
            if (changed) (pawnShadows, nextPawnShadows) = (nextPawnShadows, pawnShadows);
            return changed;
        }

        private void Combine()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope visualBuildScope = OpticsProfiler.Measure(OpticsProfileStage.VisualBuild);
            OpticsProfiler.Add(OpticsProfileCounter.ShadeBuilds);
#endif
#if OPTICS_PROFILER
            using OpticsProfiler.Scope shadeCombineScope = OpticsProfiler.Measure(OpticsProfileStage.ShadeCombine);
#endif
            shade.CopyFrom(still);
            bool shared = sharedCells;
            foreach (PawnShadow pawn in pawnShadows)
            {
                shared |= coverCells.Contains(pawn.Cell);
                shade.AddCover(pose, pawn.X, pawn.Z, pawn.Opacity, pawn.Scale, pawn.Cell, 0);
            }
            if (shared || pawnShadows.Count > 1) shade.ResolveSharedCells();
            shade.Close();
        }

        private void Upload()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope uploadScope = OpticsProfiler.Measure(OpticsProfileStage.MeshUpload);
            OpticsProfiler.Add(OpticsProfileCounter.MeshUploads);
#endif
            spanBuffer.SetData(shade.Spans);
        }

        // The ground on screen is already tinted by the sky. Divide by that, so that the lamp lights the ground's own color.
        private void UpdateGroundLight(SkyManager sky)
        {
            Color tint = sky.CurSky.colors.sky;
            float strength = Mathf.Lerp(1f, DaylightShare, sky.CurSkyGlow);
            var next = new Color(strength * LampLight.r / Mathf.Max(0.3f, tint.r), strength * LampLight.g / Mathf.Max(0.3f, tint.g),
                strength * LampLight.b / Mathf.Max(0.3f, tint.b));
            if (next == ground) return;
            ground = next;
            SetVector(GroundId, next);
        }

        // The beam and the light on pawns describe the same cone.
        private void SetVector(int id, Vector4 value)
        {
            material.SetVector(id, value);
            if (highMaterial != null) highMaterial.SetVector(id, value);
            if (pawnLight.Material != null) pawnLight.Material.SetVector(id, value);
        }

        private void BuildOutline()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope outlineScope = OpticsProfiler.Measure(OpticsProfileStage.Outline);
#endif
            float height = AltitudeLayer.MoteLow.AltitudeFor();
            if (headOffset > 0f)
            {
                BuildRaisedOutline(height);
                return;
            }
            const int sides = (BeamShade.Lanes - 1) / OutlineStep + 1;
            Mesh.MeshDataArray writable = Mesh.AllocateWritableMeshData(1);
            bool applied = false;
            var bounds = new Bounds();
            try
            {
                Mesh.MeshData data = writable[0];
                data.SetVertexBufferParams(2 * sides, VertexLayout);
                var positions = data.GetVertexData<Vector3>();
                var min = new Vector3(float.PositiveInfinity, height, float.PositiveInfinity);
                var max = new Vector3(float.NegativeInfinity, height, float.NegativeInfinity);
                for (int i = 0; i < sides; i++)
                {
                    float lane = BeamPose.DrawnEdge * BeamShade.LaneAt(i * OutlineStep);
                    pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
                    var start = new Vector3(pose.OriginX + 0.5f + offsetX, height, pose.OriginZ + 0.5f + offsetZ);
                    var end = new Vector3(start.x + rayX * pose.ReachDepth, height, start.z + rayZ * pose.ReachDepth);
                    positions[2 * i] = start;
                    positions[2 * i + 1] = end;
                    min = Vector3.Min(min, Vector3.Min(start, end));
                    max = Vector3.Max(max, Vector3.Max(start, end));
                }
                const int indexCount = 6 * (sides - 1);
                data.SetIndexBufferParams(indexCount, IndexFormat.UInt16);
                var indices = data.GetIndexData<ushort>();
                for (int i = 0; i + 1 < sides; i++)
                {
                    int vertex = 2 * i, index = 6 * i;
                    indices[index] = indices[index + 3] = (ushort)vertex;
                    indices[index + 1] = (ushort)(vertex + 3);
                    indices[index + 2] = (ushort)(vertex + 2);
                    indices[index + 4] = (ushort)(vertex + 1);
                    indices[index + 5] = (ushort)(vertex + 3);
                }
                bounds.SetMinMax(min, max);
                data.subMeshCount = 1;
                data.SetSubMesh(0, new SubMeshDescriptor(0, indexCount) { bounds = bounds, vertexCount = 2 * sides },
                    MeshUpdateFlags.DontRecalculateBounds);
                Mesh.ApplyAndDisposeWritableMeshData(writable, mesh, MeshUpdateFlags.DontRecalculateBounds);
                applied = true;
            }
            finally
            {
                if (!applied) writable.Dispose();
            }
            mesh.bounds = bounds;
        }

        // The ground beam and the beam from the raised head overlap. Draw one shape around both.
        private void BuildRaisedOutline(float height)
        {
            corners.Clear();
            hull.Clear();
            var middle = new Vector2(pose.OriginX + 0.5f, pose.OriginZ + 0.5f);
            for (int side = -1; side <= 1; side += 2)
            {
                pose.GetLaneRay(side * BeamPose.DrawnEdge, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
                Vector2 start = middle + new Vector2(offsetX, offsetZ);
                corners.Add(start);
                corners.Add(start + pose.ReachDepth * new Vector2(rayX, rayZ));
            }
            Vector2 aim = middle + pose.Range * new Vector2(pose.ForwardX, pose.ForwardZ), head = middle + new Vector2(0f, headOffset);
            // The light in the air ends in a round cap at the aim point. The shader stretches it with the beam, which is
            // longer on screen than on the ground when a short beam points south.
            float cap = pose.CapDepth * Mathf.Max(1.5f, (aim - head).magnitude / pose.Range);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                corners.Add(aim + cap * new Vector2(x, z));
                corners.Add(head + 0.5f * new Vector2(x, z));
            }
            // Clockwise from above, along the western side and back along the eastern one.
            corners.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            for (int pass = 0; pass < 2; pass++)
            {
                int first = hull.Count;
                foreach (Vector2 corner in corners)
                {
                    while (hull.Count >= first + 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], corner) >= 0f) hull.RemoveAt(hull.Count - 1);
                    hull.Add(corner);
                }
                hull.RemoveAt(hull.Count - 1);
                corners.Reverse();
            }
            var vertices = new Vector3[hull.Count];
            for (int i = 0; i < vertices.Length; i++) vertices[i] = new Vector3(hull[i].x, height, hull[i].y);
            var triangles = new int[3 * (vertices.Length - 2)];
            for (int i = 0; i + 2 < vertices.Length; i++)
            {
                triangles[3 * i + 1] = i + 1;
                triangles[3 * i + 2] = i + 2;
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        // Positive for a left turn, seen from above.
        private static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        // Relative to the lamp's cell.
        private readonly struct PawnShadow
        {
            internal readonly float X, Z, Opacity, Scale;
            internal readonly int Cell;

            internal PawnShadow(float x, float z, float opacity, float scale, int cell)
            {
                X = x;
                Z = z;
                Opacity = opacity;
                Scale = scale;
                Cell = cell;
            }

            internal bool DiffersFrom(PawnShadow other)
                => Mathf.Abs(X - other.X) + Mathf.Abs(Z - other.Z) > MoveTolerance || Opacity != other.Opacity ||
                   Scale != other.Scale || Cell != other.Cell;
        }
    }
}
