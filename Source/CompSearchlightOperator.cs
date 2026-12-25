using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace DirectedSearchlights
{
    [DefOf]
    public static class SearchlightDefOf
    {
        public static ResearchProjectDef GunTurrets;

        static SearchlightDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(SearchlightDefOf));
    }

    public class CompProperties_SearchlightOperator : CompProperties_Mannable
    {
        public CompProperties_SearchlightOperator() => compClass = typeof(CompSearchlightOperator);

        // The research window lists what Gun Turrets changes. The game would translate a line in a Def by its position,
        // which other mods can shift. This runs again when the player changes the language.
        public override void ResolveReferences(ThingDef parentDef)
        {
            base.ResolveReferences(parentDef);
            List<string> unlocks = SearchlightDefOf.GunTurrets.customUnlockTexts ??= new List<string>();
            string line = "DS_ResearchUnlock".Translate();
            if (!unlocks.Contains(line)) unlocks.Add(line);
        }
    }

    /// <summary>
    /// The operator's place at a searchlight, until Gun Turrets is researched. It must stay a subclass: hostile pawns
    /// look for turrets to man by the exact type CompMannable, and the game then casts what they find to Building_TurretGun.
    /// </summary>
    public class CompSearchlightOperator : CompMannable
    {
        internal static bool Needed => !SearchlightDefOf.GunTurrets.IsFinished;

        public override void CompTick()
        {
            base.CompTick();
            if (Needed) return;
            // The game's job has no end of its own. The pawn counts as manning for one tick after it, so check the job too.
            Pawn pawn = ManningPawn;
            if (pawn?.CurJobDef == JobDefOf.ManTurret && pawn.CurJob.targetA.Thing == parent)
                pawn.jobs.EndCurrentJob(JobCondition.Succeeded);
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn) =>
            Needed ? base.CompFloatMenuOptions(pawn) : Enumerable.Empty<FloatMenuOption>();

        public override string CompInspectStringExtra() =>
            parent.Spawned && Needed && !MannedNow && ((Building_Searchlight)parent).ScansForEnemies
                ? "DS_NeedsOperator".Translate() : null;

        // The game does not save who mans a building. Without this, a loaded light drops its target before the pawn's next tick.
        public override void PostExposeData()
        {
            base.PostExposeData();
            Pawn pawn = Scribe.mode == LoadSaveMode.Saving ? ManningPawn : null;
            Scribe_References.Look(ref pawn, "searchlightOperator");
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && pawn != null) ManForATick(pawn);
        }
    }
}
