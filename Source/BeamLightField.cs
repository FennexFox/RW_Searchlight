using System;

namespace DirectedSearchlights
{
    /// <summary>How bright the game counts what the cone of a lamp reaches.</summary>
    internal static class BeamLightField
    {
        internal const byte DefaultFocusCenterIntensity = 36;
        private const float ReferenceWidth = 4f;
        private const float WidthAttenuationScale = 6f;
        private const float EdgeMinimum = 0.2f;
        private const float EdgeTolerance = 0.0001f;
        private const float EdgeVariation = 1f - EdgeMinimum;

        /// <summary>
        /// Raw grayscale RGB, or zero outside the cone. At a four-cell focus the aim point is calibrated to byte 36.
        /// A wider beam is dimmer, and the edge of the cone has a fifth of the brightness on its axis. Something tall
        /// that is only partly in the light gets that part of the brightness.
        /// </summary>
        internal static byte IntensityAt(BeamPose pose, float lane, float depth, float height = 0f)
        {
            float share = pose.ConeShare(lane, depth, height);
            if (share > 1f + EdgeTolerance) return 0;
            share = Math.Min(1f, share);
            float width = pose.WidthAtDepth(depth);
            float reference = 1f + Square(ReferenceWidth / WidthAttenuationScale);
            float widthFactor = reference / (1f + Square(width / WidthAttenuationScale));
            float edgeFactor = EdgeMinimum + EdgeVariation * (1f - share * share);
            float intensity = DefaultFocusCenterIntensity * widthFactor * edgeFactor * pose.Falloff(depth);
            if (height > 0f) intensity *= pose.LitPart(lane, depth, height);
            int rounded = (int)Math.Floor(intensity + 0.5f);
            return (byte)Math.Max(0, Math.Min(255, rounded));
        }

        private static float Square(float value) => value * value;
    }
}
