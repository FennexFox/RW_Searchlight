using System;
using System.Collections.Generic;
using System.Linq;
using DirectedSearchlights;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightShowcase
{
    // Distances are in cells from the origin. Enemies come from the east.
    public sealed partial class Showcase
    {
        private const string Granite = "BlocksGranite";

        private IEnumerable<int> Scene(string name) => name switch
        {
            "hero" => Hero(),
            "bend-near" => Bend(name, 9, 0),
            "bend-far" => Bend(name, 12, 0),
            "bend-up" => Bend(name, 10, 3),
            "raid" => Raid(false),
            "tracking" => Raid(true),
            "compare" => Compare(),
            "base-lights" => BaseLights(),
            "shadows" => Shadows(),
            "operator" => Operator(),
            "controls" => Controls(),
            "suppression" => Suppression(),
            _ => throw new ArgumentException("Unknown scene: " + name)
        };

        /// <summary>A tower behind a wall lights raiders outside. The base for the preview picture.</summary>
        private IEnumerable<int> Hero()
        {
            FinishGunTurrets();
            Floor("PavedTile", -12, -14, 2, 14);
            Line("Wall", 3, -14, 3, 14, Granite);
            Grid(-2, 0, 6);
            Light(true, -1, 5, SearchlightMode.Automatic, At(13, 0));
            Person("Colonist", Faction.OfPlayer, At(0, -1), Rot4.East, "Gun_BoltActionRifle", true);
            foreach (int wait in PowerUp()) yield return wait;
            Pawn lead = Raider(13, 0, "Mercenary_Gunner", "Gun_AssaultRifle", true);
            Raider(15, 1, "Pirate", null, true);
            Raider(15, -2, "Pirate", null, true);
            Look(6.5f, 3f, 6.4f);
            foreach (int wait in Takes("hero", lead, 90, 60, 120)) yield return wait;
        }

        /// <summary>
        /// The light in the air comes down from the raised lamp, while the light on the ground runs level with the tower's base
        /// or away from it, so the two point in different directions.
        /// </summary>
        private IEnumerable<int> Bend(string name, int x, int z)
        {
            FinishGunTurrets();
            Floor("PavedTile", -12, -12, 1, 14);
            Line("Wall", 2, -12, 2, 14, Granite);
            Grid(-3, 0, 4);
            Light(true, 0, 0, SearchlightMode.Automatic, At(x, z));
            Person("Colonist", Faction.OfPlayer, At(-2, -2), Rot4.East, "Gun_BoltActionRifle", true);
            foreach (int wait in PowerUp()) yield return wait;
            Pawn lead = Raider(x, z, "Mercenary_Gunner", "Gun_AssaultRifle", true);
            Raider(x + 2, z + 1, "Pirate", null, true);
            Raider(x + 2, z - 1, "Pirate", null, true);
            Look(x * 0.5f + 1f, 1.9f, Mathf.Max(5.2f, x * 0.47f));
            foreach (int wait in Takes(name, lead, 90, 60)) yield return wait;
        }

        /// <summary>Several lights spread over a night raid, as single pictures or as frames for an animation.</summary>
        private IEnumerable<int> Raid(bool animation)
        {
            FinishGunTurrets();
            Floor("PavedTile", -16, -16, -1, 16);
            Line("Wall", 0, -16, 0, -10, Granite);
            Line("Wall", 0, -7, 0, 7, Granite);
            Line("Wall", 0, 10, 0, 16, Granite);
            foreach (int z in new[] { -9, 9 }) Line("Sandbags", 4, z - 1, 4, z + 1);
            Grid(-3, -12, 12);
            Line("HiddenConduit", -3, -11, 1, -11);
            Line("HiddenConduit", -3, 11, 1, 11);
            Light(true, -4, 0, SearchlightMode.Automatic, At(24, 0));
            Light(false, 2, -11, SearchlightMode.Automatic, At(24, -6));
            Light(false, 2, 11, SearchlightMode.Automatic, At(24, 6));
            foreach (int z in new[] { -10, -8, 8, 10 })
                Person("Colonist", Faction.OfPlayer, At(3, z), Rot4.East, z == 8 ? "Gun_AssaultRifle" : "Gun_BoltActionRifle");
            foreach (int wait in PowerUp()) yield return wait;
            var raiders = new List<Pawn>();
            foreach (var (x, z) in new[] { (33, -9), (30, 0), (34, 8), (38, -3), (39, 4) })
            {
                Pawn raider = Raider(x, z, raiders.Count % 2 == 0 ? "Pirate" : "Mercenary_Gunner");
                Walk(raider, x - 25, z);
                raiders.Add(raider);
            }
            Look(12f, 0f, 12.5f);
            if (!animation)
            {
                foreach (int wait in Takes("raid", null, 90, 40, 40, 40, 60)) yield return wait;
                Check(lamps.Select(lamp => lamp.LockedTarget).Distinct().Count() > 1, "the lights follow different raiders: " + Targets());
                yield break;
            }
            yield return 60;
            // One frame for each four ticks plays at normal speed with 15 frames a second.
            for (int frame = 0; frame < 75; frame++)
            {
                foreach (int wait in Shoot($"tracking-{frame:D3}", 1)) yield return wait;
                for (int i = 0; i < 4; i++) Find.TickManager.DoSingleTick();
                // The pictures of walking pawns do not follow them while the game is paused.
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned) pawn.Drawer.tweener.ResetTweenedPosToRoot();
            }
            Write("frames=75; targets=" + Targets());
        }

        /// <summary>
        /// The lights on the tower's base: a lit tower, one on standby, a lit one that faces north, and one switched off.
        /// Only the last one has a dark base.
        /// </summary>
        private IEnumerable<int> BaseLights()
        {
            FinishGunTurrets();
            Grid(-3, -4, -4);
            Line("HiddenConduit", -2, -4, 12, -4);
            for (int x = 0; x <= 12; x += 4) Line("HiddenConduit", x, -3, x, -1);
            Building_Searchlight[] towers = Enumerable.Range(0, 4).Select(i =>
                Light(true, i * 4, 0, SearchlightMode.Fixed, At(i * 4, 25), i == 2 ? Rot4.North : Rot4.East)).ToArray();
            foreach (int wait in PowerUp()) yield return wait;
            System.Reflection.FieldInfo powerMode = AccessTools.Field(typeof(Building_Searchlight), "powerMode");
            powerMode.SetValue(towers[1], Enum.Parse(powerMode.FieldType, "EnemyOnly"));
            towers[3].GetComp<CompFlickable>().SwitchIsOn = false;
            yield return 60;
            Check(towers[0].IsOperating && towers[2].IsOperating && !towers[1].IsOperating && !towers[3].IsOperating, "two towers are lit");
            Check(towers[1].GetComp<CompPowerTrader>().PowerOn && !towers[3].GetComp<CompPowerTrader>().PowerOn, "the tower on standby has power");
            Look(6f, 1.2f, 4.4f);
            foreach (int wait in Shoot("base-lights")) yield return wait;
        }

        /// <summary>The same wall and distance for a turret, above, and a tower, below.</summary>
        private IEnumerable<int> Compare()
        {
            FinishGunTurrets();
            Floor("PavedTile", -8, -13, 5, 13);
            Line("Wall", 6, -13, 6, 13, Granite);
            Grid(-3, -7, 6);
            Light(false, 0, 5, SearchlightMode.Fixed, At(17, 5));
            Light(true, 0, -6, SearchlightMode.Fixed, At(17, -6));
            Raider(17, 5, hold: true);
            Raider(17, -6, hold: true);
            foreach (int wait in PowerUp()) yield return wait;
            Check(Glow(At(17, 5)) < 0.01f && Glow(At(17, -6)) > 0.3f, "only the tower's light passes the wall");
            Look(9.5f, -0.5f, 8f);
            foreach (int wait in Shoot("compare")) yield return wait;
        }

        /// <summary>A close view of what stands in three beams.</summary>
        private IEnumerable<int> Shadows()
        {
            FinishGunTurrets();
            Grid(-3, -5, 5);
            foreach (int z in new[] { -5, 0, 5 }) Light(false, 0, z, SearchlightMode.Fixed, At(16, z));
            Build("ChunkGranite", At(11, 5));
            Raider(14, 5, hold: true);
            Raider(11, 0, hold: true);
            Raider(17, 0, hold: true);
            Line("Barricade", 12, -6, 12, -5, "Steel");
            Raider(13, -5, hold: true);
            Build("Column", At(18, -4), Granite);
            foreach (int wait in PowerUp()) yield return wait;
            Look(10.8f, 0f, 7f);
            foreach (int wait in Shoot("shadows")) yield return wait;
            Look(14f, 2.5f, 4.2f);
            foreach (int wait in Shoot("shadows-close")) yield return wait;
        }

        /// <summary>An early base of wood, where a colonist operates the light.</summary>
        private IEnumerable<int> Operator()
        {
            Check(!ResearchProjectDef.Named("GunTurrets").IsFinished, "Gun Turrets is not researched yet");
            Floor("WoodPlankFloor", -10, 1, -4, 6);
            Line("Wall", -11, 0, -3, 0, "WoodLog");
            Line("Wall", -11, 7, -3, 7, "WoodLog");
            Line("Wall", -11, 1, -11, 6, "WoodLog");
            Build("Door", At(-3, 3), "WoodLog", Rot4.East);
            Line("Wall", -3, 1, -3, 6, "WoodLog");
            Build("Campfire", At(-6, -4));
            Build("TorchLamp", At(-1, 6));
            Line("Sandbags", 3, -4, 3, -2);
            Grid(-1, -7, 0);
            Building_Searchlight lamp = Light(false, 1, 0, SearchlightMode.Automatic, At(16, 0));
            Pawn operating = Person("Colonist", Faction.OfPlayer, lamp.InteractionCell, Rot4.East);
            Person("Colonist", Faction.OfPlayer, At(2, -3), Rot4.East, "Bow_Short", true);
            yield return 5;
            Job man = JobMaker.MakeJob(JobDefOf.ManTurret, lamp);
            operating.jobs.StartJob(man, JobCondition.InterruptForced);
            foreach (int wait in PowerUp()) yield return wait;
            Check(lamp.GetComp<CompMannable>().MannedNow, "the colonist operates the light; job=" + operating.CurJobDef);
            Pawn raider = Raider(17, 2, hold: true);
            Look(4.6f, 0f, 7.6f);
            foreach (int wait in Takes("operator", raider, 90, 60)) yield return wait;
        }

        /// <summary>The buttons of a light in Sweep, and the sweep editor. This scene keeps the game's interface.</summary>
        private IEnumerable<int> Controls()
        {
            FinishGunTurrets();
            Floor("PavedTile", -14, -14, -1, 14);
            Line("Wall", 0, -14, 0, -3, Granite);
            Line("Wall", 0, 3, 0, 14, Granite);
            Grid(-1, -2, 0);
            Building_Searchlight lamp = Light(false, 0, 0, SearchlightMode.Sweep, At(22, 0));
            lamp.SetSweepAngle(100f);
            Person("Colonist", Faction.OfPlayer, At(-3, 2), Rot4.East, "Gun_BoltActionRifle", true);
            foreach (int wait in PowerUp()) yield return wait;
            Find.UIRoot.screenshotMode.Active = false;
            Find.Selector.ClearSelection();
            Find.Selector.Select(lamp, playSound: false, forceDesignatorDeselect: false);
            Look(9f, -4f, 15f);
            foreach (int wait in Shoot("controls")) yield return wait;
            pointer = At(17, 6).ToVector3Shifted();
            string label = "DS_AdjustSweep".Translate();
            lamp.GetGizmos().OfType<Command_Action>().Single(command => command.defaultLabel == label).action();
            foreach (int wait in Shoot("sweep-editor", 20)) yield return wait;
            pointer = null;
        }

        /// <summary>A gunfight with Combat Extended until a lit hostile is suppressed. Only the hostiles' wounds are left out.</summary>
        private IEnumerable<int> Suppression()
        {
            Check(AccessTools.TypeByName("CombatExtended.CompSuppressable") != null, "Combat Extended is active");
            FinishGunTurrets();
            Floor("PavedTile", -12, -10, 0, 10);
            Line("Wall", 1, -10, 1, -5, Granite);
            Line("Wall", 1, 5, 1, 10, Granite);
            Line("Sandbags", 2, -3, 2, -1);
            Line("Sandbags", 2, 1, 2, 3);
            Grid(-2, 0, 4);
            Light(false, 0, 4, SearchlightMode.Automatic, At(20, 0));
            var shooters = new List<Pawn>();
            foreach (int z in new[] { -3, -1, 2 })
            {
                Pawn shooter = Person("Colonist", Faction.OfPlayer, At(1, z), Rot4.East, "Gun_AssaultRifle");
                shooter.skills.GetSkill(SkillDefOf.Shooting).Level = 10;
                // Combat Extended makes a pawn drop a weapon without ammunition.
                FillMagazine(shooter);
                shooters.Add(shooter);
            }
            foreach (int wait in PowerUp()) yield return wait;
            var harmony = new Harmony("searchlight.showcase.suppression");
            harmony.Patch(AccessTools.Method(AccessTools.TypeByName("CombatExtended.SuppressionUtility"), "GetRunForCoverJob"),
                prefix: new HarmonyMethod(typeof(Showcase), nameof(StayInPlace)));
            Pawn target = Raider(20, 0, hold: true);
            unhurt.Add(target);
            ThingComp suppression = target.AllComps.Single(comp => comp.GetType().FullName == "CombatExtended.CompSuppressable");
            yield return 60;
            bool Read(string member)
            {
                Traverse all = Traverse.Create(suppression);
                return all.Property(member).PropertyExists() ? all.Property(member).GetValue<bool>() : all.Field(member).GetValue<bool>();
            }
            int taken = 0;
            for (int waited = 0; waited < 2400 && taken < 4; waited += 5)
            {
                foreach (Pawn shooter in shooters) Fire(shooter, target);
                // The game slows down to normal speed in a fight.
                for (int i = 0; i < 4; i++) Find.TickManager.DoSingleTick();
                yield return 1;
                if (waited % 300 == 0)
                    Write($"fight={waited}; armed={shooters.Count(shooter => shooter.equipment?.Primary != null)}; jobs={string.Join(",", shooters.Select(shooter => shooter.CurJobDef?.defName))}; " +
                        $"target={target.Position - origin}; job={target.CurJobDef?.defName}; mental={target.MentalStateDef?.defName}; suppressed={Read("isSuppressed")}; glow={Glow(target.Position):F2}");
                if (!Read("isSuppressed") || Glow(target.Position) < 0.3f) continue;
                IntVec3 offset = target.Position - origin;
                Look(offset.x / 2f + 1f, offset.z / 2f, Mathf.Max(8.5f, offset.x * 0.42f));
                Write($"suppressed; hunkering={Read("IsHunkering")}; target={offset}; glow={Glow(target.Position):F2}");
                foreach (int wait in Shoot($"suppression-{++taken}")) yield return wait;
                yield return 45;
            }
            Check(taken > 0, "the lit hostile was suppressed");
        }

        private static void Fire(Pawn shooter, Pawn target)
        {
            if (!shooter.Spawned || shooter.Downed || shooter.equipment?.Primary == null) return;
            FillMagazine(shooter);
            if (shooter.CurJobDef == JobDefOf.AttackStatic) return;
            Job attack = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
            attack.verbToUse = shooter.TryGetAttackVerb(target);
            shooter.jobs.StartJob(attack, JobCondition.InterruptForced);
        }

        // The game turns the consumers of a new power net on one after another.
        private IEnumerable<int> PowerUp()
        {
            for (int waited = 0; waited < 1200 && !lamps.All(lamp => lamp.IsOperating); waited += 20) yield return 20;
            yield return 60;
            CheckLit();
        }

        // A magazine that never runs out keeps the shooters from looking for ammunition.
        private static void FillMagazine(Pawn shooter)
        {
            ThingComp ammo = shooter.equipment.Primary.AllComps.FirstOrDefault(comp => comp.GetType().FullName == "CombatExtended.CompAmmoUser");
            if (ammo != null && (int)AccessTools.Property(ammo.GetType(), "CurMagCount").GetValue(ammo) < 10)
                AccessTools.Method(ammo.GetType(), "ResetAmmoCount").Invoke(ammo, new object[] { null });
        }

        private static bool StayInPlace(Pawn pawn, ref Job __result)
        {
            if (!unhurt.Contains(pawn)) return true;
            __result = null;
            return false;
        }

        // Several pictures of one scene, so that the best can be chosen without another run.
        private IEnumerable<int> Takes(string name, Pawn target, params int[] waits)
        {
            for (int i = 0; i < waits.Length; i++)
            {
                yield return waits[i];
                CheckLit();
                if (target != null && i == waits.Length - 1)
                    Check(lamps.Any(lamp => lamp.LockedTarget != null) && Glow(target.Position) > 0.05f, "the light reaches an enemy: " + Targets());
                foreach (int wait in Shoot($"{name}-{i + 1}")) yield return wait;
            }
        }

        private float Glow(IntVec3 cell) => map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
    }
}
