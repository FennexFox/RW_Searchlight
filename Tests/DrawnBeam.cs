using System;
using System.Reflection;
using DirectedSearchlights;
using UnityEngine;
using Verse;

// What a lamp's renderer last sent to the graphics card, read back for a check.
internal sealed class DrawnBeam
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly BeamShadeReader reader;
    private readonly float[] texels;
    private readonly Vector4 lens, shape;

    /// <summary>The outline that is drawn with the buffer's shadows.</summary>
    internal Mesh Outline { get; }

    internal DrawnBeam(Building_Searchlight lamp)
    {
        object renderer = Field(typeof(Building_Searchlight), "beamRenderer").GetValue(lamp);
        var material = (Material)Field(renderer.GetType(), "material").GetValue(renderer);
        var buffer = (ComputeBuffer)Field(renderer.GetType(), "spanBuffer").GetValue(renderer);
        Outline = (Mesh)Field(renderer.GetType(), "mesh").GetValue(renderer);
        if (material == null || buffer == null || Outline == null) throw new InvalidOperationException("The beam was not drawn yet.");
        texels = new float[BeamShadeReader.Lanes * BeamShadeReader.MaxSpans * 4];
        if (buffer.count * buffer.stride != texels.Length * sizeof(float))
            throw new InvalidOperationException($"The buffer holds {buffer.count} spans.");
        buffer.GetData(texels);
        lens = material.GetVector("_Lens");
        shape = material.GetVector("_Shape");
        Vector4 cone = material.GetVector("_Cone");
        reader = new BeamShadeReader(texels, shape.x, shape.y, shape.z, shape.w, cone.x, cone.y, cone.z);
    }

    private static FieldInfo Field(Type type, string name) => type.GetField(name, InstanceFields) ??
        throw new MissingFieldException(type.Name, name);

    /// <summary>Brightness drawn on the ground at a cell's center. Zero outside the beam.</summary>
    internal float GroundLight(IntVec3 cell) => reader.GroundLight(cell.x + 0.5f - lens.x, cell.z + 0.5f - lens.y, lens.z, lens.w);

    /// <summary>Share of the light left on the ground at a cell's center, and whether a soft edge is close to it.</summary>
    internal float Transmission(IntVec3 cell, out float air, out bool nearEdge)
    {
        float x = cell.x + 0.5f - lens.x, z = cell.z + 0.5f - lens.y;
        float depth = x * lens.z + z * lens.w - BeamShadeReader.LensForward;
        float halfWidth = shape.x + depth * shape.y, lane = (x * lens.w - z * lens.z) / halfWidth;
        float middle = (lane + 1f) * 0.5f * (BeamShadeReader.Lanes - 1), reach = BeamShadeReader.SoftMax * 0.5f * (BeamShadeReader.Lanes - 1) / halfWidth;
        nearEdge = false;
        float first = float.NaN;
        for (int column = Math.Max(0, (int)(middle - reach)); column <= Math.Min(BeamShadeReader.Lanes - 1, (int)(middle + reach) + 1); column++)
        {
            float left = 1f;
            for (int i = column * BeamShadeReader.MaxSpans * 4, stop = i + BeamShadeReader.MaxSpans * 4; i < stop && texels[i + 1] > 0f; i += 4)
            {
                float start = texels[i], end = texels[i + 1];
                if (texels[i + 2] <= 0f || depth <= start) continue;
                nearEdge |= depth < start + BeamShadeReader.StartRamp || Math.Abs(depth - end) < BeamShadeReader.EndFade(start, end);
                if (depth < end) left *= 1f - texels[i + 2];
            }
            if (float.IsNaN(first)) first = left;
            nearEdge |= Math.Abs(left - first) > 0.001f;
        }
        return reader.Transmission(lane, depth, out air);
    }
}
