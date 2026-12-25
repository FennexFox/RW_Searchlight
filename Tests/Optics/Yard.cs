using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightOpticsHarness
{
    /// <summary>
    /// A cleared field with one powered lamp and a hostile standing still at its aim cell. A check is a sequence of waits
    /// in ticks. Zero waits for the next tick. A longer wait also lets the glow grid refresh, which happens once a frame.
    /// </summary>
    public abstract class Yard : GameComponent
    {
        private const string ResultArgument = "ds-optics-result", CaseArgument = "ds-optics-case";
        private IEnumerator<int> run;
        private int nextTick, nextFrame;
        private bool finished;

        protected Map Map;
        protected IntVec3 Origin;
        protected Building_Searchlight Lamp;
        protected Thing PowerCell;
        protected Pawn Target;
        protected readonly List<Pawn> Held = new List<Pawn>();

        internal static bool Selected(string name) =>
            (GenCommandLine.TryGetCommandLineArg(CaseArgument, out string selected) ? selected : "optics") == name;

        protected abstract string CaseName { get; }
        protected abstract IEnumerator<int> Run();

        public override void StartedNewGame()
        {
            if (!Selected(CaseName)) return;
            Write("created; assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D"));
            DebugSettings.enableStoryteller = false;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
        }

        public override void GameComponentTick()
        {
            if (finished || !Selected(CaseName) || Find.CurrentMap == null) return;
            try
            {
                foreach (Pawn pawn in Held) Hold(pawn);
                if (Tick < nextTick || Time.frameCount < nextFrame) return;
                run ??= Run();
                if (!run.MoveNext()) { Finish(true); return; }
                nextTick = Tick + Math.Max(1, run.Current);
                nextFrame = run.Current > 0 ? Time.frameCount + 4 : 0;
            }
            catch (Exception exception) { Write("FAIL " + exception); Finish(false); }
        }

        // Simulates ahead of the game's speed, which drops to normal during a fight, until the check waits for a frame.
        public override void GameComponentUpdate()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!finished && run != null && (Tick < nextTick || nextFrame == 0) && clock.ElapsedMilliseconds < 30)
                Find.TickManager.DoSingleTick();
        }

        protected static int Tick => Find.TickManager.TicksGame;

        protected void Build(int distance)
        {
            Map = Find.CurrentMap;
            Origin = Map.Center + new IntVec3(-distance / 2, 0, 0);
            foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned.ToArray()) pawn.Destroy(DestroyMode.Vanish);
            foreach (IntVec3 cell in CellRect.FromLimits(Origin.x - 12, Origin.z - 20, Origin.x + 2 * distance + 12, Origin.z + 20).ClipInsideMap(Map))
            {
                Map.roofGrid.SetRoof(cell, null);
                if (cell.Fogged(Map)) Map.fogGrid.Unfog(cell);
                foreach (Thing thing in cell.GetThingList(Map).ToArray())
                    if (thing is Plant || thing is Building || thing.def.category == ThingCategory.Item || thing.TryGetComp<CompGlower>() != null)
                        if (thing.def.destroyable) thing.Destroy(DestroyMode.Vanish);
                Map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
            }
            Lamp = SpawnLamp(Origin);
            Power(true);
            Lamp.SetMode(SearchlightMode.Fixed);
            Lamp.SetAimCell(East(distance));
            Target = SpawnPawn(DefDatabase<PawnKindDef>.GetNamed("Pirate"), Faction.OfAncientsHostile, East(distance));
            Check(Target.HostileTo(Faction.OfPlayer), "the pirate is hostile");
        }

        protected Building_Searchlight SpawnLamp(IntVec3 cell)
        {
            var lamp = (Building_Searchlight)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("DS_SearchlightTurret"), cell, Map);
            lamp.SetFaction(Faction.OfPlayer);
            return lamp;
        }

        protected void Power(bool on)
        {
            if (on) PowerCell = GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("VanometricPowerCell"), Origin + IntVec3.West, Map);
            else PowerCell.Destroy(DestroyMode.Vanish);
        }

        protected IntVec3 East(int x, int z = 0) => Origin + new IntVec3(x, 0, z);

        /// <summary>A pawn without traits, apparel or weapon, so that only the light changes its suppressability.</summary>
        protected Pawn SpawnPawn(PawnKindDef kind, Faction faction, IntVec3 cell)
        {
            Pawn pawn;
            do pawn = PawnGenerator.GeneratePawn(kind, faction);
            while (pawn.WorkTagIsDisabled(WorkTags.Violent) || !pawn.DevelopmentalStage.Adult() || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation));
            pawn.apparel.DestroyAll();
            pawn.equipment.DestroyAllEquipment();
            pawn.inventory.DestroyAll();
            pawn.health.RemoveAllHediffs();
            foreach (Trait trait in pawn.story.traits.allTraits.ToArray()) pawn.story.traits.RemoveTrait(trait);
            GenSpawn.Spawn(pawn, cell, Map);
            if (pawn.drafter != null) pawn.drafter.Drafted = true;
            Held.Add(pawn);
            return pawn;
        }

        // Combat Extended's hunkering is left alone.
        private static void Hold(Pawn pawn)
        {
            if (!pawn.Spawned) return;
            if (pawn.CurJobDef == JobDefOf.Wait || pawn.CurJobDef?.defName == "HunkerDown") return;
            Job wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 1000000;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
            pawn.pather.StopDead();
        }

        /// <summary>Moves the clock forward to an hour whose sun glow stays in the range for the given time, in clear weather.</summary>
        protected void SetSun(float lowest, float highest, int ticks = 0)
        {
            const int Step = 250;
            bool Fits(int tick) => GenCelestial.CelestialSunGlow(Map, tick) is float sun && sun >= lowest && sun <= highest;
            int skipped = 0;
            while (!(Fits(Find.TickManager.TicksAbs + skipped) && Fits(Find.TickManager.TicksAbs + skipped + ticks / 2) &&
                Fits(Find.TickManager.TicksAbs + skipped + ticks)))
            {
                skipped += Step;
                Check(skipped < 60 * GenDate.TicksPerDay, $"the map has a time with sun glow from {lowest} to {highest}");
            }
            if (skipped > 0) Find.TickManager.DebugSetTicksGame(Tick + skipped);
            Map.weatherManager.TransitionTo(WeatherDefOf.Clear);
            Map.weatherManager.curWeatherAge = (int)WeatherManager.TransitionTicks;
        }

        protected float Glow(IntVec3 cell) => Map.glowGrid.GroundGlowAt(cell);

        protected static ThingComp SuppressionOf(Pawn pawn) =>
            pawn.AllComps.Single(comp => comp.GetType().FullName == "CombatExtended.CompSuppressable");

        protected static SearchlightSettings Settings => LoadedModManager.GetMod<SearchlightsMod>().GetSettings<SearchlightSettings>();
        protected static readonly FieldInfo EnabledField = AccessTools.Field(typeof(SearchlightSettings), "litPawnsEasierToSuppress");
        protected static readonly FieldInfo MultiplierField = AccessTools.Field(typeof(SearchlightSettings), "suppressionMultiplier");

        protected static void Check(bool ok, string message) { if (!ok) throw new Exception("ASSERT: " + message); }

        internal static void Write(string line)
        {
            if (!GenCommandLine.TryGetCommandLineArg(ResultArgument, out string path) || string.IsNullOrEmpty(path))
                path = Path.Combine(GenFilePaths.SaveDataFolderPath, "optics-results.txt");
            File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine);
        }

        private void Finish(bool success)
        {
            finished = true;
            Write((success ? "PASS" : "FAIL") + "; ticks=" + Tick);
            Application.Quit(success ? 0 : 1);
        }
    }
}
