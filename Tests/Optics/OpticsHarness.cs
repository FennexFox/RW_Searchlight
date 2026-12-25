using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightOpticsHarness
{
    public sealed class OpticsCheck : GameComponent
    {
        private static string resultPath;
        private static int phase;
        private static int phaseTick;
        private static Building_Searchlight lamp;
        private static Pawn shooter;
        private static Pawn receiver;

        public OpticsCheck(Game game)
        {
            if (resultPath != null || !Yard.Selected("optics")) return;
            GenCommandLine.TryGetCommandLineArg("ds-optics-result", out resultPath);
            if (string.IsNullOrEmpty(resultPath)) resultPath = Path.Combine(GenFilePaths.SaveDataFolderPath, "optics-results.txt");
            Write("created; assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D"));
        }

        public override void StartedNewGame() { if (Yard.Selected("optics")) Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast; }

        public override void GameComponentTick()
        {
            if (phase == 99 || !Yard.Selected("optics") || Find.CurrentMap == null) return;
            try
            {
                if (shooter != null && shooter.Spawned) shooter.pather.StopDead();
                if (receiver != null && receiver.Spawned) receiver.pather.StopDead();
                if (phase == 0) Setup();
                else if (phase == 1 && Find.TickManager.TicksGame - phaseTick >= 120)
                {
                    Measure("unaided");
                    var def = DefDatabase<ThingDef>.GetNamed("CE_Apparel_AdvancedNightVision");
                    shooter.apparel.Wear((Apparel)ThingMaker.MakeThing(def), false);
                    Check(shooter.apparel.WornApparel.Any(a => a.def == def), "goggles equipped");
                    Next(2);
                }
                else if (phase == 2 && Find.TickManager.TicksGame - phaseTick >= 60)
                {
                    Measure("advanced-goggles");
                    MeasureMidBeam(true);
                    lamp.GetComp<CompPowerTrader>().PowerOn = false;
                    Next(3);
                }
                else if (phase == 3 && Find.TickManager.TicksGame - phaseTick >= 60)
                {
                    MeasureMidBeam(false);
                    Finish(true);
                }
            }
            catch (Exception ex) { Write("FAIL " + ex); Finish(false); }
        }

        private static void Setup()
        {
            var map = Find.CurrentMap;
            IntVec3 origin = map.Center + new IntVec3(-20, 0, 0);
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 25; x++)
            {
                IntVec3 cell = origin + new IntVec3(x, 0, z);
                if (!cell.InBounds(map)) continue;
                map.roofGrid.SetRoof(cell, null);
                // Generated plants and chunks would cast shadows that dim the light on the receiver.
                foreach (Thing thing in cell.GetThingList(map).ToList())
                    if (thing.def.passability == Traversability.Impassable || thing.TryGetComp<CompGlower>() != null ||
                        thing is Plant || (thing.def.category == ThingCategory.Item && thing.BaseBlockChance() > 0f))
                        thing.Destroy(DestroyMode.Vanish);
            }
            lamp = (Building_Searchlight)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("DS_SearchlightTurret"), origin, map);
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            lamp.SetMode(SearchlightMode.Fixed);
            lamp.SetAimCell(origin + new IntVec3(15, 0, 0));
            shooter = SpawnColonist(origin + new IntVec3(-3, 0, 0));
            // Only a cell with a pawn gets light, so one stands at the aim cell.
            receiver = SpawnColonist(origin + new IntVec3(15, 0, 0));
            for (int i = 0; i < 24 && GenLocalDate.HourOfDay(map) != 1; i++)
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 2500);
            Write("setup; lamp=" + lamp.Position + "; shooter=" + shooter.Position + "; hour=" + GenLocalDate.HourOfDay(map) + "; skyGlow=" + map.skyManager.CurSkyGlow);
            Next(1);
        }

        private static Pawn SpawnColonist(IntVec3 cell)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(pawn, cell, Find.CurrentMap);
            pawn.drafter.Drafted = true;
            pawn.jobs.StopAll();
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait), JobCondition.InterruptForced);
            return pawn;
        }

        private static IDictionary Published() => (IDictionary)typeof(Building_Searchlight).Assembly
            .GetType("DirectedSearchlights.LightingIntegration", true)
            .GetMethod("CellMaximums", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { lamp.Map });

        private static int ReceiverIntensity()
        {
            object value = Published()[lamp.Map.cellIndices.CellToIndex(receiver.Position)];
            return value == null ? 0 : Convert.ToInt32(value);
        }

        private static void MeasureMidBeam(bool operating)
        {
            var cell = lamp.Position + new IntVec3(7, 0, 0);
            Check(lamp.IsOperating == operating, "mid-beam power state");
            float lit = lamp.Map.glowGrid.GroundGlowAt(receiver.Position, ignoreSky: true);
            if (operating)
                Check(Mathf.Abs(lamp.AimRange - 15f) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(lamp.AimHeading, 90f)) < 0.01f &&
                    ReceiverIntensity() > 0 && lit > 0.001f, "the settled 15-cell aim lights the pawn at the aim cell");
            else Check(Published().Count == 0 && lit < 0.001f, "power off clears the light on the pawn");
            float ground = lamp.Map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
            Write("mid-beam; power=" + (operating ? "ON" : "OFF") + "; distance=7; cell=" + cell + "; groundGlow=" + ground);
        }

        private static void Measure(string label)
        {
            var map = Find.CurrentMap;
            var assembly = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "CombatExtended");
            var trackerType = assembly.GetType("CombatExtended.LightingTracker");
            var tracker = map.GetComponent(trackerType);
            var combatGlow = trackerType.GetMethod("CombatGlowAtFor");
            var shift = assembly.GetType("CombatExtended.CE_Utility").GetMethod("GetLightingShift");
            IntVec3 spot = lamp.Position + new IntVec3(15, 0, 0);
            Check(lamp.IsOperating && receiver.Position == spot && ReceiverIntensity() > 0 &&
                map.glowGrid.GroundGlowAt(spot, ignoreSky: true) > 0.001f, "single lamp illuminates the pawn at the aim cell");
            Check(map.listerThings.AllThings.Count(t => t.def.defName == "DS_SearchlightTurret" || t.def.defName == "DS_SearchlightTower") == 1, "exactly one searchlight");
            Write(label + "; tick=" + Find.TickManager.TicksGame + "; spot=" + spot + "; intensity=" + ReceiverIntensity() + "; publishedCells=" + Published().Count + "; skyGlow=" + map.skyManager.CurSkyGlow + "; goggles=" + string.Join(",", shooter.apparel.WornApparel.Select(a => a.def.defName).ToArray()));
            for (int d = 0; d <= 3; d++)
            {
                IntVec3 cell = spot + new IntVec3(d, 0, 0);
                float ground = map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
                float ce = Convert.ToSingle(combatGlow.Invoke(tracker, new object[] { shooter.Position, cell }));
                float penalty = Convert.ToSingle(shift.Invoke(null, new object[] { shooter, ce }));
                Write(label + "; offset=" + d + "; cell=" + cell + "; groundGlow=" + ground + "; combatGlow=" + ce + "; lightingShift=" + penalty);
            }
            for (int d = 1; d <= 3; d++)
            {
                IntVec3 cell = spot + new IntVec3(d, 0, d);
                float ground = map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
                float ce = Convert.ToSingle(combatGlow.Invoke(tracker, new object[] { shooter.Position, cell }));
                float penalty = Convert.ToSingle(shift.Invoke(null, new object[] { shooter, ce }));
                Write(label + "; diagonal=" + d + "; cell=" + cell + "; groundGlow=" + ground + "; combatGlow=" + ce + "; lightingShift=" + penalty);
            }
        }

        private static void Check(bool ok, string message) { if (!ok) throw new Exception("ASSERT: " + message); }
        private static void Next(int next) { phase = next; phaseTick = Find.TickManager.TicksGame; }
        private static void Write(string line)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(resultPath));
            File.AppendAllText(resultPath, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine);
            Log.Message("SearchlightOpticsHarness: " + line);
        }
        private static void Finish(bool success)
        {
            phase = 99;
            Write((success ? "PASS" : "FAIL") + "; ticks=" + Find.TickManager.TicksGame);
            Application.Quit(success ? 0 : 1);
        }
    }
}
