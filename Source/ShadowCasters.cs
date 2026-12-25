using System;
using System.Collections.Generic;
using Verse;

namespace DirectedSearchlights
{
    // Watches the things on one map that can cast a shadow, and tells the lamps whose
    // beam a change can affect.
    internal sealed class ShadowCasters
    {
        private readonly Map map;
        private readonly IReadOnlyList<Building_Searchlight> lights;
        private readonly Dictionary<Thing, CellRect> rects = new Dictionary<Thing, CellRect>();
        private readonly List<Pawn> pawns = new List<Pawn>();
        // How each of those pawns stood when it was last looked at, in the same order.
        private readonly List<Stature> statures = new List<Stature>();
        private readonly HashSet<Building_Searchlight> invalidatedThisTick = new HashSet<Building_Searchlight>();
        // Ticks between two looks at how a pawn stands.
        private const int StatureInterval = 8;
        private int invalidatedTick = int.MinValue;

        private bool tracking;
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
            if (tracking) return;
            foreach (Thing thing in map.listerThings.AllThings) Track(thing);
            tracking = true;
        }

        internal void Stop()
        {
            rects.Clear();
            pawns.Clear();
            statures.Clear();
            invalidatedThisTick.Clear();
            tracking = false;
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
            if (thing is Pawn pawn && !rects.ContainsKey(pawn))
            {
                pawns.Add(pawn);
                statures.Add(PawnStature.Of(pawn));
            }
            rects[thing] = thing.OccupiedRect();
            return true;
        }

        private void Forget(Thing thing)
        {
            rects.Remove(thing);
            int index = thing is Pawn pawn ? pawns.IndexOf(pawn) : -1;
            if (index < 0) return;
            pawns.RemoveAt(index);
            statures.RemoveAt(index);
        }

        // Where every pawn is drawn in this frame. The game moves only the pawns in view, but a shadow
        // can be in view when its pawn is not.
        internal void CollectDrawnPawns(List<DrawnPawn> drawn)
        {
            drawn.Clear();
            foreach (Pawn pawn in pawns)
            {
                if (pawn.Destroyed || !pawn.Spawned || pawn.Map != map) continue;
                IntVec3 cell = pawn.Position;
                float x = cell.x, z = cell.z;
                PawnTweener tweener = pawn.Drawer.tweener;
                tweener.PreDrawPosCalculation();
                float drawnX = tweener.TweenedPos.x - 0.5f, drawnZ = tweener.TweenedPos.z - 0.5f;
                // A standing pawn settles in its cell, where its shadow agrees with the sampled light.
                if (pawn.pather.Moving || Math.Abs(drawnX - x) + Math.Abs(drawnZ - z) > 0.02f)
                {
                    x = drawnX;
                    z = drawnZ;
                }
                drawn.Add(new DrawnPawn(pawn, x, z));
            }
        }

        internal void PollPawns(int tick)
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

                // A pawn that lies down or gets up casts another shadow and is lit at another height.
                // Looking at each pawn now and then is soon enough, and keeps this loop short.
                bool changedStature = false;
                if ((tick + i) % StatureInterval == 0)
                {
                    Stature stature = PawnStature.Of(pawn);
                    changedStature = stature != statures[i];
                    statures[i] = stature;
                }
                CellRect currentRect = pawn.OccupiedRect();
                if (!rects.TryGetValue(pawn, out CellRect oldRect))
                {
                    rects[pawn] = currentRect;
                    Invalidate(currentRect);
                    continue;
                }
                if (SameRect(oldRect, currentRect))
                {
                    if (changedStature) Invalidate(currentRect);
                    continue;
                }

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

    // A pawn and the point it is drawn at, in cells.
    internal readonly struct DrawnPawn
    {
        internal readonly Pawn Pawn;
        internal readonly float X, Z;

        internal DrawnPawn(Pawn pawn, float x, float z)
        {
            Pawn = pawn;
            X = x;
            Z = z;
        }
    }
}
