using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    // Lights each pawn by how far it reaches into one beam, from the head down. A stencil bit
    // confines it to pixels that show a pawn, so nothing in the game's pawn drawing is changed. Where pawns overlap,
    // each keeps its light off the others.
    internal sealed class PawnLight : IDisposable
    {
        private static readonly int PawnId = Shader.PropertyToID("_Pawn");
        private static readonly int BodyId = Shader.PropertyToID("_Body");
        // How far to each side the light that reaches a pawn is averaged, so that shadows cross it gradually.
        private const float SampleOffset = 0.3f;
        // Where a person's feet and head are drawn, from the middle of the cell.
        internal const float FeetOffset = -0.5f, PersonHeight = 1.2f, PersonHalfWidth = 0.38f;
        // The same as in the shader.
        private const float SideFade = 0.25f;
        // The share of an animal's picture that its body fills.
        private const float PictureShare = 0.85f;
        // How many pawns around one the shader can keep its light off, and how far away their middle can be.
        private const int MaxOthers = 4;
        private const float OtherRange = 4f;
        private static readonly int[] OtherIds =
        {
            Shader.PropertyToID("_Other0"), Shader.PropertyToID("_Other1"), Shader.PropertyToID("_Other2"), Shader.PropertyToID("_Other3")
        };
        private static Material mark;

        private readonly BeamField beam;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private Material material;
        private readonly Vector4[] others = new Vector4[MaxOthers];
        private readonly float[] otherDistances = new float[MaxOthers];
        private int otherCount;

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
                if (!IsSeen(map, pawn)) continue;
                float share = 0.25f * (beam.ShareReaching(x - SampleOffset, z, pawn) + beam.ShareReaching(x + SampleOffset, z, pawn) +
                    beam.ShareReaching(x, z - SampleOffset, pawn) + beam.ShareReaching(x, z + SampleOffset, pawn));
                if (share <= 0f) continue;
                Outline body = OutlineOf(pawns[i]);
                FindOthers(map, pawns, i, body);
                DrawOn(body, lane, depth, height, share);
            }
        }

        private void DrawOn(in Outline body, float lane, float depth, float height, float share)
        {
            properties.SetVector(PawnId, new Vector4(lane, depth, body.Bottom, body.Top - body.Bottom));
            properties.SetVector(BodyId, new Vector4(height, share, body.Lying ? 1f : 0f, body.HalfWidth));
            for (int i = 0; i < MaxOthers; i++) properties.SetVector(OtherIds[i], i < otherCount ? others[i] : Vector4.zero);
            float bottom = body.Bottom - (body.Lying ? SideFade : 0.1f), top = body.Top + (body.Lying ? SideFade : 0.3f);
            // Halfway between the highest layer below pawns and the lowest one with pawns.
            float altitude = 0.5f * (AltitudeLayer.ItemImportant.AltitudeFor() + AltitudeLayer.LayingPawn.AltitudeFor());
            Matrix4x4 square = Matrix4x4.TRS(new Vector3(body.X, altitude, 0.5f * (bottom + top)), Quaternion.identity,
                new Vector3(2f * (body.HalfWidth + SideFade), 1f, top - bottom));
            Graphics.DrawMesh(MeshPool.plane10, square, mark, 0);
            Graphics.DrawMesh(MeshPool.plane10, square, material, 0, null, 0, properties);
        }

        // Lists the nearest pawns whose pictures this one's light could fall on. The width is negative for those behind it.
        private void FindOthers(Map map, List<DrawnPawn> pawns, int self, in Outline body)
        {
            otherCount = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                float dx = Mathf.Abs(pawns[i].X - pawns[self].X), dz = Mathf.Abs(pawns[i].Z - pawns[self].Z);
                if (i == self || dx > OtherRange || dz > OtherRange) continue;
                Pawn pawn = pawns[i].Pawn;
                if (!IsSeen(map, pawn)) continue;
                Outline other = OutlineOf(pawns[i]);
                if (Mathf.Abs(other.X - body.X) >= other.HalfWidth + body.HalfWidth + SideFade ||
                    other.Bottom >= body.Top + 0.3f || other.Top <= body.Bottom - 0.1f) continue;
                float distance = dx + dz;
                int slot = otherCount < MaxOthers ? otherCount++ : MaxOthers;
                for (; slot > 0 && otherDistances[slot - 1] > distance; slot--)
                    if (slot < MaxOthers) (others[slot], otherDistances[slot]) = (others[slot - 1], otherDistances[slot - 1]);
                if (slot == MaxOthers) continue;
                bool inFront = other.Lying != body.Lying ? body.Lying : pawns[i].Z != pawns[self].Z ? pawns[i].Z < pawns[self].Z :
                    pawn.thingIDNumber < pawns[self].Pawn.thingIDNumber;
                others[slot] = new Vector4(other.X, other.Bottom, other.Top, inFront ? other.HalfWidth : -other.HalfWidth);
                otherDistances[slot] = distance;
            }
        }

        private static bool IsSeen(Map map, Pawn pawn)
            => !pawn.Position.Fogged(map) && !pawn.IsHiddenFromPlayer() && !pawn.IsPsychologicallyInvisible();

        private static Outline OutlineOf(DrawnPawn drawn)
        {
            Pawn pawn = drawn.Pawn;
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
            if (lying)
            {
                halfWidth = Mathf.Max(halfWidth, 0.5f * tall);
                feet = -halfWidth;
                tall = 2f * halfWidth;
            }
            float z = drawn.Z + 0.5f;
            return new Outline(drawn.X + 0.5f, z + feet, z + feet + tall, halfWidth, lying);
        }

        // The box that holds a pawn's picture.
        private readonly struct Outline
        {
            internal readonly float X, Bottom, Top, HalfWidth;
            internal readonly bool Lying;

            internal Outline(float x, float bottom, float top, float halfWidth, bool lying)
            {
                X = x;
                Bottom = bottom;
                Top = top;
                HalfWidth = halfWidth;
                Lying = lying;
            }
        }
    }
}
