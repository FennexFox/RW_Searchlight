using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightOpticsHarness
{
    /// <summary>
    /// Counts the rounds it takes to suppress a hostile without the light and at several multipliers. "Same" fires the
    /// recorded rounds of real shooters again, so only the light and the setting differ. "Live" lets the shooters fire in
    /// each condition, so the light also helps them aim.
    /// </summary>
    public sealed class GunfireMeasurement : Yard
    {
        private const int Distance = 25, Window = 600, Trials = 24;
        // Zero stands for no light.
        private static readonly float[] Conditions = { 0f, 1f, 1.25f, 1.5f, 2f };
        private static readonly int[] ShooterCounts = { 1, 3 };
        private static readonly string[] CopiedFields = { "minCollisionDistance", "canTargetSelf", "intendedTarget", "AccuracyFactor", "castShadow" };

        private sealed class Round
        {
            internal int Tick, Shooter;
            internal ThingDef Def;
            internal IntVec3 Cell;
            internal object[] Launch;
            internal object[] Fields;
        }

        private struct Outcome
        {
            internal int SuppressedRounds, SuppressedTick, HunkeredRounds, HunkeredTick, Rounds, SuppressedTicks, HunkeredTicks;
        }

        private static Pawn protectedTarget;
        private static List<Round> recording;
        private static int startTick, launched;
        // The seed of each round fired again, so that it ricochets the same way in every condition.
        private static readonly Dictionary<Thing, int> replayedSeeds = new Dictionary<Thing, int>();
        private static List<Pawn> gunners;
        private static MethodInfo launch;
        private static FieldInfo[] copied;

        private readonly Dictionary<(string, int, float), List<Outcome>> outcomes = new Dictionary<(string, int, float), List<Outcome>>();
        private readonly List<Pawn> shooters = new List<Pawn>();
        private ThingComp suppression;
        
        public GunfireMeasurement(Game game) { }

        protected override string CaseName => "gunfire";

        protected override IEnumerator<int> Run()
        {
            Patch();
            Build(Distance);
            protectedTarget = Target;
            suppression = SuppressionOf(Target);
            foreach (int z in new[] { 3, -3, 5 }) shooters.Add(SpawnShooter(East(0, z)));
            gunners = shooters;
            yield return 300;
            Write($"setup; distance={Distance}; window={Window}; trials={Trials}; weapon={shooters[0].equipment.Primary.def.defName}; " +
                $"shootingSkill=10; mood=0.5; threshold={Read<float>("SuppressionThreshold"):F1}");

            // The first shots come later than the rest, so they do not count.
            foreach (int wait in Trial("record", shooters.Count, 0, 0f, null, null)) yield return wait;
            foreach (int count in ShooterCounts)
            for (int trial = 0; trial < Trials; trial++)
            {
                var rounds = new List<Round>();
                foreach (int wait in Trial("record", count, trial, 0f, null, rounds)) yield return wait;
                foreach (float condition in Conditions)
                    foreach (int wait in Trial("same", count, trial, condition, rounds, null)) yield return wait;
                foreach (float condition in Conditions)
                    foreach (int wait in Trial("live", count, trial, condition, null, null)) yield return wait;
            }
            Summarize();
        }

        private IEnumerable<int> Trial(string kind, int count, int trial, float condition, List<Round> replayed, List<Round> recorded)
        {
            foreach (Thing thing in Map.listerThings.AllThings.Where(thing => thing.def.projectile != null).ToArray()) thing.Destroy(DestroyMode.Vanish);
            // Combat Extended can miss the target when it looks up the pawns near a round. That depends on where the other pawns
            // of the map are, so none stay. Ancient turrets of the random map would join the fight.
            foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned.ToArray())
                if (pawn != Target && !shooters.Contains(pawn)) pawn.Destroy(DestroyMode.Vanish);
            foreach (Building_Turret turret in Map.listerThings.AllThings.OfType<Building_Turret>().ToArray()) turret.Destroy(DestroyMode.Vanish);
            foreach (Pawn shooter in shooters) { Stop(shooter); if (!Held.Contains(shooter)) Held.Add(shooter); }
            replayedSeeds.Clear();
            SetSun(0f, 0f, Window + 600);
            Lamp.SetAimCell(condition > 0f ? East(Distance) : East(0, -Distance));
            MultiplierField.SetValue(Settings, Math.Max(1f, condition));
            ResetSuppression();
            yield return 70;
            ResetSuppression();
            float glow = Glow(Target.Position);
            Check(Target.Position == East(Distance) && (condition > 0f ? glow > 0.45f : glow < 0.01f), $"{kind}, {condition}: light at the target is {glow}");

            recording = recorded;
            startTick = Tick;
            launched = 0;
            int next = 0;
            var outcome = new Outcome { SuppressedRounds = -1, HunkeredRounds = -1 };
            if (replayed == null) for (int i = 0; i < count; i++) Held.Remove(shooters[i]);
            while (Tick - startTick < Window)
            {
                foreach (Need need in Target.needs.AllNeeds) need.CurLevelPercentage = 1f;
                Target.needs.mood.CurLevel = 0.5f;
                Check(Read<bool>("CanReactToSuppression"), $"{kind}, trial {trial}: the target can be suppressed; state={Target.MentalStateDef}; downed={Target.Downed}; stance={Target.stances.curStance}");
                if (replayed == null) for (int i = 0; i < count; i++) Fire(shooters[i]);
                else for (; next < replayed.Count && replayed[next].Tick <= Tick - startTick; next++) Replay(replayed[next], trial * 1000 + next);
                if (Read<bool>("isSuppressed"))
                {
                    if (outcome.SuppressedRounds < 0) (outcome.SuppressedRounds, outcome.SuppressedTick) = (launched, Tick - startTick);
                    outcome.SuppressedTicks++;
                    if (Read<bool>("IsHunkering"))
                    {
                        if (outcome.HunkeredRounds < 0) (outcome.HunkeredRounds, outcome.HunkeredTick) = (launched, Tick - startTick);
                        outcome.HunkeredTicks++;
                    }
                }
                yield return 0;
            }
            recording = null;
            outcome.Rounds = launched;
            if (kind == "record") yield break;
            if (!outcomes.TryGetValue((kind, count, condition), out List<Outcome> list)) outcomes[(kind, count, condition)] = list = new List<Outcome>();
            list.Add(outcome);
            Write($"trial; {kind}; shooters={count}; trial={trial}; condition={Name(condition)}; rounds={outcome.Rounds}; " +
                $"suppressedAfter={outcome.SuppressedRounds}/{outcome.SuppressedTick}; hunkeredAfter={outcome.HunkeredRounds}/{outcome.HunkeredTick}; " +
                $"suppressedTicks={outcome.SuppressedTicks}; hunkeredTicks={outcome.HunkeredTicks}");
        }

        private void Summarize()
        {
            foreach (var entry in outcomes)
            {
                List<Outcome> all = entry.Value;
                var (kind, count, condition) = entry.Key;
                Write($"summary; {kind}; shooters={count}; condition={Name(condition)}; trials={all.Count}; meanRounds={all.Average(o => o.Rounds):F1}; " +
                    "suppressed " + Describe(all, o => o.SuppressedRounds, o => o.SuppressedTick) + "; hunkered " +
                    Describe(all, o => o.HunkeredRounds, o => o.HunkeredTick) +
                    $"; timeSuppressed={all.Average(o => (float)o.SuppressedTicks) / Window:P1}; timeHunkered={all.Average(o => (float)o.HunkeredTicks) / Window:P1}");
            }
        }

        // A trial that never gets there counts as later than every other one.
        private static string Describe(List<Outcome> all, Func<Outcome, int> rounds, Func<Outcome, int> ticks)
        {
            string Middle(Func<Outcome, int> value)
            {
                float[] sorted = all.Select(o => rounds(o) < 0 ? float.PositiveInfinity : value(o)).OrderBy(v => v).ToArray();
                float middle = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2f;
                return float.IsInfinity(middle) ? "never" : middle.ToString("0.0");
            }
            List<Outcome> reached = all.Where(o => rounds(o) >= 0).ToList();
            return $"{reached.Count}/{all.Count}, median rounds {Middle(rounds)}, median ticks {Middle(ticks)}, mean rounds when reached " +
                (reached.Count == 0 ? "-" : reached.Average(o => rounds(o)).ToString("0.0"));
        }

        private static string Name(float condition) => condition == 0f ? "no light" : "x" + condition.ToString("0.00");

        private Pawn SpawnShooter(IntVec3 cell)
        {
            Pawn pawn = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, cell);
            pawn.skills.GetSkill(SkillDefOf.Shooting).Level = 10;
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_AssaultRifle")));
            FillMagazine(pawn);
            return pawn;
        }

        private static void Stop(Pawn shooter)
        {
            foreach (Need need in shooter.needs.AllNeeds) need.CurLevelPercentage = 1f;
            shooter.stances.CancelBusyStanceHard();
        }

        // Without ammunition a pawn drops its weapon. A magazine that never runs out also leaves reloading out of the comparison.
        private static void FillMagazine(Pawn shooter)
        {
            ThingComp ammo = shooter.equipment.Primary.AllComps.Single(comp => comp.GetType().FullName == "CombatExtended.CompAmmoUser");
            if ((int)AccessTools.Property(ammo.GetType(), "CurMagCount").GetValue(ammo) < 10)
                AccessTools.Method(ammo.GetType(), "ResetAmmoCount").Invoke(ammo, new object[] { null });
        }

        private void Fire(Pawn shooter)
        {
            FillMagazine(shooter);
            if (shooter.CurJobDef == JobDefOf.AttackStatic) return;
            Job attack = JobMaker.MakeJob(JobDefOf.AttackStatic, Target);
            attack.verbToUse = shooter.TryGetAttackVerb(Target);
            shooter.jobs.StartJob(attack, JobCondition.InterruptForced);
        }

        private void Replay(Round round, int seed)
        {
            Thing projectile = ThingMaker.MakeThing(round.Def);
            GenSpawn.Spawn(projectile, round.Cell, Map);
            for (int i = 0; i < copied.Length; i++) copied[i].SetValue(projectile, round.Fields[i]);
            object[] arguments = (object[])round.Launch.Clone();
            arguments[0] = shooters[round.Shooter];
            replayedSeeds[projectile] = seed;
            Rand.PushState(seed);
            try { launch.Invoke(projectile, arguments); }
            finally { Rand.PopState(); }
        }

        private T Read<T>(string member)
        {
            Traverse all = Traverse.Create(suppression);
            return all.Property(member).PropertyExists() ? all.Property(member).GetValue<T>() : all.Field(member).GetValue<T>();
        }

        private void ResetSuppression()
        {
            Traverse all = Traverse.Create(suppression);
            // Long hunkering can end in a mental break, which stops suppression.
            Target.mindState.mentalStateHandler.Reset();
            Target.stances.CancelBusyStanceHard();
            foreach (string field in new[] { "currentSuppression", "locSuppressionAmount" }) all.Field(field).SetValue(0f);
            foreach (string field in new[] { "ticksUntilDecay", "ticksHunkered" }) all.Field(field).SetValue(0);
            foreach (string field in new[] { "isSuppressed", "isCrouchWalking" }) all.Field(field).SetValue(false);
            if (Target.CurJobDef != JobDefOf.Wait) Target.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
        }

        private static void Patch()
        {
            var harmony = new Harmony("searchlight.opticsharness");
            Type projectile = AccessTools.TypeByName("CombatExtended.ProjectileCE");
            launch = AccessTools.Method(projectile, "Launch", new[] { typeof(Thing), typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float), typeof(Thing), typeof(float) });
            copied = CopiedFields.Select(name => AccessTools.Field(projectile, name)).Where(field => field != null).ToArray();
            harmony.Patch(AccessTools.Method(projectile, "Tick"), prefix: new HarmonyMethod(typeof(GunfireMeasurement), nameof(SeedReplay)),
                finalizer: new HarmonyMethod(typeof(GunfireMeasurement), nameof(UnseedReplay)));
            harmony.Patch(launch, prefix: new HarmonyMethod(typeof(GunfireMeasurement), nameof(RecordLaunch)));
            // The target stays in place and unhurt, so that every trial starts and stays the same.
            harmony.Patch(AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)), prefix: new HarmonyMethod(typeof(GunfireMeasurement), nameof(SkipDamage)));
            harmony.Patch(AccessTools.Method(AccessTools.TypeByName("CombatExtended.SuppressionUtility"), "GetRunForCoverJob"),
                prefix: new HarmonyMethod(typeof(GunfireMeasurement), nameof(StayInPlace)));
        }

        private static void SeedReplay(Thing __instance, out bool __state)
        {
            __state = replayedSeeds.TryGetValue(__instance, out int seed);
            if (__state) Rand.PushState(Gen.HashCombineInt(seed, Find.TickManager.TicksGame - startTick));
        }

        private static void UnseedReplay(bool __state)
        {
            if (__state) Rand.PopState();
        }

        private static void RecordLaunch(Thing __instance, object[] __args)
        {
            if (!(__args[0] is Pawn shooter) || !gunners.Contains(shooter)) return;
            launched++;
            recording?.Add(new Round
            {
                Tick = Find.TickManager.TicksGame - startTick, Def = __instance.def, Cell = __instance.Position, Launch = (object[])__args.Clone(),
                Shooter = gunners.IndexOf(shooter), Fields = copied.Select(field => field.GetValue(__instance)).ToArray()
            });
        }

        private static bool SkipDamage(Thing __instance, ref DamageWorker.DamageResult __result)
        {
            if (__instance != protectedTarget) return true;
            __result = new DamageWorker.DamageResult();
            return false;
        }

        private static bool StayInPlace(Pawn pawn, ref Job __result)
        {
            if (pawn != protectedTarget) return true;
            __result = null;
            return false;
        }
    }
}
