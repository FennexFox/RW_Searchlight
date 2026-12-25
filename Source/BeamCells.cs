using System;
using System.Collections.Generic;

namespace DirectedSearchlights
{
    // How a map cell treats the light of a lamp taller than a wall.
    internal enum BeamCell : byte
    {
        Open,
        // Dark once the light has to pass over a wall to get here.
        Roofed,
        // A wall, closed door or other full-height building. It shades the ground behind it.
        Wall,
        // Natural rock or the edge of the map. Light goes no farther.
        Solid
    }

    // Where the ground along a ray turns dark or lit again.
    internal readonly struct LightEdge
    {
        internal readonly float Distance;
        internal readonly bool Lit;
        // The cell face that sets this edge, relative to the center of the lamp's cell.
        private readonly bool faceAcrossX;
        private readonly float face;
        // The edge is the end of the shadow of a wall whose far side is that face.
        private readonly bool shadowEnd;

        internal LightEdge(float distance, bool lit, bool faceAcrossX, float face, bool shadowEnd)
        {
            Distance = distance;
            Lit = lit;
            this.faceAcrossX = faceAcrossX;
            this.face = face;
            this.shadowEnd = shadowEnd;
        }

        internal LightEdge At(float distance) => new LightEdge(distance, Lit, faceAcrossX, face, shadowEnd);

        // Depth of the same edge on another lane. Infinite where that lane never meets the face.
        internal float DepthOn(BeamPose pose, float lane, float wallShadowScale)
        {
            pose.GetLaneRay(lane, out float startX, out float startZ, out float rateX, out float rateZ);
            float depth = faceAcrossX ? (face - startX) / rateX : (face - startZ) / rateZ;
            if (!(depth >= 0f)) return float.PositiveInfinity;
            return shadowEnd ? BeamShadowGeometry.ShadowEnd(depth, wallShadowScale) : depth;
        }
    }

    // The cells under one beam, copied so that a mesh uses the same ones throughout.
    internal sealed class BeamCells
    {
        private int minX, minZ, width, height;
        private BeamCell[] cells = Array.Empty<BeamCell>();

        internal readonly Func<int, int, BeamCell> At;

        internal BeamCells() => At = Get;

        internal void Fill(int newMinX, int newMinZ, int newWidth, int newHeight, Func<int, int, BeamCell> source)
        {
            minX = newMinX;
            minZ = newMinZ;
            width = newWidth;
            height = newHeight;
            if (cells.Length < width * height) cells = new BeamCell[width * height];
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
                cells[z * width + x] = source(minX + x, minZ + z);
        }

        private BeamCell Get(int x, int z)
        {
            x -= minX;
            z -= minZ;
            return x < 0 || z < 0 || x >= width || z >= height ? BeamCell.Solid : cells[z * width + x];
        }

        // Between these lanes every ray meets the same cell faces. A straight edge needs no lane of its own.
        internal void AddCornerLanes(BeamPose pose, List<float> lanes)
        {
            for (int z = 1; z < height; z++)
            for (int x = 1; x < width; x++)
            {
                int index = z * width + x;
                BeamCell upperRight = cells[index], upperLeft = cells[index - 1];
                BeamCell lowerRight = cells[index - width], lowerLeft = cells[index - width - 1];
                if ((upperRight == upperLeft && lowerRight == lowerLeft) ||
                    (upperRight == lowerRight && upperLeft == lowerLeft)) continue;
                BeamShadowGeometry.AddCornerLane(pose, minX + x - 0.5f - pose.OriginX, minZ + z - 0.5f - pose.OriginZ, lanes);
            }
        }
    }
}
