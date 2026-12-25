using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    /// <summary>
    /// The mark over a newly detected pawn. It is drawn like the game's own overlays over things, above light and darkness.
    /// </summary>
    internal static class DetectionMark
    {
        private const string TexturePath = "UI/Overlays/DirectedSearchlights/DetectionMark";
        // The width of the mark in cells, and the least width in pixels of the interface when the view is zoomed out.
        private const float Size = 0.7f, MinPixels = 22f;
        private const float Gap = 0.08f;
        // How far a pawn can be outside the view while its mark is still inside.
        private const int ViewMargin = 3;
        // Pictures are measured at this size, in pixels.
        private const int MeasuredSize = 64;
        private static readonly Dictionary<Texture, Rect> Outlines = new Dictionary<Texture, Rect>();
        private static Material material;

        internal static void Draw(Pawn pawn)
        {
            CameraDriver camera = Find.CameraDriver;
            if (!camera.CurrentViewRect.ExpandedBy(ViewMargin).Contains(pawn.Position)) return;
            if (material == null) material = MaterialPool.MatFrom(TexturePath, ShaderDatabase.MetaOverlay);

            float size = Mathf.Max(Size, MinPixels / camera.CellSizePixels);
            Vector3 position = pawn.DrawPos;
            position.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            // The tip stays at the head while the mark grows.
            position.z += TopOf(pawn) + Gap + 0.5f * size;
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(position, Quaternion.identity, new Vector3(size, 1f, size)), material, 0);
        }

        // How far the pawn's picture reaches above the point it is drawn at, as it is turned now.
        private static float TopOf(Pawn pawn)
        {
            Rect body = BodyOf(pawn);
            float angle = pawn.Drawer.renderer.BodyAngle(PawnRenderFlags.None) * Mathf.Deg2Rad;
            float up = Mathf.Cos(angle), across = -Mathf.Sin(angle);
            return Mathf.Max(up * body.yMin, up * body.yMax) + Mathf.Max(across * body.xMin, across * body.xMax);
        }

        // The box around the pawn's picture before it is turned, from the point the pawn is drawn at.
        private static Rect BodyOf(Pawn pawn)
        {
            if (pawn.RaceProps.Humanlike)
            {
                float scale = Mathf.Sqrt(pawn.ageTracker.CurLifeStage.bodySizeFactor);
                return new Rect(-PawnLight.PersonHalfWidth, PawnLight.FeetOffset * scale,
                    2f * PawnLight.PersonHalfWidth, PawnLight.PersonHeight * scale);
            }

            PawnRenderer renderer = pawn.Drawer.renderer;
            Graphic graphic = renderer.BodyGraphic;
            Rot4 facing = pawn.GetPosture() == PawnPosture.Standing ? pawn.Rotation : renderer.LayingFacing();
            Texture picture = graphic?.MatAt(facing).mainTexture;
            if (picture == null) return new Rect(-0.5f, -0.5f, 1f, 1f);
            if (!Outlines.TryGetValue(picture, out Rect outline)) Outlines.Add(picture, outline = Measure(picture));
            Vector2 drawn = graphic.drawSize;
            return new Rect(outline.x * drawn.x, outline.y * drawn.y, outline.width * drawn.x, outline.height * drawn.y);
        }

        // The part of an animal's or mechanoid's picture that it fills, from its middle. The empty edge differs a lot
        // between kinds and directions, and the picture itself can only be read on the graphics card.
        private static Rect Measure(Texture picture)
        {
            RenderTexture target = RenderTexture.GetTemporary(MeasuredSize, MeasuredSize, 0), previous = RenderTexture.active;
            var copy = new Texture2D(MeasuredSize, MeasuredSize, TextureFormat.RGBA32, false);
            Graphics.Blit(picture, target);
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(0f, 0f, MeasuredSize, MeasuredSize), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Color32[] pixels = copy.GetPixels32();
            Object.Destroy(copy);

            int left = MeasuredSize, right = 0, bottom = MeasuredSize, top = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 128) continue;
                int x = i % MeasuredSize, y = i / MeasuredSize;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x + 1);
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y + 1);
            }
            if (right == 0) return new Rect(-0.5f, -0.5f, 1f, 1f);
            const float share = 1f / MeasuredSize;
            return new Rect(left * share - 0.5f, bottom * share - 0.5f, (right - left) * share, (top - bottom) * share);
        }
    }
}
