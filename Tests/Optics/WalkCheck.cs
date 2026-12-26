using System;
using System.Collections.Generic;
using System.Linq;
using DirectedSearchlights;
using RimWorld;
using Verse;
using Verse.AI;

namespace SearchlightOpticsHarness
{
    /// <summary>A hostile walks as fast in a searchlight as in the dark. Colonists, torches and daylight count as before.</summary>
    public sealed class WalkCheck : Yard
    {
        private const int Distance = 25;
        private int walked;

        public WalkCheck(Game game) { }

        protected override string CaseName => "walk";

        private static bool CombatExtended => ModsConfig.IsActive("CETeam.CombatExtended");

        protected override IEnumerator<int> Run()
        {
            Find.ResearchManager.FinishProject(ResearchProjectDef.Named("GunTurrets"), doCompletionLetter: false);
            Build(Distance);
            foreach (string name in new[] { "DS_SearchlightTurret", "DS_SearchlightTower" })
            {
                Lamp.Destroy(DestroyMode.Vanish);
                Lamp = (Building_Searchlight)GenSpawn.Spawn(ThingDef.Named(name), Origin, Map);
                Lamp.SetFaction(Faction.OfPlayer);
                Lamp.SetMode(SearchlightMode.Automatic);
                foreach (bool across in new[] { true, false })
                {
                    IntVec3 from = across ? East(Distance, -12) : East(Distance - 12), to = across ? East(Distance, 12) : East(Distance + 12);
                    var ticks = new Dictionary<string, int>();
                    foreach (string light in new[] { "dark", "lit", "day" })
                    {
                        foreach (int wait in Walk(Target, from, to, light)) yield return wait;
                        ticks[light] = walked;
                    }
                    Write($"{name}; hostile {(across ? "across" : "along")} the beam; dark={ticks["dark"]}; lit={ticks["lit"]}; day={ticks["day"]}");
                    // The start can shift the arrival by a tick.
                    Check(Math.Abs(ticks["lit"] - ticks["dark"]) <= 2, "a hostile takes as long in the light as in the dark");
                    Check(ticks["day"] < ticks["dark"] * 0.9f, "a hostile still walks faster by day");
                }
            }

            foreach (int wait in Prepare(Target, East(Distance), "dark")) yield return wait;
            float dark = Speed(Target);
            foreach (int wait in Prepare(Target, East(Distance), "lit")) yield return wait;
            Check(Glow(Target.Position) > 0.45f && Speed(Target) == dark, "a lit hostile has the speed of a dark one");
            string shown = StatDefOf.MoveSpeed.Worker.GetExplanationUnfinalized(StatRequest.For(Target), ToStringNumberSense.Absolute) +
                StatDefOf.MoveSpeed.Worker.GetExplanationFinalizePart(StatRequest.For(Target), ToStringNumberSense.Absolute, dark);
            Check(shown.Contains("StatsReport_LightMultiplier".Translate(0f.ToStringPercent())), "the breakdown shows the same light: " + shown);
            Check(Glow(Target.Position) > 0.45f, "the light is back after reading the speed");
            Thing torch = GenSpawn.Spawn(ThingDef.Named("TorchLamp"), East(Distance, 1), Map);
            yield return 120;
            Check(Speed(Target) > dark * 1.2f, "a torch still speeds up a hostile, found " + Speed(Target));
            torch.Destroy(DestroyMode.Vanish);
            yield return 60;
            Check(Speed(Target) == dark, "the speed returns without the torch");
            Write($"hostile standing; dark and lit={dark:F2}; torch counts");

            Held.Remove(Target);
            Target.DeSpawn();
            Pawn colonist = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, East(Distance));
            // The tower's light passes over the start of this path.
            Lamp.Destroy(DestroyMode.Vanish);
            Lamp = SpawnLamp(Origin);
            Lamp.SetMode(SearchlightMode.Fixed);
            Lamp.SetAimCell(East(Distance));
            foreach (int wait in Walk(colonist, East(Distance - 10), East(Distance), "dark")) yield return wait;
            int inDark = walked;
            float slow = Speed(colonist);
            foreach (int wait in Walk(colonist, East(Distance - 10), East(Distance), "lit")) yield return wait;
            Write($"colonist; dark={inDark}; lit={walked}; speed dark={slow:F2}, lit={Speed(colonist):F2}");
            Check(Speed(colonist) > slow * 1.2f, "the light still helps a colonist");
            if (CombatExtended) Check(walked < inDark, "with Combat Extended a colonist walks faster in the light");

            LogMessage error = Log.Messages.FirstOrDefault(message => message.type == LogMessageType.Error &&
                (message.text + message.StackTrace).Contains("DirectedSearchlights"));
            Check(error == null, "no errors about this mod: " + error?.text);
        }

        private static float Speed(Pawn pawn) => pawn.GetStatValue(StatDefOf.MoveSpeed);

        private IEnumerable<int> Prepare(Pawn pawn, IntVec3 cell, string light)
        {
            bool on = light == "lit";
            if (light == "day") SetSun(0.9f, 1f, 3000); else SetSun(0f, 0f, 3000);
            if (on == PowerCell.Destroyed) Power(on);
            pawn.Position = cell;
            pawn.Notify_Teleported();
            pawn.health.RemoveAllHediffs();
            foreach (Need need in pawn.needs.AllNeeds) need.CurLevelPercentage = 1f;
            bool Ready() => Lamp.IsOperating == on && (Lamp.CurrentMode == SearchlightMode.Fixed || (Lamp.LockedTarget == pawn) == on);
            yield return 100;
            // The game turns buildings on after a random delay.
            for (int i = 0; i < 15 && !Ready(); i++) yield return 100;
            yield return 60;
            Check(Ready() && pawn.Position == cell, $"{light}: ready; operating={Lamp.IsOperating}; lock={Lamp.LockedTarget}");
            Check(on ? Glow(cell) > 0.3f : light == "day" ? Glow(cell) > 0.6f : Glow(cell) < 0.01f, $"{light}: glow is {Glow(cell)}");
        }

        private IEnumerable<int> Walk(Pawn pawn, IntVec3 from, IntVec3 to, string light)
        {
            foreach (int wait in Prepare(pawn, from, light)) yield return wait;
            Held.Remove(pawn);
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, to), JobCondition.InterruptForced);
            int start = Tick;
            while (pawn.Position != to)
            {
                yield return 0;
                Check(Tick - start < 1200 && (pawn.Position == to || pawn.CurJobDef == JobDefOf.Goto), "the pawn keeps walking, found " + pawn.CurJobDef);
            }
            walked = Tick - start;
            Held.Add(pawn);
            yield return 5;
        }
    }
}
