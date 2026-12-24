using System;

namespace DirectedSearchlights
{
    /// <summary>
    /// A finite-aperture ground beam pose. Cell-center coverage and mesh lane
    /// construction use the same lens plane, focus plane, and lane equation.
    /// </summary>
    internal readonly struct BeamPose
    {
        internal const float LensHalfWidth = 13f / 128f;
        internal const float LensForward = 35f / 128f;
        private const float RangeTolerance = 0.001f;
        private const float LaneTolerance = 0.0001f;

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
        internal readonly float Spread;
        internal readonly bool IsValid;
        internal readonly bool ScanXMajor;
        internal readonly int ScanMajorSign;
        internal readonly int ScanMajorSteps;
        internal readonly float ScanMajorMagnitude;
        internal readonly float ScanMinorComponent;
        internal readonly float ScanMinorHalfSpan;

        internal BeamPose(int originX, int originZ, float heading, float range, float diameter)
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

            ScanXMajor = Math.Abs(ForwardX) >= Math.Abs(ForwardZ);
            float majorComponent = ScanXMajor ? ForwardX : ForwardZ;
            ScanMajorSign = majorComponent < 0f ? -1 : 1;
            ScanMajorMagnitude = Math.Abs(majorComponent);
            ScanMinorComponent = ScanXMajor ? ForwardZ : ForwardX;
            ScanMajorSteps = (int)Math.Ceiling(Range);
            float maximumHalfWidth = Math.Max(LensHalfWidth, CapDepth);
            ScanMinorHalfSpan = ScanMajorMagnitude > 0f
                ? maximumHalfWidth * (1f + LaneTolerance) / ScanMajorMagnitude + 0.0001f
                : Range;
        }

        internal float WidthAtDepth(float depth)
        {
            float clampedDepth = Math.Max(0f, Math.Min(BodyLength, depth));
            return 2f * (LensHalfWidth + clampedDepth * Spread);
        }

        /// <summary>
        /// Return a conservative world-space rectangle for the rendered lane
        /// strips, including the rounded cap. A strip is the convex hull of
        /// its lens start and cap tip, so bounding those two curves also bounds
        /// every mesh vertex and triangle between them. The lateral envelope
        /// includes negative Spread, where capped lanes can converge across
        /// the beam axis past the focus.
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

            float farthestAlong = Range + CapDepth;
            float minimumAlongX = Math.Min(ForwardX * LensForward, ForwardX * farthestAlong);
            float maximumAlongX = Math.Max(ForwardX * LensForward, ForwardX * farthestAlong);
            float minimumAlongZ = Math.Min(ForwardZ * LensForward, ForwardZ * farthestAlong);
            float maximumAlongZ = Math.Max(ForwardZ * LensForward, ForwardZ * farthestAlong);

            // At a cap tip, the lateral coordinate is
            // lane * (CapDepth + CapDepth * sqrt(1-lane^2) * Spread).
            // This simple envelope remains valid for either sign of Spread.
            float lateralHalfSpan = Math.Max(LensHalfWidth, CapDepth * (1f + Math.Abs(Spread))) + 0.0001f;
            float lateralX = Math.Abs(RightX) * lateralHalfSpan;
            float lateralZ = Math.Abs(RightZ) * lateralHalfSpan;
            minX = centerX + minimumAlongX - lateralX;
            maxX = centerX + maximumAlongX + lateralX;
            minZ = centerZ + minimumAlongZ - lateralZ;
            maxZ = centerZ + maximumAlongZ + lateralZ;
        }

        /// <summary>
        /// Return a conservative, tight minor-axis interval for one forward
        /// step on the dominant grid axis. Every covered cell center lies in
        /// one of these intervals; TryGetLane remains the exact final test.
        /// </summary>
        internal void GetScanRowBounds(int forwardStep, out bool xMajor, out int relativeMajor,
            out int minimumRelativeMinor, out int maximumRelativeMinor)
        {
            xMajor = ScanXMajor;
            relativeMajor = forwardStep * ScanMajorSign;
            float centerMinor = forwardStep * ScanMinorComponent / ScanMajorMagnitude;
            minimumRelativeMinor = (int)Math.Floor(centerMinor - ScanMinorHalfSpan);
            maximumRelativeMinor = (int)Math.Ceiling(centerMinor + ScanMinorHalfSpan);
        }

        internal bool IsPotentialBlockerCell(int relativeX, int relativeZ)
        {
            if (!IsValid) return false;
            float along = relativeX * ForwardX + relativeZ * ForwardZ;
            float across = relativeX * RightX + relativeZ * RightZ;
            float slope = CapDepth / Range;
            return along >= -1f && Math.Abs(across) <= Math.Max(0f, along) * slope + 1f;
        }

        /// <summary>Return the physical lane and forward depth for a point center-relative to the building.</summary>
        internal bool TryGetLane(float relativeX, float relativeZ, out float lane, out float depth)
        {
            lane = 0f;
            depth = 0f;
            if (!IsValid || relativeX * relativeX + relativeZ * relativeZ > Range * Range + RangeTolerance)
                return false;

            float forwardDepth = relativeX * ForwardX + relativeZ * ForwardZ;
            depth = forwardDepth - LensForward;
            if (depth < -LaneTolerance || depth > BodyLength + LaneTolerance) return false;
            if (depth < 0f) depth = 0f;

            float halfWidth = LensHalfWidth + depth * Spread;
            if (halfWidth <= 0.00001f) return false;
            float lateral = relativeX * RightX + relativeZ * RightZ;
            lane = lateral / halfWidth;
            return Math.Abs(lane) <= 1f + LaneTolerance;
        }

        /// <summary>
        /// Resolve the ray from the finite lens to a cell center. The returned
        /// offsets are relative to the building center for BeamGrid.Trace.
        /// </summary>
        internal bool TryGetSampleRay(int cellX, int cellZ, out float lane, out float depth,
            out float rayX, out float rayZ, out float rayLength, out float offsetX, out float offsetZ)
        {
            lane = depth = rayX = rayZ = rayLength = offsetX = offsetZ = 0f;
            float relativeX = cellX - OriginX;
            float relativeZ = cellZ - OriginZ;
            if (!TryGetLane(relativeX, relativeZ, out lane, out depth)) return false;

            return GetSampleRay(relativeX, relativeZ, lane,
                out rayX, out rayZ, out rayLength, out offsetX, out offsetZ);
        }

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
