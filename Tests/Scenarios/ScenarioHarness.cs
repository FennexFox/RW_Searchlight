using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightScenarioHarness
{
    // Loaded only in the isolated test profile created by Run-Scenarios.ps1.
    public sealed partial class ScenarioCheck : GameComponent
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly List<Building_Searchlight> lamps = new List<Building_Searchlight>();
        private static readonly List<Thing> blockers = new List<Thing>();
        private static readonly List<Pawn> probes = new List<Pawn>();
        private const int DoorBeamStep = 18;
        private const int TowerRoofedStep = 19;
        private static Pawn probe;
        private static Pawn shadedProbe;
        private static string resultPath;
        private static int step;
        private static int stepTick;
        private static IntVec3 origin;
        private static Building_Searchlight turret;
        private static Building_Searchlight tower;
        private static Pawn target;
        private static Building_Door door;
        private static long zeroStart;
        private static long zeroElapsed;
        private static long tenStart;
        private static float automaticHeadingStart;

        public ScenarioCheck(Game game)
        {
            if (resultPath != null) return;
            GenCommandLine.TryGetCommandLineArg("ds-scenario-result", out resultPath);
            if (string.IsNullOrEmpty(resultPath))
                resultPath = Path.Combine(GenFilePaths.SaveDataFolderPath, "scenario-results.txt");
            Write("created; game=" + VersionControl.CurrentVersionString +
                "; assembly=" + typeof(Building_Searchlight).Assembly.GetName().Version +
                "; assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D"));
        }

        public override void StartedNewGame()
        {
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            Write("new-game; map=" + Find.CurrentMap.Size);
        }

        public override void GameComponentTick()
        {
            if (step == 99 || Find.CurrentMap == null) return;
            try
            {
                // Keep the hostile pawn at a reproducible cell while the map and AI tick normally.
                if (target != null && target.Spawned && (step != TrackingStep || trackingPhase != TrackingPhase.FollowPawn))
                    target.pather.StopDead();
                int age = Find.TickManager.TicksGame - stepTick;
                switch (step)
                {
                    case 0: Setup(); break;
                    case 1: if (age >= 90) Fixed(); break;
                    case 2: if (age >= 90) Sweep(); break;
                    case 3: if (age >= 30) OutsideRange(); break;
                    case 4: if (age >= 90) InsideRange(); break;
                    case 5: if (age >= 90) LeaveRange(); break;
                    case 6: if (age >= 90) Wall(); break;
                    case 7: if (age >= 90) ClosedDoor(); break;
                    case 8: if (age >= 90) OpenDoor(); break;
                    case 9: if (age >= 35) TargetRoof(); break;
                    case 10: if (age >= 100) TowerRoof(); break;
                    case DoorBeamStep: if (age >= 100) DoorBeam(); break;
                    case TowerRoofedStep: if (age >= 30) TowerRoofed(); break;
                    case 11: if (age >= 180) ZeroLamps(); break;
                    case 12: if (age >= 180) TenLamps(); break;
                    case TrackingStep: TickTracking(age); break;
                    case SweepApiStep: if (age >= 1) TickSweepApi(age); break;
                    case EnemyStandbyStep: TickEnemyStandby(age); break;
                    case SolarStep: TickSolar(age); break;
                    case PlacementStep: TickPlacement(age); break;
                    case OperatorStep: TickOperator(age); break;
                    case NightOnlyStep: if (age >= 90) TickNightOnly(age); break;
                }
            }
            catch (Exception ex) { Fail("step=" + step + "; " + ex); }
        }

        private static void Setup()
        {
            Map map = Find.CurrentMap;
            origin = new IntVec3(Math.Max(25, Math.Min(map.Size.x - 75, map.Center.x - 55)), 0, map.Center.z);
            List<Pawn> ambientPawns = map.mapPawns.AllPawnsSpawned.ToList();
            foreach (Pawn pawn in ambientPawns)
                pawn.DeSpawn();
            for (int z = -12; z <= 12; z++)
            for (int x = -2; x <= 62; x++)
            {
                IntVec3 c = origin + new IntVec3(x, 0, z);
                if (!c.InBounds(map)) continue;
                map.roofGrid.SetRoof(c, null);
                // Cover would cast shadows that dim the light on the fixture pawns.
                foreach (Thing thing in c.GetThingList(map).ToList())
                    if (thing.def.passability == Traversability.Impassable || thing.BaseBlockChance() > 0f)
                        thing.Destroy(DestroyMode.Vanish);
            }
            GenCommandLine.TryGetCommandLineArg("ds-scenario-phase", out string phase);
            if (phase == "operator")
            {
                RunOperator(OperatorChecks());
                return;
            }
            // Without this research a light needs an operator to track.
            Find.ResearchManager.FinishProject(GunTurrets, doCompletionLetter: false);
            if (phase == "solar")
            {
                BeginSolar();
                return;
            }
            if (phase == "placement")
            {
                BeginPlacement();
                return;
            }
            turret = SpawnLamp("DS_SearchlightTurret", origin);
            tower = SpawnLamp("DS_SearchlightTower", origin + new IntVec3(0, 0, 8));
            turret.SetMode(SearchlightMode.Fixed);
            turret.SetAimCell(origin + new IntVec3(20, 0, 0));
            tower.SetMode(SearchlightMode.Fixed);
            tower.SetAimCell(tower.Position + new IntVec3(20, 0, 0));
            SpawnTarget(origin + new IntVec3(12, 0, 0));
            Write("setup; origin=" + origin + "; target=" + target.Position + "; ambientPawnsDespawned=" + ambientPawns.Count +
                "; policy=" + turret.Policy + "/" + tower.Policy + "; power=" + Power(turret) + "/" + Power(tower));
            Next(1);
        }

        private static void Fixed()
        {
            Check(turret.CurrentMode == SearchlightMode.Fixed, "fixed mode");
            Check(turret.LockedTarget == null, "fixed mode never locks");
            Check(turret.AcquisitionCount == 0, "fixed mode never polls targets");
            Check(turret.IsOperating && Lit(target.Position), "fixed mode operating and illuminating");
            Write("fixed PASS; light=" + Published(target.Position) + "; acquisitions=" + turret.AcquisitionCount);
            target.DeSpawn(); target = null;
            turret.SetMode(SearchlightMode.Sweep);
            turret.SetAimCell(origin + new IntVec3(20, 0, 0));
            Next(2);
        }

        private static void Sweep()
        {
            Check(turret.CurrentMode == SearchlightMode.Sweep, "sweep mode");
            Check(turret.AcquisitionCount >= 2, "sweep acquisition cadence");
            Check(turret.LockedTarget == null, "sweep without target");
            Check(Mathf.Abs(Mathf.DeltaAngle(90f, turret.AimHeading)) > 2f, "sweep moves heading");
            Write("sweep PASS; heading=" + turret.AimHeading + "; acquisitions=" + turret.AcquisitionCount);
            turret.SetMode(SearchlightMode.Automatic);
            automaticHeadingStart = turret.AimHeading;
            SpawnTarget(origin + new IntVec3(61, 0, 0));
            Next(3);
        }

        private static void OutsideRange()
        {
            Check(target.Position.x == origin.x + 61, "61-cell target stayed in place");
            Check(turret.CurrentMode == SearchlightMode.Automatic, "automatic mode");
            Check(turret.LockedTarget == null, "61-cell target excluded");
            turret.SelectManualTarget(target);
            Check(turret.LockedTarget == null, "manual targeting also rejects a 61-cell pawn");
            Write("automatic-scan; start=" + automaticHeadingStart + "; end=" + turret.AimHeading + "; operating=" + turret.IsOperating);
            Check(Mathf.Abs(Mathf.DeltaAngle(automaticHeadingStart, turret.AimHeading)) > 2f, "automatic mode scans without a target");
            Write("range61 PASS; acquisitions=" + turret.AcquisitionCount);
            target.DeSpawn(); target = null;
            SpawnTarget(origin + new IntVec3(60, 0, 0));
            Next(4);
        }

        private static void InsideRange()
        {
            Check(target.Position.x == origin.x + 60, "60-cell target stayed in place");
            Check(turret.LockedTarget == target, "60-cell target acquired");
            Check(turret.AimRange == 60f && Lit(target.Position),
                $"60-cell beam reaches and illuminates the acquired pawn (aim={turret.AimRange:R} at {turret.AimHeading:R}, " +
                $"light={Published(target.Position)}, target={target.Position}, origin={origin})");
            Check(Published(target.Position) == 36, "four-tile beam lights its focus at the calibrated center intensity");
            Write("range60 PASS; locked=" + turret.LockedTarget + "; acquisitions=" + turret.AcquisitionCount);
            target.DeSpawn();
            GenSpawn.Spawn(target, origin + new IntVec3(61, 0, 0), Find.CurrentMap);
            Next(5);
        }

        private static void LeaveRange()
        {
            Check(target.Position.x == origin.x + 61, "locked target moved beyond range");
            Check(turret.LockedTarget == null, "lock released when target leaves range");
            Write("leave-range PASS; lock=" + turret.LockedTarget);
            target.DeSpawn(); target = null;
            SpawnTarget(origin + new IntVec3(12, 0, 0));
            for (int z = 0; z <= 8; z++)
                blockers.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel),
                    origin + new IntVec3(5, 0, z), Find.CurrentMap));
            tower.SetMode(SearchlightMode.Automatic);
            probe = SpawnProbe(origin + new IntVec3(4, 0, 5));
            // On the same line, behind the wall. The dark strip there is about 3 cells deep, and without the wall
            // the light would reach half of this pawn.
            shadedProbe = SpawnProbe(origin + new IntVec3(8, 0, 3));
            Next(6);
        }

        private static void Wall()
        {
            Check(!BeamField.Clear(Find.CurrentMap, turret.Position, target.Position), "wall blocks low line of sight");
            Check(turret.LockedTarget == null, "turret cannot lock through wall");
            turret.SelectManualTarget(target);
            Check(turret.LockedTarget == null, "turret manual targeting also requires line of sight");
            Check(tower.LockedTarget == target, "tower locks through wall");
            Check(Mathf.Abs(tower.AimRange - tower.Position.DistanceTo(target.Position)) < 0.01f,
                "tower aims past the wall at the locked pawn");
            // Five cells from the tower the light is still about 3 cells above the ground. Run-Lighting.ps1 -Heights lights the near side of a farther wall.
            Check(!LampLights(tower, probe.Position) && Dark(probe.Position), "the tower's light passes above a pawn close to it");
            Check(Dark(shadedProbe.Position), "the ground right behind the wall stays dark");
            Check(LampLights(tower, target.Position) && Lit(target.Position), "tower's light passes over the wall to the locked pawn");
            Write("wall PASS; belowTheLight=" + probe.Position + "; dark=" + shadedProbe.Position +
                "; pastWall=" + target.Position + "; light=" + Published(target.Position));
            probe.DeSpawn();
            shadedProbe.DeSpawn();
            blockers[0].Destroy(DestroyMode.Vanish);
            blockers.RemoveAt(0);
            door = (Building_Door)GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Door"), ThingDefOf.Steel),
                origin + new IntVec3(5, 0, 0), Find.CurrentMap);
            Next(7);
        }

        private static void ClosedDoor()
        {
            Check(!door.Open, "door initially closed");
            Check(!BeamField.Clear(Find.CurrentMap, turret.Position, target.Position), "closed door occludes");
            Check(turret.LockedTarget == null, "closed door prevents lock");
            turret.SetMode(SearchlightMode.Fixed);
            turret.SetAimCell(target.Position);
            probe = SpawnProbe(origin + new IntVec3(4, 0, 0));
            Next(DoorBeamStep);
        }

        private static void DoorBeam()
        {
            Check(!door.Open && LampLights(turret, probe.Position) && Lit(probe.Position), "turret illuminates the near side of the closed door");
            // The tower lights this pawn over the door.
            Check(!LampLights(turret, target.Position), "closed door stops the turret's light before the pawn");
            Write("closed-door PASS; nearSide=" + probe.Position + "; dark=" + target.Position);
            probe.DeSpawn();
            turret.SetMode(SearchlightMode.Automatic);
            door.StartManualOpenBy(null);
            Next(8);
        }

        private static void OpenDoor()
        {
            Check(door.Open, "door open");
            Check(BeamField.Clear(Find.CurrentMap, turret.Position, target.Position), "open door transmits line of sight");
            Check(turret.LockedTarget == target, "turret acquires through open door");
            Check(LampLights(turret, target.Position) && Lit(target.Position), "open door transmits the light to the same pawn");
            Write("open-door PASS; turretLock=" + turret.LockedTarget);
            Find.CurrentMap.roofGrid.SetRoof(target.Position, RoofDefOf.RoofConstructed);
            Next(9);
        }

        private static void TargetRoof()
        {
            Check(door.Open && BeamField.Clear(Find.CurrentMap, turret.Position, target.Position), "door remains open for roof comparison");
            Check(tower.LockedTarget == null, "tower rejects roofed target");
            Check(turret.LockedTarget == target, "turret retains visible roofed target");
            Write("target-roof PASS; turret=" + turret.LockedTarget + "; tower=" + tower.LockedTarget);
            IntVec3 towerAim = tower.Position + new IntVec3(4, 0, 0);
            tower.SetMode(SearchlightMode.Fixed);
            tower.SetAimCell(towerAim);
            probe = SpawnProbe(towerAim);
            Next(10);
        }

        private static void TowerRoof()
        {
            Check(tower.IsOperating && Lit(probe.Position), "tower illuminates a pawn before it is roofed");
            Find.CurrentMap.roofGrid.SetRoof(tower.Position, RoofDefOf.RoofConstructed);
            Next(TowerRoofedStep);
        }

        private static void TowerRoofed()
        {
            Check(!tower.IsOperating, "roof disables tower");
            Check(Dark(probe.Position), "roof clears tower light");
            Check(turret.IsOperating, "roof does not disable separate turret");
            Write("tower-roof PASS");
            probe.DeSpawn();
            target.DeSpawn(); target = null;
            turret.Destroy(DestroyMode.Vanish);
            tower.Destroy(DestroyMode.Vanish);
            lamps.Clear();
            door.Destroy(DestroyMode.Vanish);
            foreach (Thing wall in blockers) if (!wall.Destroyed) wall.Destroy(DestroyMode.Vanish);
            BeginTracking();
        }

        private static IntVec3 TenLampCell(int i) => origin + new IntVec3((i % 5) * 4, 0, -10 + (i / 5) * 4);

        private static void BeginPerformance()
        {
            for (int i = 0; i < 10; i++) probes.Add(SpawnProbe(TenLampCell(i) + new IntVec3(15, 0, 0)));
            zeroStart = Clock.ElapsedMilliseconds;
            Next(11);
        }

        private static void ZeroLamps()
        {
            zeroElapsed = Clock.ElapsedMilliseconds - zeroStart;
            Check(PublishedLight().Count == 0 && probes.All(p => Dark(p.Position)), "zero lamps leave no light");
            Write("perf-zero; ticks=180; elapsedMs=" + zeroElapsed);
            for (int i = 0; i < 10; i++)
            {
                IntVec3 p = TenLampCell(i);
                Building_Searchlight lamp = SpawnLamp("DS_SearchlightTurret", p);
                lamp.SetMode(SearchlightMode.Fixed);
                lamp.SetAimCell(p + new IntVec3(15, 0, 0));
            }
            tenStart = Clock.ElapsedMilliseconds;
            Next(12);
        }

        private static void TenLamps()
        {
            long elapsed = Clock.ElapsedMilliseconds - tenStart;
            Check(lamps.Count == 10 && Enumerable.Range(0, 10).All(i => lamps[i].IsOperating &&
                LampLights(lamps[i], probes[i].Position) && Lit(probes[i].Position)), "ten lamps operate and light their aim pawns");
            Write("perf-ten; ticks=180; elapsedMs=" + elapsed + "; zeroMs=" + zeroElapsed + "; active=" + lamps.Count);
            foreach (Pawn pawn in probes) pawn.DeSpawn();
            probes.Clear();
            BeginSweepApi();
        }

        private static Building_Searchlight SpawnLamp(string defName, IntVec3 cell, Rot4? rot = null)
        {
            var lamp = (Building_Searchlight)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed(defName), cell, Find.CurrentMap, rot ?? Rot4.North);
            lamp.SetPolicy(AssignmentPolicy.Independent);
            Check(lamp.Policy == AssignmentPolicy.Independent, defName + " uses Independent policy");
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            Check(lamp.IsOperating, defName + " powered at " + cell);
            lamps.Add(lamp);
            return lamp;
        }

        private static void SpawnTarget(IntVec3 cell)
        {
            target = GenerateHostile();
            SpawnHostile(target, cell);
        }

        private static Pawn GenerateHostile()
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("Pirate", false) ?? PawnKindDefOf.Colonist;
            Pawn pawn = PawnGenerator.GeneratePawn(kind, Faction.OfAncientsHostile);
            // Unarmed, so it cannot shoot the stationary probe pawns.
            pawn.equipment?.DestroyAllEquipment();
            return pawn;
        }

        private static void SpawnHostile(Pawn pawn, IntVec3 cell)
        {
            GenSpawn.Spawn(pawn, cell, Find.CurrentMap);
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait), JobCondition.InterruptForced);
            Check(pawn.HostileTo(Faction.OfPlayer), "test pawn hostile");
        }

        // A stationary friendly pawn: the searchlights only light cells that hold a pawn.
        private static Pawn SpawnProbe(IntVec3 cell)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(pawn, cell, Find.CurrentMap);
            HoldProbe(pawn);
            return pawn;
        }

        private static void HoldProbe(Pawn pawn)
        {
            pawn.jobs.StopAll();
            pawn.pather.StopDead();
            Find.TickManager.DeRegisterAllTickabilityFor(pawn);
        }

        private static Dictionary<int, byte> PublishedLight()
        {
            MethodInfo maximums = typeof(Building_Searchlight).Assembly
                .GetType("DirectedSearchlights.LightingIntegration", true)
                .GetMethod("CellMaximums", BindingFlags.Static | BindingFlags.NonPublic);
            return (Dictionary<int, byte>)maximums.Invoke(null, new object[] { Find.CurrentMap });
        }

        // Where beams can overlap, the published maximum does not say which lamp reached the cell.
        private static bool LampLights(Building_Searchlight lamp, IntVec3 cell)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            object lighting = typeof(SearchlightMap).GetProperty("Lighting", hidden)
                .GetValue(Find.CurrentMap.GetComponent<SearchlightMap>());
            var samples = (IDictionary)lighting.GetType().GetField("lamps", hidden).GetValue(lighting);
            if (!samples.Contains(lamp)) return false;
            var cells = (IDictionary)samples[lamp].GetType().GetField("Cells", hidden).GetValue(samples[lamp]);
            return cells.Contains(Find.CurrentMap.cellIndices.CellToIndex(cell));
        }

        private static int Published(IntVec3 cell) =>
            PublishedLight().TryGetValue(Find.CurrentMap.cellIndices.CellToIndex(cell), out byte value) ? value : 0;
        private static float GroundGlow(IntVec3 cell) => Find.CurrentMap.glowGrid.GroundGlowAt(cell, ignoreSky: true);
        private static bool Lit(IntVec3 cell) => Published(cell) > 0 && GroundGlow(cell) > 0.01f;
        private static bool Dark(IntVec3 cell) => Published(cell) == 0 && GroundGlow(cell) <= 0.01f;

        private static bool Power(Building_Searchlight light) => light.GetComp<CompPowerTrader>().PowerOn;
        private static void Check(bool condition, string message) { if (!condition) throw new Exception("ASSERT: " + message); }
        private static void Next(int next) { step = next; stepTick = Find.TickManager.TicksGame; }
        private static void Write(string line)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(resultPath));
            File.AppendAllText(resultPath, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine);
            Log.Message("SearchlightScenarioHarness: " + line);
        }
        private static void Fail(string message) { Write("FAIL " + message); Finish(false); }
        private static void Finish(bool success)
        {
            step = 99;
            Write((success ? "PASS" : "FAIL") + "; totalElapsedMs=" + Clock.ElapsedMilliseconds);
            Application.Quit(success ? 0 : 1);
        }
    }
}
