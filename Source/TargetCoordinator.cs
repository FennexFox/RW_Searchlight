using System;
using System.Collections.Generic;
using Verse;

namespace DirectedSearchlights
{
    internal sealed class TargetCoordinator
    {
        private const int MinimumHoldTicks = 120;

        private readonly Map map;
        private readonly Action<Building_Searchlight, Pawn, int> acquired;
        private readonly Dictionary<Building_Searchlight, Pawn> reservations = new Dictionary<Building_Searchlight, Pawn>();
        private readonly Dictionary<Pawn, int> occupancy = new Dictionary<Pawn, int>();
        private readonly Dictionary<Building_Searchlight, (Pawn pawn, int tick)> alternatives =
            new Dictionary<Building_Searchlight, (Pawn pawn, int tick)>();
        private readonly List<Building_Searchlight> dueLights = new List<Building_Searchlight>();
        private readonly List<Pawn> candidates = new List<Pawn>();
        // Lights whose target, chosen by hand, sleeps or is dormant.
        private readonly HashSet<Building_Searchlight> waitingForWake = new HashSet<Building_Searchlight>();
        private int lastBatchTick = -1;

        public TargetCoordinator(Map map, Action<Building_Searchlight, Pawn, int> acquired)
        {
            this.map = map;
            this.acquired = acquired;
        }

        public int ReservationCount => reservations.Count;
        public int ReservationsFor(Pawn pawn) => pawn != null && occupancy.TryGetValue(pawn, out int count) ? count : 0;
        public int CandidateSnapshotBuildCount { get; private set; }
        public int CandidateEvaluationCount { get; private set; }

        public void Tick(int tick, IReadOnlyList<Building_Searchlight> lights)
        {
            if (tick == lastBatchTick) return;
            lastBatchTick = tick;
            foreach (Building_Searchlight light in lights)
                if (light.ScanDue(tick)) dueLights.Add(light);
            if (dueLights.Count == 0) return;

            try
            {
                // Reconcile all owners before any due lamp can claim a target.
                foreach (Building_Searchlight light in lights) Reconcile(light, tick);
                bool hasSnapshot = false;
                foreach (Building_Searchlight light in dueLights)
                {
                    light.RecordScan(tick);
                    if (light.UsesFixedDetection && light.HasFixedEnemy) continue;
                    Pawn current = light.LockedTarget;
                    bool redistribute = current != null && !light.HasManualTarget && MayFindBetterTarget(light, current);
                    if (!redistribute) ResetRedistribution(light);
                    bool fleeing = current != null && !light.HasManualTarget && Building_Searchlight.IsFleeing(current);
                    if (current != null && !redistribute && !fleeing) continue;

                    if (!hasSnapshot)
                    {
                        foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                            if (Building_Searchlight.IsDetectableHostile(pawn, map) && Building_Searchlight.IsAwake(pawn)) candidates.Add(pawn);
                        hasSnapshot = true;
                        CandidateSnapshotBuildCount++;
                    }

                    if (fleeing)
                    {
                        // Any other hostile is worth more, whatever the policy, so this does not wait for the hold.
                        Pawn active = BestCandidate(light, false, null, skipFleeing: true);
                        if (active != null) ChangeLock(light, active, tick);
                        if (active != null || !redistribute) continue;
                    }

                    // Fixed lights detect a trigger without assigning or tracking that pawn.
                    if (light.UsesFixedDetection) light.RecordFixedEnemy(BestCandidate(light, false, null));
                    else if (redistribute) TryRedistribute(light, tick);
                    else ChangeLock(light, BestCandidate(light, false, null), tick);
                }
            }
            finally
            {
                dueLights.Clear();
                candidates.Clear();
            }
        }

        public void Reconcile(Building_Searchlight light, int tick)
        {
            Pawn pawn = light.RetainedTarget();
            ChangeLock(light, pawn, tick);
            if (pawn != null && light.HasManualTarget && !Building_Searchlight.IsAwake(pawn)) waitingForWake.Add(light);
            // The lock did not change, but the light detects the pawn only from now on.
            else if (waitingForWake.Remove(light) && pawn != null) acquired(light, pawn, tick);
        }

        public void ChangeLock(Building_Searchlight light, Pawn pawn, int tick)
        {
            light.ApplyLock(pawn, tick);
            reservations.TryGetValue(light, out Pawn previous);
            if (pawn == previous) return;

            ResetRedistribution(light);
            waitingForWake.Remove(light);
            if (previous != null)
            {
                int count = occupancy[previous] - 1;
                if (count == 0) occupancy.Remove(previous);
                else occupancy[previous] = count;
                reservations.Remove(light);
            }
            if (pawn != null)
            {
                reservations.Add(light, pawn);
                occupancy[pawn] = ReservationsFor(pawn) + 1;
                acquired(light, pawn, tick);
            }
        }

        public void ResetRedistribution(Building_Searchlight light) => alternatives.Remove(light);

        public void Clear()
        {
            reservations.Clear();
            occupancy.Clear();
            alternatives.Clear();
            candidates.Clear();
            dueLights.Clear();
            waitingForWake.Clear();
        }

        // Answered from the counts alone, so that a light with nowhere to go builds no candidate list.
        private bool MayFindBetterTarget(Building_Searchlight light, Pawn current)
        {
            int sharing = ReservationsFor(current);
            switch (light.Policy)
            {
                case AssignmentPolicy.Spread: return sharing > 1;
                case AssignmentPolicy.Concentrate:
                    foreach (int count in occupancy.Values)
                        if (count > sharing) return true;
                    return false;
                default: return false;
            }
        }

        private void TryRedistribute(Building_Searchlight light, int tick)
        {
            alternatives.TryGetValue(light, out var previous);
            bool consecutive = previous.pawn != null && tick - previous.tick == Building_Searchlight.AcquireInterval;
            Pawn alternative = BestCandidate(light, true, consecutive ? previous.pawn : null,
                skipFleeing: !Building_Searchlight.IsFleeing(light.LockedTarget));
            if (alternative == null) ResetRedistribution(light);
            else if (consecutive && alternative == previous.pawn && tick - light.LockSinceTick >= MinimumHoldTicks)
                ChangeLock(light, alternative, tick);
            else alternatives[light] = (alternative, tick);
        }

        private Pawn BestCandidate(Building_Searchlight light, bool redistribute, Pawn previousAlternative, bool skipFleeing = false)
        {
            TargetCandidate best = default;
            bool bestFlees = false;
            int bestRank = 0;
            bool spreads = !light.UsesFixedDetection && light.Policy == AssignmentPolicy.Spread;
            bool gathers = !light.UsesFixedDetection && light.Policy == AssignmentPolicy.Concentrate;
            // The light's own reservation counts here, so groups of equal size never swap lights.
            int currentCount = redistribute ? ReservationsFor(light.LockedTarget) : 0;
            foreach (Pawn pawn in candidates)
            {
                bool flees = Building_Searchlight.IsFleeing(pawn);
                if (flees && (skipFleeing || (best.Pawn != null && !bestFlees))) continue;
                int count = spreads || gathers ? ReservationsFor(pawn) : 0;
                if (redistribute && (gathers ? count <= currentCount : count > 0)) continue;
                int rank = gathers ? -count : count;
                CandidateEvaluationCount++;
                if (!light.TryDescribeCandidate(pawn, out TargetCandidate candidate) || (redistribute && !candidate.Direct))
                    continue;
                if (pawn == previousAlternative) return pawn;
                if (best.Pawn != null && bestFlees == flees && !candidate.Precedes(best, rank, bestRank)) continue;
                best = candidate;
                bestFlees = flees;
                bestRank = rank;
            }
            return best.Pawn;
        }
    }
}
