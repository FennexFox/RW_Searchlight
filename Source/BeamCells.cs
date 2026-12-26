using System;
using System.Collections.Generic;

namespace DirectedSearchlights
{
    // How a map cell treats the light of a lamp taller than a wall.
    internal enum BeamCell : byte
    {
        Open,
        // Shades like a wall once the light has to pass over a wall to get here.
        Roofed,
        // A wall, closed door or other full-height building. It shades the ground behind it.
        Wall,
        // Natural rock or the edge of the map. Light goes no farther.
        Solid
    }

    // A stretch of a ray where a tower's light does not reach the ground.
    internal readonly struct DarkRun
    {
        internal readonly float Start, End;
        // No light passes overhead either, because of a roof or rock. These lie within the other runs.
        internal readonly bool Covered;

        internal DarkRun(float start, float end, bool covered)
        {
            Start = start;
            End = end;
            Covered = covered;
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

        /// <summary>Starts over with cells that no light passes. Set the ones the beam can touch.</summary>
        internal void Reset(int newMinX, int newMinZ, int newWidth, int newHeight)
        {
            minX = newMinX;
            minZ = newMinZ;
            width = newWidth;
            height = newHeight;
            if (cells.Length < width * height) cells = new BeamCell[width * height];
            Array.Fill(cells, BeamCell.Solid, 0, width * height);
        }

        internal void Set(int x, int z, BeamCell cell)
        {
            x -= minX;
            z -= minZ;
            if (x >= 0 && z >= 0 && x < width && z < height) cells[z * width + x] = cell;
        }

        private BeamCell Get(int x, int z)
        {
            x -= minX;
            z -= minZ;
            return x < 0 || z < 0 || x >= width || z >= height ? BeamCell.Solid : cells[z * width + x];
        }
    }
}
