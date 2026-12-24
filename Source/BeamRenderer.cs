using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;

namespace DirectedSearchlights
{
    // Draws one lamp's published beam. RimWorld initializes loaded maps on its long-event
    // thread, so Unity meshes and textures are created only in the main-thread draw callback.
    internal sealed class BeamRenderer : IDisposable
    {
        private const float AngularStep = 0.25f;
        private const float CornerOffset = 0.005f;
        private const int GradientStepsPerCell = 10;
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

        private readonly BeamField beam;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<float> lanes = new List<float>();
        private readonly List<int> triangles = new List<int>();
        private Mesh mesh;
        private Material material;
        private bool meshDirty;
        private int builtRevision;
        // Copied from the beam when the geometry is built.
        private BeamPose pose;
        private int gradientDiameterStep;

        internal int VisualRayTraceCount { get; private set; }
        internal int MeshPoseCount { get; private set; }

        internal BeamRenderer(BeamField beam) => this.beam = beam;

        internal void Draw()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope drawScope = OpticsProfiler.Measure(OpticsProfileStage.Draw);
#endif
            if (!beam.HasReachedBounds) return;
            if (builtRevision != beam.VisualRevision) BuildGeometry();
            if (triangles.Count == 0) return;
            if (material == null)
                material = new Material(ShaderDatabase.TransparentPostLight)
                {
                    color = new Color(1f, 0.96f, 0.68f, 0.28f)
                };
            if (meshDirty)
            {
#if OPTICS_PROFILER
                using OpticsProfiler.Scope uploadScope = OpticsProfiler.Measure(OpticsProfileStage.MeshUpload);
                OpticsProfiler.Add(OpticsProfileCounter.MeshUploads);
#endif
                UploadMesh();
                material.mainTexture = beam.Shadows.HasCover
                    ? ShadowGradients[gradientDiameterStep] ?? (ShadowGradients[gradientDiameterStep] =
                        BeamShadowGradient.Create((float)gradientDiameterStep / GradientStepsPerCell))
                    : GradientTexture(gradientDiameterStep);
                meshDirty = false;
            }
            Graphics.DrawMesh(mesh, Matrix4x4.identity, material, 0);
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.DrawCalls);
#endif
        }

        public void Dispose()
        {
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (material != null) UnityEngine.Object.Destroy(material);
            mesh = null;
            material = null;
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

        private void BuildGeometry()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope visualBuildScope = OpticsProfiler.Measure(OpticsProfileStage.VisualBuild);
            OpticsProfiler.Add(OpticsProfileCounter.MeshBuilds);
#endif
            builtRevision = beam.VisualRevision;
            pose = beam.Pose;
            // Short aims can hit the angle limit and be narrower than the configured diameter.
            gradientDiameterStep = Mathf.Clamp(Mathf.RoundToInt(2f * pose.CapDepth * GradientStepsPerCell),
                0, Gradients.Length - 1);
            MeshPoseCount++;
            vertices.Clear();
            uvs.Clear();
            triangles.Clear();
            BuildLanes();
            if (beam.NeedsVisualClipping || beam.Shadows.HasCover) SortLanes();
            var lens = new Vector3(pose.OriginX + 0.5f, AltitudeLayer.MoteLow.AltitudeFor(), pose.OriginZ + 0.5f);
            if (beam.Shadows.HasCover) BuildShadowedMesh(lens);
            else BuildOpenMesh(lens);
            meshDirty = true;
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.MeshVertices, vertices.Count);
            OpticsProfiler.Add(OpticsProfileCounter.MeshTriangles, triangles.Count / 3);
#endif
        }

        private void BuildLanes()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope laneScope = OpticsProfiler.Measure(OpticsProfileStage.LaneConstruction);
#endif
            lanes.Clear();
            int stepsPerSide = Mathf.Max(12, Mathf.CeilToInt(pose.HalfAngle / AngularStep));
            for (int i = -stepsPerSide; i <= stepsPerSide; i++)
                lanes.Add((float)i / stepsPerSide);

            // Corner event rays preserve sharp occlusion transitions; create them
            // only when the conservative view bounds require the visual mesh.
            IReadOnlyList<IntVec3> blockers = beam.Blockers;
            for (int i = 0; i < blockers.Count; i++)
            {
                int x = blockers[i].x, z = blockers[i].z;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    float cornerX = x + ix * 0.5f - pose.OriginX;
                    float cornerZ = z + iz * 0.5f - pose.OriginZ;
                    float depth = cornerX * pose.ForwardX + cornerZ * pose.ForwardZ - BeamPose.LensForward;
                    if (depth <= 0f) continue;
                    float halfWidth = BeamPose.LensHalfWidth + depth * pose.Spread;
                    if (halfWidth <= 0f) continue;
                    float lane = (cornerX * pose.RightX + cornerZ * pose.RightZ) / halfWidth;
                    if (Mathf.Abs(lane) > 1f) continue;
                    float nudge = CornerOffset / pose.HalfAngle;
                    lanes.Add(Mathf.Max(-1f, lane - nudge));
                    lanes.Add(lane);
                    lanes.Add(Mathf.Min(1f, lane + nudge));
                }
            }
            if (beam.Shadows.HasCover) BeamShadowGeometry.AddCornerLanes(pose, beam.Shadows.Cells, lanes);
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.LanesBuilt, lanes.Count);
#endif
        }

        private void SortLanes()
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope sortScope = OpticsProfiler.Measure(OpticsProfileStage.LaneSort);
            OpticsProfiler.Add(OpticsProfileCounter.LaneSorts);
#endif
            lanes.Sort();
        }

        private void BuildOpenMesh(Vector3 lens)
        {
            AddStrips(lens);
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
        }

        private void AddStrips(Vector3 lens)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope laneScope = OpticsProfiler.Measure(OpticsProfileStage.LaneConstruction);
#endif
            float previous = float.NegativeInfinity;
            foreach (float lane in lanes)
            {
                if (lane - previous < 0.00001f) continue;
                previous = lane;
                RenderLane strip = GetRenderLane(lens, lane);
                float bodyDepth = Mathf.Min(pose.BodyLength, strip.Depth);
                vertices.Add(strip.Start);
                vertices.Add(strip.Start + strip.Ray * bodyDepth);
                vertices.Add(strip.Start + strip.Ray * strip.Depth);
                uvs.Add(new Vector2(strip.U, 0f));
                uvs.Add(new Vector2(strip.U, BeamGrid.GradientV(pose.BodyLength, strip.Limit, bodyDepth)));
                uvs.Add(new Vector2(strip.U, BeamGrid.GradientV(pose.BodyLength, strip.Limit, strip.Depth)));
            }
        }

        private RenderLane GetRenderLane(Vector3 lens, float lane)
        {
            pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
            Vector3 start = lens + new Vector3(offsetX, 0f, offsetZ);
            Vector3 ray = new Vector3(rayX, 0f, rayZ);
            float u = (lane + 1f) * 0.5f;
            float limit = BeamGrid.VisualRayLimit(pose.BodyLength, pose.CapDepth, u);
            float depth = limit;
            if (beam.NeedsVisualClipping)
            {
                float rayScale = ray.magnitude;
                Vector3 direction = ray / rayScale;
                float traveled = BeamGrid.Trace(pose.OriginX, pose.OriginZ, direction.x, direction.z,
                    limit * rayScale, beam.SnapshotTransparency, out _, out _, offsetX, offsetZ);
                depth = Mathf.Min(limit, traveled / rayScale);
                VisualRayTraceCount++;
            }

            return new RenderLane(start, ray, u, limit, depth);
        }

        private void BuildShadowedMesh(Vector3 lens)
        {
#if OPTICS_PROFILER
            using OpticsProfiler.Scope shadowedMeshScope = OpticsProfiler.Measure(OpticsProfileStage.BuildShadowedMesh);
#endif
            float leftLane = lanes[0];
            RenderLane left = GetRenderLane(lens, leftLane);
            for (int i = 1; i < lanes.Count; i++)
            {
                float rightLane = lanes[i];
                if (rightLane - leftLane < 0.00001f) continue;
                RenderLane right = GetRenderLane(lens, rightLane);
                float leftStart = 0f, rightStart = 0f;
                float transmission = 1f;
                int level = BeamShadowGradient.FullTransmission;

                // Between corner lanes the same cell faces bound the strips.
                // End one band at each object's exit before reducing the alpha.
                foreach (BeamShadowGeometry.Hit hit in beam.Shadows.VisualHits(leftLane, rightLane))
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
    }
}
