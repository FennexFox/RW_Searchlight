using System;
using System.Linq;
using DirectedSearchlights;
using RimWorld;
using Verse;
using Verse.AI;

namespace SearchlightCoordinationHarness
{
    // Hostiles that sleep are no reason to light up, and fleeing ones come last, unless the player chooses one.
    public sealed partial class CoordinationCheck
    {
        private static void Sleep(Pawn pawn)
        {
            Job sleep = JobMaker.MakeJob(JobDefOf.LayDown, pawn.Position);
            sleep.forceSleep = true;
            pawn.jobs.StartJob(sleep, JobCondition.InterruptForced);
        }

        private static void Wake(Pawn pawn)
        {
            Job wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 10000;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
        }

        private void BeginInactiveHostiles() => CheckSleeperIsPassedOver(0);

        private void CheckSleeperIsPassedOver(int policyIndex)
        {
            var policies = (AssignmentPolicy[])Enum.GetValues(typeof(AssignmentPolicy));
            if (policyIndex == policies.Length) { CheckFallingAsleep(); return; }
            ClearFixtures();
            Pawn sleeper = Hostile(10, 0);
            Sleep(sleeper);
            After(5, () =>
            {
                Require(!sleeper.Awake() && sleeper.HostileTo(Faction.OfPlayer), "the fixture pawn sleeps and stays hostile");
                Building_Searchlight lamp = QuietLamp(0, 0, policies[policyIndex]);
                Building_Searchlight tower = QuietLamp(0, 4, policies[policyIndex], tower: true);
                After(ScanInterval, () =>
                {
                    Require(lamp.LockedTarget == null && tower.LockedTarget == null, policies[policyIndex] + " lights do not pick a sleeping hostile");
                    Pawn raider = Hostile(25, 3);
                    After(ScanInterval, () =>
                    {
                        Require(lamp.LockedTarget == raider && tower.LockedTarget == raider,
                            policies[policyIndex] + " lights take the raider behind a nearer sleeper");
                        CheckSleeperIsPassedOver(policyIndex + 1);
                    });
                });
            });
        }

        private void CheckFallingAsleep()
        {
            ClearFixtures();
            Pawn near = Hostile(10, 0), far = Hostile(25, 3);
            Building_Searchlight tracking = QuietLamp(0, 0, AssignmentPolicy.Independent);
            Building_Searchlight standby = QuietLamp(0, 2, AssignmentPolicy.Independent);
            Building_Searchlight fixedStandby = QuietLamp(0, -2, AssignmentPolicy.Independent);
            fixedStandby.SetMode(SearchlightMode.Fixed);
            foreach (Building_Searchlight lamp in new[] { standby, fixedStandby })
            {
                AdvancePowerMode(lamp, "DS_AlwaysOn");
                AdvancePowerMode(lamp, "DS_NightOnly");
            }
            After(ScanInterval, () =>
            {
                Require(tracking.LockedTarget == near && standby.LockedTarget == near && standby.IsOperating && fixedStandby.IsOperating,
                    "the lights start on the nearer raider");
                Sleep(near);
                After(ScanInterval + 5, () =>
                {
                    Require(tracking.LockedTarget == far && standby.LockedTarget == far && fixedStandby.IsOperating,
                        "the lights move on when their target falls asleep");
                    Sleep(far);
                    After(ScanInterval + 5, () =>
                    {
                        Require(tracking.LockedTarget == null && tracking.IsOperating, "a light without an awake hostile patrols");
                        Require(!standby.IsOperating && !fixedStandby.IsOperating, "sleeping hostiles do not keep Activate on detection lit");
                        Wake(near);
                        After(ScanInterval, () =>
                        {
                            Require(tracking.LockedTarget == near && standby.IsOperating && fixedStandby.IsOperating, "the lights return when it wakes");
                            Write("sleeping hostiles are passed over, released and taken again when they wake");
                            CheckManualSleeper(tracking, near, far);
                        });
                    });
                });
            });
        }

        private void CheckManualSleeper(Building_Searchlight lamp, Pawn awake, Pawn sleeper)
        {
            lamp.SelectManualTarget(sleeper);
            After(3 * ScanInterval, () =>
            {
                Require(!sleeper.Awake() && lamp.LockedTarget == sleeper && lamp.HasManual(), "a sleeping hostile chosen by hand stays the target");
                lamp.SelectManualTarget(null);
                After(ScanInterval, () =>
                {
                    Require(lamp.LockedTarget == awake, "without the order the light takes the awake hostile");
                    CheckSleeperAlert();
                });
            });
        }

        private void CheckSleeperAlert()
        {
            ClearFixtures();
            Pawn sleeper = Hostile(10, 0);
            Sleep(sleeper);
            After(5, () =>
            {
                int notified = Alerts(Network, "PawnsNotified");
                Building_Searchlight lamp = Lamp(0, 0), manual = Lamp(0, 2);
                manual.SelectManualTarget(sleeper);
                After(BatchWindow + ScanInterval, () =>
                {
                    Require(manual.LockedTarget == sleeper && Alerts(Network, "PawnsNotified") == notified, "a sleeping hostile raises no alert");
                    Wake(sleeper);
                    After(BatchWindow + ScanInterval, () =>
                    {
                        Require(lamp.LockedTarget == sleeper && Alerts(Network, "PawnsNotified") == notified + 1, "it raises one alert when it wakes");
                        Write("a sleeping hostile raises no alert until it wakes");
                        CheckManualWakeAlert();
                    });
                });
            });
        }

        // The lock of a light on a target chosen by hand does not change when that target wakes.
        private void CheckManualWakeAlert()
        {
            ClearFixtures();
            // The game merges messages with the same text and cell, so this is not the cell of the check before.
            Pawn sleeper = Hostile(12, 0);
            Sleep(sleeper);
            After(5, () =>
            {
                int notified = Alerts(Network, "PawnsNotified");
                Building_Searchlight manual = Lamp(0, 0);
                manual.SelectManualTarget(sleeper);
                After(BatchWindow + ScanInterval, () =>
                {
                    Require(manual.LockedTarget == sleeper && Alerts(Network, "PawnsNotified") == notified, "a lone light raises no alert for a sleeper chosen by hand");
                    Wake(sleeper);
                    After(BatchWindow + ScanInterval, () =>
                    {
                        Require(manual.LockedTarget == sleeper && Alerts(Network, "PawnsNotified") == notified + 1, "a lone light raises one alert when the target chosen by hand wakes");
                        Sleep(sleeper);
                        After(150, () =>
                        {
                            Wake(sleeper);
                            After(BatchWindow + ScanInterval, () =>
                            {
                                Require(manual.LockedTarget == sleeper && Alerts(Network, "PawnsNotified") == notified + 1, "waking again within the cooldown raises no alert");
                                Write("a target chosen by hand raises one alert when it wakes");
                                CheckDormantMechanoid();
                            });
                        });
                    });
                });
            });
        }

        private void CheckDormantMechanoid()
        {
            ClearFixtures();
            Pawn mech = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("Mech_Scyther"), Faction.OfMechanoids);
            // A dormant mechanoid wakes by itself when an enemy comes within 30 cells.
            Spawn(mech, Cell(45, 0), home);
            pawns.Add(mech);
            var dormancy = mech.GetComp<CompCanBeDormant>();
            Require(dormancy != null, "the mechanoid can be dormant");
            dormancy.ToSleep();
            Building_Searchlight lamp = QuietLamp(0, 0, AssignmentPolicy.Independent);
            After(ScanInterval, () =>
            {
                Require(!dormancy.Awake && mech.HostileTo(Faction.OfPlayer), "the mechanoid stays dormant, and hostile for the game");
                Require(lamp.LockedTarget == null, "a light does not pick a dormant mechanoid");
                lamp.SelectManualTarget(mech);
                After(ScanInterval, () =>
                {
                    Require(!dormancy.Awake && lamp.LockedTarget == mech, "a dormant mechanoid chosen by hand stays the target");
                    lamp.SelectManualTarget(null);
                    After(ScanInterval, () =>
                    {
                        Require(lamp.LockedTarget == null, "without the order the light leaves it");
                        dormancy.WakeUp();
                        After(ScanInterval, () =>
                        {
                            Require(lamp.LockedTarget == mech, "an awake mechanoid is a target");
                            Write("a dormant mechanoid is ignored until it wakes, unless it is chosen by hand");
                            CheckFleeing(0);
                        });
                    });
                });
            });
        }

        private static void Flee(Pawn pawn)
        {
            Require(pawn.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.PanicFlee, forced: true), "the fixture pawn flees");
        }

        private void CheckFleeing(int policyIndex)
        {
            var policies = (AssignmentPolicy[])Enum.GetValues(typeof(AssignmentPolicy));
            if (policyIndex == policies.Length) { CheckFleeingIsNoAlternative(); return; }
            AssignmentPolicy policy = policies[policyIndex];
            ClearFixtures();
            Pawn runner = Hostile(10, 0);
            Flee(runner);
            Building_Searchlight lamp = QuietLamp(0, 0, policy);
            Building_Searchlight tower = QuietLamp(0, 4, policy, tower: true);
            Building_Searchlight standby = QuietLamp(0, -2, policy);
            Building_Searchlight manual = QuietLamp(0, -4, policy);
            AdvancePowerMode(standby, "DS_AlwaysOn");
            AdvancePowerMode(standby, "DS_NightOnly");
            manual.SelectManualTarget(runner);
            var automatic = new[] { lamp, tower, standby };
            After(ScanInterval, () =>
            {
                Require(automatic.All(l => l.LockedTarget == runner && l.IsOperating), policy + " lights follow a fleeing hostile that is alone");
                Pawn raider = Hostile(25, 3);
                After(ScanInterval, () =>
                {
                    Require(automatic.All(l => l.LockedTarget == raider), policy + " lights leave a fleeing hostile at the first scan with another one");
                    Require(manual.LockedTarget == runner, "a fleeing hostile chosen by hand stays the target");
                    After(240, () =>
                    {
                        Require(automatic.All(l => l.LockedTarget == raider), policy + " lights do not return to the fleeing hostile");
                        Sleep(raider);
                        After(ScanInterval + 5, () =>
                        {
                            Require(automatic.All(l => l.LockedTarget == runner), policy + " lights take the fleeing hostile again when nothing else is left");
                            CheckFleeing(policyIndex + 1);
                        });
                    });
                });
            });
        }

        // A free pawn draws Spread lights and a larger group draws Concentrate lights, but not when it flees.
        private void CheckFleeingIsNoAlternative()
        {
            ClearFixtures();
            Pawn raider = Hostile(20, 0);
            Building_Searchlight[] spread = { QuietLamp(0, 0, AssignmentPolicy.Spread), QuietLamp(0, 2, AssignmentPolicy.Spread) };
            Building_Searchlight concentrate = QuietLamp(0, 4, AssignmentPolicy.Concentrate);
            After(ScanInterval, () =>
            {
                Require(Reserved(Network, raider) == 3, "all lights start on the raider");
                Pawn free = Hostile(12, 3), crowded = Hostile(12, 8);
                Flee(free);
                Flee(crowded);
                Hold(crowded, 4, 6);
                TrackLocks(300, moves =>
                {
                    Require(moves.All(m => m.Count == 0) && spread.All(l => l.LockedTarget == raider) && concentrate.LockedTarget == raider,
                        "neither policy moves a light to a fleeing hostile");
                    Write("fleeing hostiles are lit only while there is no other one, in all three policies");
                    BeginSaveFixture();
                });
            });
        }
    }

    internal static class LampState
    {
        internal static bool HasManual(this Building_Searchlight lamp) =>
            typeof(Building_Searchlight).GetField("manualTarget", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(lamp) != null;
    }
}
