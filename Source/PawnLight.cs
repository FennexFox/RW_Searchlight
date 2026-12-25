using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    // Lights each pawn by how far it reaches into one beam, from the head down. A stencil bit
    // confines it to the pawn's own pixels, so nothing in the game's pawn drawing is changed.
    internal sealed class PawnLight : IDisposable
    {
        private static readonly int PawnId = Shader.PropertyToID("_Pawn");
        private static readonly int BodyId = Shader.PropertyToID("_Body");
        // How far to each side the light that reaches a pawn is averaged, so that shadows cross it gradually.
        private const float SampleOffset = 0.3f;
        // Where a person's feet and head are drawn, from the middle of the cell.
        private const float FeetOffset = -0.5f, PersonHeight = 1.2f, PersonHalfWidth = 0.38f;
        // The same as in the shader.
        private const float SideFade = 0.25f;
        // The share of an animal's picture that its body fills.
        private const float PictureShare = 0.85f;
        private static Material mark;

        private readonly BeamField beam;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private Material material;

        internal PawnLight(BeamField beam) => this.beam = beam;

        /// <summary>The material that needs the same description of the beam as the beam's own.</summary>
        internal Material Material => material;

        internal bool EnsureResources()
        {
            if (material != null) return true;
            Shader light = DefDatabase<ShaderDef>.GetNamedSilentFail("DS_PawnLight")?.Shader;
            Shader marker = DefDatabase<ShaderDef>.GetNamedSilentFail("DS_PawnMark")?.Shader;
            if (light == null || marker == null) return false;
            if (mark == null) mark = new Material(marker);
            material = new Material(light);
            return true;
        }

        public void Dispose()
        {
            if (material != null) UnityEngine.Object.Destroy(material);
            material = null;
        }

        internal void Draw(Map map, BeamPose pose, List<DrawnPawn> pawns)
        {
            for (int i = 0; i < pawns.Count; i++)
            {
                float x = pawns[i].X - pose.OriginX, z = pawns[i].Z - pose.OriginZ;
                if (!pose.TryGetLane(x, z, out float lane, out float depth)) continue;
                Pawn pawn = pawns[i].Pawn;
                float height = BeamShadowField.Height(pawn);
                if (pose.ConeShare(lane, depth, height) >= BeamPose.DrawnEdge) continue;
                if (pawn.Position.Fogged(map) || pawn.IsHiddenFromPlayer() || pawn.IsPsychologicallyInvisible()) continue;
                float share = 0.25f * (beam.ShareReaching(x - SampleOffset, z, pawn) + beam.ShareReaching(x + SampleOffset, z, pawn) +
                    beam.ShareReaching(x, z - SampleOffset, pawn) + beam.ShareReaching(x, z + SampleOffset, pawn));
                if (share <= 0f) continue;
                DrawOn(pawn, pawns[i].X + 0.5f, pawns[i].Z + 0.5f, lane, depth, height, share);
            }
        }

        private void DrawOn(Pawn pawn, float x, float z, float lane, float depth, float height, float share)
        {
            bool lying = pawn.GetPosture() != PawnPosture.Standing || pawn.Crawling;
            float feet, tall, halfWidth;
            if (pawn.RaceProps.Humanlike)
            {
                float size = Mathf.Sqrt(pawn.ageTracker.CurLifeStage.bodySizeFactor);
                feet = FeetOffset * size;
                tall = PersonHeight * size;
                halfWidth = PersonHalfWidth;
            }
            else
            {
                Vector2 picture = pawn.Drawer.renderer.BodyGraphic?.drawSize ?? Vector2.one;
                tall = PictureShare * picture.y;
                feet = -0.5f * tall;
                halfWidth = 0.4f * picture.x;
            }
            // Lying down, a pawn can point in any direction.
            float bottom = z + feet - 0.1f, top = z + feet + tall + 0.3f;
            if (lying)
            {
                halfWidth = Mathf.Max(halfWidth, 0.5f * tall);
                bottom = z - halfWidth - SideFade;
                top = z + halfWidth + SideFade;
            }
            properties.SetVector(PawnId, new Vector4(lane, depth, z + feet, tall));
            properties.SetVector(BodyId, new Vector4(height, share, lying ? 1f : 0f, halfWidth));
            // Halfway between the highest layer below pawns and the lowest one with pawns.
            float altitude = 0.5f * (AltitudeLayer.ItemImportant.AltitudeFor() + AltitudeLayer.LayingPawn.AltitudeFor());
            Matrix4x4 square = Matrix4x4.TRS(new Vector3(x, altitude, 0.5f * (bottom + top)), Quaternion.identity,
                new Vector3(2f * (halfWidth + SideFade), 1f, top - bottom));
            Graphics.DrawMesh(MeshPool.plane10, square, mark, 0);
            Graphics.DrawMesh(MeshPool.plane10, square, material, 0, null, 0, properties);
        }
    }
}
