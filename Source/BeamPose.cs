using System;

namespace DirectedSearchlights
{
    /// <summary>
    /// Where a lamp points and which ground its light lands on. The lamp hangs at a height and its cone points down
    /// at the aim point, so the ground close to the lamp lies below the light. Seen from above, the beam is split
    /// into straight lanes from the lens. Sampling and drawing use the same lanes and the same cone.
    /// </summary>
    internal readonly struct BeamPose
    {
        internal const float LensHalfWidth = 13f / 128f;
        internal const float LensForward = 35f / 128f;
        private const float LaneTolerance = 0.0001f;
        private const float CoverTolerance = 0.00001f;
        // A low lamp's light never ends. It is this faint when it is cut off, in multiples of the aim distance.
        internal const float FadeFrom = 1.8f, FadeTo = 2f;
        // The drawn edge is soft and reaches a little past the edge of the sampled light, which is at 1.
        internal const float DrawnEdge = 1.1f;

        internal readonly int OriginX;
        internal readonly int OriginZ;
        internal readonly float Heading;
        internal readonly float Range;
        internal readonly float Diameter;
        internal readonly float HalfAngle;
        internal readonly float ForwardX;
        internal readonly float ForwardZ;
        internal readonly float RightX;
        internal readonly float RightZ;
        internal readonly float CapDepth;
        internal readonly float BodyLength;
        internal readonly float LampHeight;
        /// <summary>Tangent of the cone's half angle.</summary>
        internal readonly float Slope;
        /// <summary>Depth where the drawn light ends. The sampled light ends no farther.</summary>
        internal readonly float ReachDepth;
        internal readonly float Spread;
        internal readonly bool IsValid;
        internal readonly bool ScanXMajor;
        internal readonly int ScanMajorSign;
        internal readonly float ScanMajorMagnitude;
        internal readonly float ScanMinorComponent;

        internal BeamPose(int originX, int originZ, float heading, float range, float diameter, float lampHeight = 2f)
        {
            OriginX = originX;
            OriginZ = originZ;
            Heading = Normalize(heading);
            Range = Math.Max(0f, range);
            Diameter = Math.Max(2f, Math.Min(6f, diameter));
            HalfAngle = BeamGrid.HalfAngle(Range, Diameter);

            double radians = Heading * Math.PI / 180.0;
            ForwardX = (float)Math.Sin(radians);
            ForwardZ = (float)Math.Cos(radians);
            RightX = ForwardZ;
            RightZ = -ForwardX;

            CapDepth = Range * (float)Math.Tan(HalfAngle * Math.PI / 180.0);
            BodyLength = Range - LensForward;
            IsValid = Range > 0f && BodyLength > 0f;
            Spread = BodyLength > 0f ? (CapDepth - LensHalfWidth) / BodyLength : 0f;
            LampHeight = lampHeight;
            Slope = IsValid ? CapDepth / Range : 0f;
            ReachDepth = IsValid ? FarEdge(LampHeight / Range, DrawnEdge * Slope) - LensForward : 0f;

            ScanXMajor = Math.Abs(ForwardX) >= Math.Abs(ForwardZ);
            float majorComponent = ScanXMajor ? ForwardX : ForwardZ;
            ScanMajorSign = majorComponent < 0f ? -1 : 1;
            ScanMajorMagnitude = Math.Abs(majorComponent);
            ScanMinorComponent = ScanXMajor ? ForwardZ : ForwardX;
        }

        /// <summary>Whether another pose of the same lamp describes the same beam.</summary>
        internal bool SameAs(in BeamPose other)
            => OriginX == other.OriginX && OriginZ == other.OriginZ &&
                Heading == other.Heading && Range == other.Range && Diameter == other.Diameter;

        // Where the upper edge of the cone meets the ground.
        private float FarEdge(float axisSlope, float halfSlope)
        {
            float end = FadeTo * Range;
            return axisSlope <= halfSlope ? end
                : Math.Min(end, LampHeight * (1f + axisSlope * halfSlope) / (axisSlope - halfSlope));
        }

        /// <summary>
        /// The angle between the cone's axis and something of the given height standing at a point, as a share of the
        /// half angle. Up to 1 it is lit. Of a tall thing, the part closest to the axis counts.
        /// </summary>
        internal float ConeShare(float lane, float depth, float height = 0f)
        {
            float along = depth + LensForward;
            float axisHeight = LampHeight * (1f - along / Range);
            float drop = LampHeight - Math.Max(0f, Math.Min(height, axisHeight));
            // Both are scaled by the length of the axis, which cancels out.
            float below = drop * Range - LampHeight * along;
            float toward = along * Range + drop * LampHeight;
            if (toward <= 0f) return float.PositiveInfinity;
            float vertical = below / (toward * Slope);
            return (float)Math.Sqrt(lane * lane + vertical * vertical);
        }

        /// <summary>
        /// How much of something standing at a point is inside the cone, from 0 to 1. In front of the lit ground the
        /// light passes above, so it reaches the top first and comes down with the distance.
        /// </summary>
        internal float LitPart(float lane, float depth, float height)
        {
            float half = Slope * (float)Math.Sqrt(Math.Max(0f, 1f - lane * lane)), axis = LampHeight / Range, along = depth + LensForward;
            // The lower edge of a cone that points almost straight down lies behind the lamp.
            float steep = 1f - axis * half;
            float bottom = steep <= 0f ? 0f : Math.Max(0f, LampHeight - along * (axis + half) / steep);
            float top = Math.Min(height, LampHeight - along * (axis - half) / (1f + axis * half));
            return height <= 0f ? (bottom <= 0f && top >= 0f ? 1f : 0f) : Math.Max(0f, top - bottom) / height;
        }

        /// <summary>
        /// Brightness of the ground past the aim point, where it is 1. The light spreads out with the distance and
        /// meets the ground at a flatter angle.
        /// </summary>
        internal float Falloff(float depth)
        {
            float along = depth + LensForward;
            if (along <= Range) return 1f;
            float square = LampHeight * LampHeight;
            float ratio = (Range * Range + square) / (along * along + square);
            float t = Math.Max(0f, Math.Min(1f, (along / Range - FadeFrom) / (FadeTo - FadeFrom)));
            return ratio * (float)Math.Sqrt(ratio) * (1f - t * t * (3f - 2f * t));
        }

        internal float WidthAtDepth(float depth)
        {
            float clampedDepth = Math.Max(0f, Math.Min(BodyLength, depth));
            return 2f * (LensHalfWidth + clampedDepth * Spread);
        }

        /// <summary>
        /// Return a world-space rectangle around the drawn beam. With negative Spread the lanes of a very short beam
        /// cross the axis, and their far ends can be wider than the lens.
        /// </summary>
        internal void GetVisualBounds(out float minX, out float minZ, out float maxX, out float maxZ)
        {
            float centerX = OriginX + 0.5f;
            float centerZ = OriginZ + 0.5f;
            if (!IsValid)
            {
                minX = maxX = centerX;
                minZ = maxZ = centerZ;
                return;
            }

            float farthestAlong = ReachDepth + LensForward;
            float minimumAlongX = Math.Min(ForwardX * LensForward, ForwardX * farthestAlong);
            float maximumAlongX = Math.Max(ForwardX * LensForward, ForwardX * farthestAlong);
            float minimumAlongZ = Math.Min(ForwardZ * LensForward, ForwardZ * farthestAlong);
            float maximumAlongZ = Math.Max(ForwardZ * LensForward, ForwardZ * farthestAlong);

            float lateralHalfSpan = DrawnEdge * Math.Max(LensHalfWidth, Math.Abs(LensHalfWidth + ReachDepth * Spread)) + 0.0001f;
            float lateralX = Math.Abs(RightX) * lateralHalfSpan;
            float lateralZ = Math.Abs(RightZ) * lateralHalfSpan;
            minX = centerX + minimumAlongX - lateralX;
            maxX = centerX + maximumAlongX + lateralX;
            minZ = centerZ + minimumAlongZ - lateralZ;
            maxZ = centerZ + maximumAlongZ + lateralZ;
        }

        internal bool IsPotentialBlockerCell(int relativeX, int relativeZ)
        {
            if (!IsValid) return false;
            float along = relativeX * ForwardX + relativeZ * ForwardZ;
            float across = relativeX * RightX + relativeZ * RightZ;
            return along >= -1f && Math.Abs(across) <= Math.Max(0f, along) * Slope + 1f;
        }

        /// <summary>Whether something in this cell, relative to the lamp, can shade any part of the beam.</summary>
        internal bool CouldCoverAffect(int x, int z) => (x != 0 || z != 0) && CouldShade(x, z);

        /// <summary>The same for a one-cell square centered at any point.</summary>
        internal bool CouldShade(float x, float z)
        {
            if (!IsValid) return false;
            float depth = x * ForwardX + z * ForwardZ - LensForward;
            float cellExtent = 0.5f * (Math.Abs(ForwardX) + Math.Abs(ForwardZ));
            float near = Math.Max(0f, depth - cellExtent);
            float far = Math.Min(ReachDepth, depth + cellExtent);
            if (near >= far) return false;

            float lateral = Math.Abs(x * RightX + z * RightZ);
            float width = Math.Max(Math.Abs(LensHalfWidth + near * Spread), Math.Abs(LensHalfWidth + far * Spread));
            return lateral <= width + cellExtent + CoverTolerance;
        }

        /// <summary>
        /// Half the number of cells to search for cover on one row of the scan, from the beam's axis.
        /// Solves the test above for the farthest cell that can pass it, so the search follows the cone.
        /// </summary>
        internal float CoverRowHalfSpan(int row)
        {
            if (Spread < 0f) return float.PositiveInfinity;
            float cellExtent = 0.5f * (Math.Abs(ForwardX) + Math.Abs(ForwardZ));
            float growth = ScanMajorMagnitude - Math.Abs(ScanMinorComponent) * Spread;
            return growth <= 0f ? float.PositiveInfinity
                : (LensHalfWidth + cellExtent + Spread * (row / ScanMajorMagnitude + cellExtent)) / growth + 0.001f;
        }

        /// <summary>
        /// The last row of the scan with a cell whose center can lie within a margin of the beam, up to a depth.
        /// </summary>
        internal int LastScanRow(float depth, float margin)
        {
            float width = margin + Math.Max(LensHalfWidth, Math.Abs(LensHalfWidth + depth * Spread));
            return (int)Math.Ceiling(ScanMajorMagnitude * (depth + LensForward + margin) + Math.Abs(ScanMinorComponent) * width);
        }

        /// <summary>Half the number of cells on one row that IsPotentialBlockerCell can accept, from the beam's axis.</summary>
        internal float BlockerRowHalfSpan(int row)
            => (Math.Max(0, row) / ScanMajorMagnitude * Slope + 1.001f) / (ScanMajorMagnitude - Math.Abs(ScanMinorComponent) * Slope);

        /// <summary>
        /// Return the lane and forward depth for a point relative to the lamp, when the beam passes over or lands on it.
        /// ConeShare tells whether the light reaches down to it.
        /// </summary>
        internal bool TryGetLane(float relativeX, float relativeZ, out float lane, out float depth)
        {
            lane = 0f;
            depth = 0f;
            if (!IsValid) return false;

            float forwardDepth = relativeX * ForwardX + relativeZ * ForwardZ;
            depth = forwardDepth - LensForward;
            if (depth < -LaneTolerance || depth > ReachDepth) return false;
            if (depth < 0f) depth = 0f;

            float halfWidth = LensHalfWidth + depth * Spread;
            if (halfWidth <= 0.00001f) return false;
            float lateral = relativeX * RightX + relativeZ * RightZ;
            lane = lateral / halfWidth;
            return Math.Abs(lane) <= 1f + LaneTolerance;
        }

        /// <summary>
        /// Resolve the ray from the finite lens to a point on the given lane. The
        /// returned offsets are relative to the building center for BeamGrid.Trace.
        /// </summary>
        internal bool GetSampleRay(float relativeX, float relativeZ, float lane,
            out float rayX, out float rayZ, out float rayLength, out float offsetX, out float offsetZ)
        {
            rayX = rayZ = rayLength = offsetX = offsetZ = 0f;

            GetLaneRay(lane, out offsetX, out offsetZ, out _, out _);
            float toCellX = relativeX - offsetX;
            float toCellZ = relativeZ - offsetZ;
            rayLength = (float)Math.Sqrt(toCellX * toCellX + toCellZ * toCellZ);
            if (rayLength <= 0.00001f) return false;
            rayX = toCellX / rayLength;
            rayZ = toCellZ / rayLength;
            return true;
        }

        /// <summary>Build the exact lane origin and direction used by the rendered mesh.</summary>
        internal void GetLaneRay(float lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ)
        {
            offsetX = ForwardX * LensForward + RightX * lane * LensHalfWidth;
            offsetZ = ForwardZ * LensForward + RightZ * lane * LensHalfWidth;
            rayX = ForwardX + RightX * lane * Spread;
            rayZ = ForwardZ + RightZ * lane * Spread;
        }

        private static float Normalize(float angle)
        {
            angle %= 360f;
            return angle < 0f ? angle + 360f : angle;
        }
    }
}
