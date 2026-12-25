using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    internal enum Stature : byte
    {
        Standing,
        Crouching,
        Lying
    }

    /// <summary>
    /// How tall a pawn is right now. Its shadow, the light that counts for it and the light drawn on it all ask here.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class PawnStature
    {
        // A lying person in Combat Extended. Its suppressed pawns lie down too.
        private const float LyingShare = 0.3f;
        // Combat Extended's crouching: this share of the height, or as high as the cover beside the pawn, and the head above it.
        private const float CrouchingShare = 0.45f, HeadShare = 0.15f, HeadGap = 0.01f;
        // Jobs that Combat Extended does crouching, although the pawn is drawn standing. Empty without it.
        private static readonly HashSet<JobDef> CrouchingJobs = new HashSet<JobDef>();

        internal static bool KnowsCrouching => CrouchingJobs.Count > 0;

        static PawnStature()
        {
            foreach (JobDef job in DefDatabase<JobDef>.AllDefsListForReading)
            {
                if (job.modExtensions == null) continue;
                foreach (DefModExtension extension in job.modExtensions)
                    if (extension.GetType().FullName == "CombatExtended.JobDefExtensionCE" &&
                        extension.GetType().GetField("isCrouchJob", BindingFlags.Instance | BindingFlags.Public)?.GetValue(extension) is true)
                        CrouchingJobs.Add(job);
            }
        }

        internal static Stature Of(Pawn pawn)
        {
            if (pawn.GetPosture() != PawnPosture.Standing) return Stature.Lying;
            return SearchlightSettings.CrouchingCounts && CrouchingJobs.Count > 0 && pawn.RaceProps.Humanlike &&
                pawn.CurJobDef is JobDef job && CrouchingJobs.Contains(job) ? Stature.Crouching : Stature.Standing;
        }

        internal static float Height(Pawn pawn)
        {
            float standing = BeamShadowGeometry.PawnHeight(pawn.BodySize);
            switch (Of(pawn))
            {
                case Stature.Lying: return LyingShare * standing;
                case Stature.Crouching:
                    return Mathf.Min(standing, Mathf.Max(CrouchingShare * standing, CoverBeside(pawn)) + HeadGap + HeadShare * standing);
                default: return standing;
            }
        }

        private static float CoverBeside(Pawn pawn)
        {
            float height = 0f;
            if (!pawn.Spawned) return height;
            for (int i = 0; i < 8; i++)
            {
                IntVec3 cell = pawn.Position + GenAdj.AdjacentCells[i];
                Thing cover = cell.InBounds(pawn.Map) ? cell.GetCover(pawn.Map) : null;
                if (cover != null && cover.def.Fillage == FillCategory.Partial && cover.def.category != ThingCategory.Plant)
                    height = Mathf.Max(height, cover.def.fillPercent);
            }
            return height;
        }
    }
}
