using System;
using System.Collections.Generic;
using Verse;

namespace DirectedSearchlights
{
    // Watches the things on one map that can cast a shadow, and tells the lamps whose
    // beam a change can affect. SearchlightMap runs it only in precise lighting.
    internal sealed class ShadowCasters
    {
        private readonly Map map;
        private readonly IReadOnlyList<Building_Searchlight> lights;
        private readonly Dictionary<Thing, CellRect> rects = new Dictionary<Thing, CellRect>();
        private readonly List<Pawn> pawns = new List<Pawn>();
        private readonly HashSet<Building_Searchlight> invalidatedThisTick = new HashSet<Building_Searchlight>();
        private int invalidatedTick = int.MinValue;

        internal bool Tracking { get; private set; }
        internal long ShadowInvalidationNotifications { get; private set; }
        internal long ShadowInvalidatedLampCount { get; private set; }

        internal ShadowCasters(Map map, IReadOnlyList<Building_Searchlight> lights)
        {
            this.map = map;
            this.lights = lights;
        }

        // Tracks everything already on the map. Spawns and removals are reported afterwards.
        internal void Start()
        {
            if (Tracking) return;
            foreach (Thing thing in map.listerThings.AllThings) Track(thing);
            Tracking = true;
        }

        internal void Stop()
        {
            rects.Clear();
            pawns.Clear();
            invalidatedThisTick.Clear();
            Tracking = false;
        }

        internal void ThingAdded(Thing thing)
        {
            if (Track(thing)) Invalidate(thing.OccupiedRect());
        }

        internal void ThingRemoved(Thing thing)
        {
            if (rects.TryGetValue(thing, out CellRect oldRect))
            {
                Forget(thing);
                Invalidate(oldRect);
                return;
            }

            if (BeamShadowField.Opacity(thing) > 0f && thing.Position.InBounds(map))
                Invalidate(thing.OccupiedRect());
        }

        private bool Track(Thing thing)
        {
            if (thing == null || thing.Destroyed || !thing.Spawned || thing.Map != map ||
                (thing is not Pawn && BeamShadowField.Opacity(thing) <= 0f)) return false;

            // Keep pawns whose current growth stage gives them zero opacity:
            // their cell moves must still be observed when their body size changes.
            if (thing is Pawn pawn && !rects.ContainsKey(pawn)) pawns.Add(pawn);
            rects[thing] = thing.OccupiedRect();
            return true;
        }

        private void Forget(Thing thing)
        {
            rects.Remove(thing);
            if (thing is Pawn pawn) pawns.Remove(pawn);
        }

        internal void PollPawns()
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.PawnPollCalls);
            OpticsProfiler.Add(OpticsProfileCounter.PawnPollCandidates, pawns.Count);
            using OpticsProfiler.Scope pollingScope = OpticsProfiler.Measure(OpticsProfileStage.PawnPolling);
#endif
            for (int i = pawns.Count - 1; i >= 0; i--)
            {
                Pawn pawn = pawns[i];
                if (pawn.Destroyed || !pawn.Spawned || pawn.Map != map)
                {
                    if (rects.TryGetValue(pawn, out CellRect previousRect))
                        Invalidate(previousRect);
                    Forget(pawn);
                    continue;
                }

                CellRect currentRect = pawn.OccupiedRect();
                if (!rects.TryGetValue(pawn, out CellRect oldRect))
                {
                    rects[pawn] = currentRect;
                    Invalidate(currentRect);
                    continue;
                }
                if (SameRect(oldRect, currentRect)) continue;

                rects[pawn] = currentRect;
                Invalidate(oldRect);
                Invalidate(currentRect);
            }
        }

        private static bool SameRect(CellRect left, CellRect right)
            => left.minX == right.minX && left.minZ == right.minZ &&
                left.maxX == right.maxX && left.maxZ == right.maxZ;

        private void Invalidate(CellRect rect)
        {
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.PawnInvalidationCalls);
            using OpticsProfiler.Scope invalidationScope = OpticsProfiler.Measure(OpticsProfileStage.PawnInvalidation);
#endif
            int minX = Math.Max(0, rect.minX);
            int minZ = Math.Max(0, rect.minZ);
            int maxX = Math.Min(map.Size.x - 1, rect.maxX);
            int maxZ = Math.Min(map.Size.z - 1, rect.maxZ);
            if (minX > maxX || minZ > maxZ) return;
#if OPTICS_PROFILER
            OpticsProfiler.Add(OpticsProfileCounter.PawnInvalidationCells, (maxX - minX + 1) * (maxZ - minZ + 1));
#endif
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                Invalidate(new IntVec3(x, 0, z));
        }

        private void Invalidate(IntVec3 cell)
        {
            if (invalidatedTick != Find.TickManager.TicksGame)
            {
                invalidatedTick = Find.TickManager.TicksGame;
                invalidatedThisTick.Clear();
            }

            ShadowInvalidationNotifications++;
            for (int i = 0; i < lights.Count; i++)
            {
                if (!lights[i].InvalidateShadows(cell) || !invalidatedThisTick.Add(lights[i])) continue;
                ShadowInvalidatedLampCount++;
#if OPTICS_PROFILER
                OpticsProfiler.Add(OpticsProfileCounter.DistinctLampInvalidations);
#endif
            }
        }
    }
}
