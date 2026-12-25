using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using Verse;
using Verse.AI;

namespace SearchlightScenarioHarness
{
    // Lights before Gun Turrets is researched: a real pawn takes the order, walks to the cell and operates them.
    public sealed partial class ScenarioCheck
    {
        private const int OperatorStep = 21;
        private const string OperatorSave = "operator";
        private const string NeedsOperator = "DS_NeedsOperator";
        private static readonly string[] PowerModes = { "DS_AlwaysOn", "DS_NightOnly", "DS_EnemyOnly" };
        private static ResearchProjectDef GunTurrets => ResearchProjectDef.Named("GunTurrets");
        private static IEnumerator<int> operatorScript;
        private static int operatorWait;
        private static Pawn pacifist;
        private static Pawn second;

        private static void RunOperator(IEnumerable<int> script)
        {
            operatorScript = script.GetEnumerator();
            operatorWait = 1;
            Next(OperatorStep);
        }

        private static void TickOperator(int age)
        {
            if (age < operatorWait) return;
            CheckNoSearchlightErrors();
            if (!operatorScript.MoveNext()) return;
            operatorWait = operatorScript.Current;
            if (step == OperatorStep) Next(OperatorStep);
        }

        private static IEnumerable<int> OperatorChecks()
        {
            Check(!GunTurrets.IsFinished, "the research is open at the start");
            foreach (string name in new[] { "DS_SearchlightTurret", "DS_SearchlightTower" })
                Check(ThingDef.Named(name).researchPrerequisites.Single() == ResearchProjectDefOf.ColoredLights, name + " needs Advanced Lights only");
            string unlock = "DS_ResearchUnlock".Translate();
            Check(unlock != "DS_ResearchUnlock" && GunTurrets.customUnlockTexts.SequenceEqual(new[] { unlock }), "Gun Turrets lists automatic tracking once");
            // A line that another mod added first stays.
            GunTurrets.customUnlockTexts = new List<string> { "Another mod" };
            foreach (string name in new[] { "DS_SearchlightTurret", "DS_SearchlightTower" })
                ThingDef.Named(name).GetCompProperties<CompProperties_SearchlightOperator>().ResolveReferences(ThingDef.Named(name));
            Check(GunTurrets.customUnlockTexts.SequenceEqual(new[] { "Another mod", unlock }), "another mod's line stays beside automatic tracking");
            GunTurrets.customUnlockTexts.RemoveAt(0);
            SetEnemyStandbyHour(1);
            worker = SpawnWorker(false);
            pacifist = SpawnWorker(true);
            SpawnHeldHostiles();

            foreach (string name in new[] { "DS_SearchlightTurret", "DS_SearchlightTower" })
                foreach (Rot4 rot in Rot4.AllRotations)
                {
                    // Turrets off in the difficulty for half of the cases, and a pacifist for half of them.
                    bool turretsAllowed = rot.IsHorizontal;
                    Find.Storyteller.difficulty.allowTurrets = turretsAllowed;
                    Check(Find.Storyteller.difficulty.AllowedBy(GunTurrets.hideWhen) == turretsAllowed, "the difficulty hides the research");
                    Check(Find.Storyteller.difficulty.AllowedToBuild(ThingDef.Named(name)), name + " can be built with any difficulty");
                    foreach (int wait in OperateFromCell(name, rot, rot.AsInt < 2 ? worker : pacifist)) yield return wait;
                }
            Find.Storyteller.difficulty.allowTurrets = true;

            foreach (SearchlightMode mode in Enum.GetValues(typeof(SearchlightMode)))
                foreach (string powerMode in PowerModes)
                    foreach (int wait in OperateInMode(mode, powerMode)) yield return wait;
            foreach (int wait in LoseWhileOperated()) yield return wait;

            // One light with a target of its own and one with the player's, both on a real power source.
            turret = SpawnPoweredLamp("DS_SearchlightTurret", origin);
            tower = SpawnPoweredLamp("DS_SearchlightTower", origin + new IntVec3(0, 0, 8));
            foreach (int wait in Man(turret, worker)) yield return wait;
            foreach (int wait in Man(tower, pacifist)) yield return wait;
            yield return 40;
            tower.SelectManualTarget(second);
            Check(turret.LockedTarget == target && tower.LockedTarget == second, "both lights have their target before saving");
            yield return 40;
            pendingSave = OperatorSave;
            step = 99;
        }

        private static void LoadedOperator()
        {
            Map map = Find.CurrentMap;
            var saved = map.listerThings.AllThings.OfType<Building_Searchlight>().ToList();
            turret = saved.Single(lamp => lamp.def.defName == "DS_SearchlightTurret");
            tower = saved.Single(lamp => lamp.def.defName == "DS_SearchlightTower");
            origin = turret.Position;
            target = turret.LockedTarget;
            second = tower.LockedTarget;
            Check(target != null && second != null && target != second, "both locks are loaded: " + target + ", " + second);
            Check(Read(tower, "manualTarget") == second, "the player's target is loaded");
            HoldProbe(target);
            HoldProbe(second);
            worker = turret.GetComp<CompMannable>().ManningPawn;
            pacifist = tower.GetComp<CompMannable>().ManningPawn;
            Check(worker != null && pacifist != null, "both operators are known before the first tick");
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            RunOperator(OperatorChecksAfterLoad());
        }

        private static IEnumerable<int> OperatorChecksAfterLoad()
        {
            int loadedAt = Find.TickManager.TicksGame;
            for (int i = 0; i < 90; i++)
            {
                CheckKept("tick " + i + " after loading");
                // A lock that was dropped and taken again would be younger.
                Check((int)Read(turret, "lockSinceTick") < loadedAt - 1 && (int)Read(tower, "lockSinceTick") < loadedAt - 1,
                    "the locks are older than the loaded game");
                yield return 1;
            }
            Write("operator-load PASS; both locks, reservations and operators kept from the first tick");

            // The research ends while two lights are operated and one is not.
            Building_Searchlight unattended = SpawnPoweredLamp("DS_SearchlightTurret", origin + new IntVec3(0, 0, -6));
            yield return 90;
            CheckUnattended(unattended, true, "before the research");
            Find.ResearchManager.FinishProject(GunTurrets, doCompletionLetter: false);
            for (int i = 0; i < 90; i++)
            {
                CheckKept("tick " + i + " after the research");
                yield return 1;
                if (i < 2) continue;
                foreach (Pawn pawn in new[] { worker, pacifist })
                    Check(pawn.CurJobDef != JobDefOf.ManTurret, pawn + " leaves the light after the research: " + pawn.CurJobDef);
            }
            Check(unattended.LockedTarget == target && Lit(target.Position), "a light built earlier tracks after the research");
            foreach (Building_Searchlight lamp in new[] { turret, tower, unattended })
            {
                Check(OrderToMan(lamp, worker) == null, "no order after the research");
                Check(!lamp.GetInspectString().Contains(NeedsOperator.Translate()), "no request for an operator after the research");
            }
            Write("operator-research PASS; targets kept, operators released, unattended light tracks, order gone");

            // A pawn that was still walking when the research ended is released on arrival.
            Release(worker);
            worker.jobs.StartJob(JobMaker.MakeJob(JobDefOf.ManTurret, turret), JobCondition.InterruptForced);
            int waited = 0;
            while (worker.CurJobDef == JobDefOf.ManTurret)
            {
                Check(waited++ < 1500, "a late operator is released");
                yield return 1;
            }
            Check(waited > 30 && worker.Position == turret.InteractionCell, "the late operator walked to the light");
            Write("operator PASS; late arrival released after " + waited + " ticks");
            Finish(true);
        }

        private static void CheckKept(string when)
        {
            Check(turret.LockedTarget == target && tower.LockedTarget == second, "both targets are kept at " + when);
            Check(Reservations(target) >= 1 && Reservations(second) == 1, "both reservations are kept at " + when);
        }

        private static IEnumerable<int> OperateFromCell(string name, Rot4 rot, Pawn pawn)
        {
            string label = name + " facing " + rot.ToStringHuman() + " with " + (pawn == pacifist ? "a pacifist" : "a colonist");
            Building_Searchlight lamp = SpawnLamp(name, origin, rot);
            yield return 90;
            CheckUnattended(lamp, true, label);
            Check(Near(lamp.AimHeading, rot.AsAngle) && lamp.AcquisitionCount == 0, label + " holds its first aim and never scans");
            // Only the first light can alert, because each hostile has a cooldown.
            bool first = name == "DS_SearchlightTurret" && rot == Rot4.North;
            if (first) Check(NotificationsSent() == 0, "no alert before the first operator");

            foreach (int wait in Man(lamp, pawn)) yield return wait;
            Check(pawn.Position == lamp.Position - rot.FacingCell, label + " is operated from behind");
            yield return 90;
            CheckOperated(lamp, target, label);
            if (first) Check(NotificationsSent() == 1, "one alert with the first operator");
            lamp.SelectManualTarget(second);
            yield return 60;
            CheckOperated(lamp, second, label + " after the player chose");
            Check(Lit(second.Position), label + " lights the chosen target");
            lamp.SelectManualTarget(null);
            // Up to 30 ticks until the next scan, with the head turning away, and then the way back.
            yield return 120;
            CheckOperated(lamp, target, label + " after clearing the choice");

            Check(Lit(target.Position), label + " is back on its target");

            Release(pawn);
            yield return 2;
            Check(lamp.LockedTarget == null && Reservations(target) == 0, label + " releases its target when the operator leaves");
            float heading = lamp.AimHeading, range = lamp.AimRange;
            int scans = lamp.AcquisitionCount;
            yield return 90;
            CheckUnattended(lamp, true, label + " after the operator left");
            Check(lamp.AcquisitionCount == scans, label + " stops scanning");
            Check(lamp.AimHeading == heading && lamp.AimRange == range, label + " holds its last aim");
            Check(Lit(target.Position), label + " stays lit");
            Remove(lamp);
            Write("operate PASS; " + label);
        }

        private static IEnumerable<int> OperateInMode(SearchlightMode mode, string powerMode)
        {
            string label = mode + ", " + powerMode;
            bool onDetection = powerMode == "DS_EnemyOnly";
            bool needsOperator = mode != SearchlightMode.Fixed || onDetection;
            Building_Searchlight lamp = SpawnLamp("DS_SearchlightTurret", origin, Rot4.North);
            lamp.SetMode(mode);
            lamp.SetAimCell(target.Position);
            for (int i = 0; PowerModes[i] != powerMode; i++) PowerModeCommand(lamp, PowerModes[i]).action();
            yield return 90;
            if (needsOperator) CheckUnattended(lamp, !onDetection, label);
            else
            {
                Check(lamp.IsOperating && Near(lamp.AimHeading, lamp.SweepHeading) && Lit(target.Position), label + " works unattended");
                Check(!lamp.GetInspectString().Contains(NeedsOperator.Translate()), label + " asks for nobody");
            }

            foreach (int wait in Man(lamp, worker)) yield return wait;
            yield return 120;
            if (mode == SearchlightMode.Fixed)
                Check(lamp.IsOperating && lamp.LockedTarget == null && Lit(target.Position), label + " lights its aim while operated");
            else CheckOperated(lamp, target, label);

            Release(worker);
            yield return 90;
            if (needsOperator) CheckUnattended(lamp, !onDetection, label + " after the operator left");
            else Check(lamp.IsOperating && Lit(target.Position), label + " still works unattended");
            Remove(lamp);
            Write("operate-mode PASS; " + label);
        }

        // Power loss, an uninstalled turret and a destroyed tower, each with its operator at work.
        private static IEnumerable<int> LoseWhileOperated()
        {
            Building_Searchlight lamp = SpawnLamp("DS_SearchlightTurret", origin, Rot4.East);
            foreach (int wait in Man(lamp, worker)) yield return wait;
            yield return 60;
            CheckOperated(lamp, target, "before power loss");
            lamp.GetComp<CompPowerTrader>().PowerOn = false;
            yield return 2;
            Check(!lamp.IsOperating && lamp.LockedTarget == null && Reservations(target) == 0, "power loss releases the target");
            Check(lamp.GetComp<CompMannable>().ManningPawn == worker, "the operator stays without power");
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            yield return 60;
            CheckOperated(lamp, target, "after power returns");
            MinifiedThing minified = lamp.Uninstall();
            yield return 5;
            Check(worker.CurJobDef != JobDefOf.ManTurret && Reservations(target) == 0 && PublishedLight().Count == 0,
                "uninstalling ends the job and leaves nothing behind");
            minified.Destroy(DestroyMode.Vanish);
            lamps.Remove(lamp);

            lamp = SpawnLamp("DS_SearchlightTower", origin, Rot4.West);
            foreach (int wait in Man(lamp, pacifist)) yield return wait;
            yield return 60;
            CheckOperated(lamp, target, "before destruction");
            Remove(lamp);
            yield return 5;
            Check(pacifist.CurJobDef != JobDefOf.ManTurret && Reservations(target) == 0 && PublishedLight().Count == 0,
                "destroying the light ends the job and leaves nothing behind");
            Write("operator-loss PASS; power, uninstalling, destruction");
        }

        // Takes the order from the menu the game builds for a right click, then waits for the pawn to walk there.
        private static IEnumerable<int> Man(Building_Searchlight lamp, Pawn pawn)
        {
            Release(pawn);
            FloatMenuOption order = OrderToMan(lamp, pawn);
            Check(order != null && !order.Disabled, pawn + " can be ordered to operate " + lamp);
            order.action();
            int waited = 0;
            while (lamp.GetComp<CompMannable>().ManningPawn != pawn)
            {
                Check(waited++ < 1500, pawn + " reaches " + lamp + "; at " + pawn.Position + ", job " + pawn.CurJobDef);
                yield return 1;
            }
            Check(pawn.Position == lamp.InteractionCell && pawn.CurJobDef == JobDefOf.ManTurret, "the operator stands on the cell");
        }

        private static FloatMenuOption OrderToMan(Building_Searchlight lamp, Pawn pawn)
        {
            string label = "OrderManThing".Translate(lamp.LabelShort, lamp);
            return FloatMenuMakerMap.GetOptions(new List<Pawn> { pawn }, lamp.Position.ToVector3Shifted(), out _)
                .SingleOrDefault(option => option.Label.StartsWith(label));
        }

        private static void Release(Pawn pawn)
        {
            pawn.drafter.Drafted = true;
            pawn.jobs.StopAll();
            // Away from the light, where the next walk starts.
            pawn.Position = origin + new IntVec3(-2, 0, pawn == worker ? 4 : -4);
            pawn.Notify_Teleported();
        }

        private static void CheckUnattended(Building_Searchlight lamp, bool lit, string label)
        {
            Check(lamp.IsOperating == lit, label + ": lit is " + lamp.IsOperating + " without an operator");
            Check(lamp.LockedTarget == null && Reservations(target) + Reservations(second) == OtherReservations(lamp), label + " has no target without an operator");
            Check(lit || lamp.GetComp<CompPowerTrader>().PowerOutput == 0f && PublishedLight().Count == 0, label + " draws no power while it waits");
            Check(lamp.GetInspectString().Contains(NeedsOperator.Translate()), label + " says that it needs an operator");
            Check(!CanDetect(lamp, target), label + " detects nobody without an operator");
        }

        private static int OtherReservations(Building_Searchlight lamp) =>
            lamps.Concat(new[] { turret, tower }).Distinct().Count(other => other != null && other != lamp && other.Spawned && other.LockedTarget != null);

        private static void CheckOperated(Building_Searchlight lamp, Pawn pawn, string label)
        {
            Check(lamp.IsOperating && lamp.LockedTarget == pawn && Reservations(pawn) == 1,
                label + ": operated light tracks " + pawn + "; lock=" + lamp.LockedTarget);
            Check(!lamp.GetInspectString().Contains(NeedsOperator.Translate()), label + " has its operator");
        }

        private static bool CanDetect(Building_Searchlight lamp, Pawn pawn) => (bool)typeof(Building_Searchlight)
            .GetMethod("CanDetect", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(lamp, new object[] { pawn });

        private static int NotificationsSent()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            object alerts = typeof(SearchlightMap).GetField("alerts", hidden).GetValue(Find.CurrentMap.GetComponent<SearchlightMap>());
            return (int)alerts.GetType().GetProperty("NotificationsSent", hidden).GetValue(alerts);
        }

        private static Pawn SpawnWorker(bool nonviolent)
        {
            for (int i = 0; i < 500; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
                if (pawn.WorkTagIsDisabled(WorkTags.Violent) != nonviolent) continue;
                GenSpawn.Spawn(pawn, origin + new IntVec3(-2, 0, nonviolent ? -4 : 4), Find.CurrentMap);
                pawn.drafter.Drafted = true;
                return pawn;
            }
            throw new Exception("no pawn with nonviolent=" + nonviolent);
        }

        // They do not tick, so they neither move nor fight.
        private static void SpawnHeldHostiles()
        {
            target = GenerateHostile();
            SpawnHostile(target, origin + new IntVec3(12, 0, 3));
            second = GenerateHostile();
            SpawnHostile(second, origin + new IntVec3(18, 0, -5));
            HoldProbe(target);
            HoldProbe(second);
        }

        private static Building_Searchlight SpawnPoweredLamp(string name, IntVec3 cell)
        {
            Building_Searchlight lamp = SpawnLamp(name, cell, Rot4.North);
            lamp.SetFaction(Faction.OfPlayer);
            Thing generator = ThingMaker.MakeThing(ThingDef.Named("VanometricPowerCell"));
            generator.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(generator, cell + IntVec3.West, Find.CurrentMap);
            return lamp;
        }

        private static void Remove(Building_Searchlight lamp)
        {
            lamp.Destroy(DestroyMode.Vanish);
            lamps.Remove(lamp);
        }
    }
}
