using System;
using System.Collections.Generic;
using System.Linq;
using DirectedSearchlights;
using Verse;

namespace SearchlightCoordinationHarness
{
    public sealed partial class CoordinationCheck
    {
        private Building_Searchlight QuietLamp(int x, int z, AssignmentPolicy policy, bool tower = false)
        {
            Building_Searchlight lamp = Lamp(x, z, tower);
            lamp.SetAlertMode(DetectionAlertMode.Off);
            lamp.SetPolicy(policy);
            return lamp;
        }

        // Independent holders with a manual target give a pawn a fixed number of reservations.
        private void Hold(Pawn pawn, int count, int z, bool tower = false)
        {
            for (int i = 0; i < count; i++)
                QuietLamp(-2, z + i, AssignmentPolicy.Independent, tower).SelectManualTarget(pawn);
            Require(Reserved(Network, pawn) == count, "manual holders reserve the pawn");
        }

        private void BeginConcentratePolicy()
        {
            ClearFixtures();
            Pawn nearerFree = Hostile(18, 8);
            Pawn fartherReserved = Hostile(28, 4);
            // Two holders, so that the Independent lamp's own reservation cannot make the counts equal.
            Hold(fartherReserved, 2, -4);
            Building_Searchlight concentrate = QuietLamp(0, 8, AssignmentPolicy.Concentrate);
            Building_Searchlight independent = QuietLamp(0, 10, AssignmentPolicy.Independent);
            After(ScanInterval, () =>
            {
                Require(concentrate.LockedTarget == fartherReserved, "Concentrate prefers the farther reserved pawn to a nearer one");
                Require(independent.LockedTarget == nearerFree, "Independent takes the nearer pawn in the same place");
                Write("Concentrate chose the farther reserved pawn and Independent the nearer one");
                BeginGatheringHold();
            });
        }

        private void BeginGatheringHold()
        {
            ClearFixtures();
            Pawn own = Hostile(15, 0);
            Building_Searchlight mover = QuietLamp(0, 0, AssignmentPolicy.Concentrate);
            Building_Searchlight independent = QuietLamp(0, 2, AssignmentPolicy.Independent);
            After(ScanInterval, () =>
            {
                Require(Reserved(Network, own) == 2, "both lamps lock the only pawn");
                int holdEnds = mover.LastAcquireTick + 120;
                Pawn larger = Hostile(20, 6);
                Hold(larger, 3, 6);
                At(holdEnds - 1, () =>
                {
                    Require(mover.LockedTarget == own, "a larger group does not interrupt the 120-tick hold");
                    At(holdEnds, () =>
                    {
                        Require(mover.LockedTarget == larger && Reserved(Network, larger) == 4,
                            "a Concentrate lamp with a valid lock joins the larger group when its hold ends");
                        Require(independent.LockedTarget == own && Reserved(Network, own) == 1, "an Independent lamp keeps its valid lock");
                        BeginGatheringScans();
                    });
                });
            });
        }

        private void BeginGatheringScans()
        {
            ClearFixtures();
            Pawn own = Hostile(15, 0);
            Building_Searchlight mover = QuietLamp(0, 0, AssignmentPolicy.Concentrate);
            After(180, () =>
            {
                Require(mover.LockedTarget == own, "the lamp is past its minimum hold");
                Pawn larger = Hostile(20, 6);
                Hold(larger, 2, 6);
                After(ScanInterval, () =>
                {
                    Require(mover.LockedTarget == own, "one scan cannot move a Concentrate lamp after the hold");
                    After(ScanInterval, () =>
                    {
                        Require(mover.LockedTarget == larger, "a second consecutive scan moves it to the larger group");
                        Write("Concentrate joined a larger group only after the hold and a second matching scan");
                        BeginGatheringVisibility();
                    });
                });
            });
        }

        private void BeginGatheringVisibility()
        {
            ClearFixtures();
            // As in BeginVisibility, the pawn stands in the dark strip behind the wall.
            Pawn blocked = Hostile(7, 0);
            Pawn visible = Hostile(20, 8);
            Wall(5, 0);
            Thing wall = fixtures.Last();
            Building_Searchlight mover = QuietLamp(0, 0, AssignmentPolicy.Concentrate, tower: true);
            Hold(blocked, 2, 6, tower: true);
            After(ScanInterval, () =>
            {
                Require(mover.LockedTarget == visible, "Concentrate prefers a visible free pawn to a blocked reserved one");
                int evaluations = Count(Network, "CandidateEvaluationCount");
                After(240, () =>
                {
                    evaluations = Count(Network, "CandidateEvaluationCount") - evaluations;
                    Require(mover.LockedTarget == visible, "a Concentrate lamp does not move to a pawn its light cannot reach");
                    Require(evaluations == 240 / ScanInterval, "a locked lamp evaluates only the pawn with the larger group");
                    wall.Destroy(DestroyMode.Vanish);
                    After(2 * ScanInterval, () =>
                    {
                        Require(mover.LockedTarget == blocked, "it moves once the wall is gone");
                        Write("Concentrate ignored a larger group behind a wall; candidateEvaluations=" + evaluations + " in 8 scans");
                        BeginEqualGroups();
                    });
                });
            });
        }

        private void BeginEqualGroups()
        {
            ClearFixtures();
            // With three groups, more lamps are locked elsewhere than on any one pawn, but no group is larger.
            foreach (int z in new[] { -10, 0, 10 }) Hostile(15, z);
            foreach (int z in new[] { -11, -9, -1, 1, 9, 11 }) QuietLamp(0, z, AssignmentPolicy.Independent);
            After(ScanInterval, () =>
            {
                Require(pawns.All(p => Reserved(Network, p) == 2), "the fixture starts with three groups of two");
                foreach (Building_Searchlight lamp in lamps) lamp.SetPolicy(AssignmentPolicy.Concentrate);
                int snapshots = Count(Network, "CandidateSnapshotBuildCount");
                TrackLocks(900, moves =>
                {
                    Require(moves.All(m => m.Count == 0), "equal groups never swap or merge");
                    Require(Count(Network, "CandidateSnapshotBuildCount") == snapshots, "equal groups cost no candidate snapshots");
                    Write("three groups of two Concentrate lamps kept their locks for 900 ticks without a candidate snapshot");
                    BeginMixedPolicies();
                });
            });
        }

        private void BeginMixedPolicies()
        {
            ClearFixtures();
            Pawn crowded = Hostile(12, 0);
            var singles = new[] { Hostile(12, -20), Hostile(12, 14), Hostile(12, 20) };
            // Independent locks set up five lamps on one pawn and three alone. The policies then pull them apart and together.
            for (int z = -2; z <= 2; z++) QuietLamp(0, z, AssignmentPolicy.Independent);
            foreach (int z in new[] { -20, 14, 20 }) QuietLamp(0, z, AssignmentPolicy.Independent);
            After(ScanInterval, () =>
            {
                Require(Reserved(Network, crowded) == 5 && singles.All(p => Reserved(Network, p) == 1), "the mixed fixture starts with 5/1/1/1 locks");
                Hostile(30, 5);
                Building_Searchlight[] spread = lamps.Take(5).ToArray();
                Building_Searchlight[] concentrate = lamps.Skip(5).ToArray();
                foreach (Building_Searchlight lamp in spread) lamp.SetPolicy(AssignmentPolicy.Spread);
                foreach (Building_Searchlight lamp in concentrate) lamp.SetPolicy(AssignmentPolicy.Concentrate);
                int start = Now;
                TrackLocks(1500, moves =>
                {
                    int lastMove = moves.SelectMany(m => m).DefaultIfEmpty(start).Max() - start;
                    Write("mixed policies; moves=" + string.Join(",", moves.Select(m => m.Count)) + "; lastMoveTick=" + lastMove);
                    Require(moves.All(m => m.Count <= 1), "no lamp moves twice, so none switches back and forth");
                    Require(lastMove <= 600, "mixed policies settle and stay settled for 900 ticks");
                    Require(concentrate.All(l => l.LockedTarget == crowded), "all Concentrate lamps gather on the largest group");
                    Require(Reserved(Network, crowded) == 4 && pawns.Where(p => p != crowded).All(p => Reserved(Network, p) == 1),
                        "Spread lamps take every pawn that becomes free");
                    BeginSharedTargetLoss();
                });
            });
        }

        // Reports for each lamp the ticks at which its lock changed.
        private void TrackLocks(int ticks, Action<List<int>[]> done)
        {
            int end = Now + ticks;
            Pawn[] locks = lamps.Select(l => l.LockedTarget).ToArray();
            List<int>[] moves = lamps.Select(_ => new List<int>()).ToArray();
            Action sample = null;
            sample = () =>
            {
                for (int i = 0; i < locks.Length; i++)
                {
                    if (lamps[i].LockedTarget == locks[i]) continue;
                    locks[i] = lamps[i].LockedTarget;
                    moves[i].Add(Now);
                }
                if (Now < end) After(1, sample);
                else done(moves);
            };
            After(1, sample);
        }

        private void BeginSharedTargetLoss()
        {
            ClearFixtures();
            Pawn shared = Hostile(12, 0);
            for (int z = -2; z <= 2; z += 2) QuietLamp(0, z, AssignmentPolicy.Concentrate);
            Building_Searchlight[] automatic = lamps.ToArray();
            After(ScanInterval, () =>
            {
                Require(Reserved(Network, shared) == 3, "three Concentrate lamps share the pawn");
                Pawn nearerFree = Hostile(15, 0);
                Pawn ordered = Hostile(25, 10);
                Building_Searchlight manual = QuietLamp(0, 10, AssignmentPolicy.Concentrate);
                manual.SelectManualTarget(ordered);
                After(240, () =>
                {
                    Require(manual.LockedTarget == ordered && Reserved(Network, shared) == 3,
                        "a Concentrate lamp with a manual target does not join a larger group");
                    shared.Kill(null);
                    pawns.Remove(shared);
                    if (shared.Corpse != null) fixtures.Add(shared.Corpse);
                    After(ScanInterval, () =>
                    {
                        Require(Reserved(Network, shared) == 0 && automatic.All(l => l.LockedTarget == ordered) &&
                            Reserved(Network, nearerFree) == 0, "after the shared pawn dies, the lamps gather on the next reserved one");
                        ordered.Position = Cell(75, 10);
                        After(ScanInterval, () =>
                        {
                            Require(Reserved(Network, ordered) == 0 && lamps.All(l => l.LockedTarget == nearerFree),
                                "after the shared pawn leaves their range, all lamps choose again");
                            Write("Concentrate lamps chose again after death and loss of range; the manual target stayed");
                            BeginInactiveHostiles();
                        });
                    });
                });
            });
        }
    }
}
