using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    /// <summary>Adds the searchlights' sparse per-cell light to the glow grid's accumulated glow.</summary>
    [StaticConstructorOnStartup]
    internal static class LightingIntegration
    {
        private static readonly ConditionalWeakTable<GlowGrid, MapState> States =
            new ConditionalWeakTable<GlowGrid, MapState>();

        [ThreadStatic] private static bool withoutSearchlights;

        /// <summary>While set, this thread reads the game's light as if there were no searchlights. Always restore it.</summary>
        internal static bool WithoutSearchlights { get => withoutSearchlights; set => withoutSearchlights = value; }

        /// <summary>False when the glow grid could not be patched. The startup log has the reason.</summary>
        internal static bool Available { get; }

        static LightingIntegration()
        {
            try
            {
                Patch();
                Available = true;
            }
            catch (Exception exception)
            {
                Log.Error("[Directed Searchlights] Could not patch GlowGrid on RimWorld " + VersionControl.CurrentVersionString +
                    ". Searchlight beams are drawn but light nothing, and do not make pawns easier to suppress. " + exception);
            }
        }

        private static void Patch()
        {
            MethodInfo update = GlowGridMethod(nameof(GlowGrid.GlowGridUpdate_First));
            MethodInfo accumulatedGlow = GlowGridMethod("GetAccumulatedGlowAt", typeof(int), typeof(bool));
            var harmony = new Harmony("directedsearchlights.lighting");
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(LightingIntegration), nameof(GlowGridUpdatePrefix)));
            harmony.Patch(accumulatedGlow, postfix: new HarmonyMethod(typeof(LightingIntegration), nameof(AccumulatedGlowPostfix)));
        }

        private static MethodInfo GlowGridMethod(string name, params Type[] parameters) =>
            AccessTools.DeclaredMethod(typeof(GlowGrid), name, parameters) ??
            throw new MissingMethodException("GlowGrid." + name + "(" + string.Join(", ", parameters.Select(type => type.Name)) +
                ") was not found. This version of Directed Searchlights does not support this game version.");

        /// <summary>
        /// The published grayscale value of each lit cell. Only the simulation changes it,
        /// through <see cref="SetCells"/> and <see cref="ClearMap"/>, so the simulation can
        /// read it without the lock. Other readers must hold the lock, as the glow getter does.
        /// </summary>
        internal static Dictionary<int, byte> CellMaximums(Map map) => GetState(map).Intensities;

        /// <summary>Whether a searchlight lights a cell, however bright it is without.</summary>
        internal static bool IsLit(Map map, IntVec3 cell)
        {
            if (!Available || !States.TryGetValue(map.glowGrid, out var state)) return false;
            lock (state) return state.Intensities.ContainsKey(map.cellIndices.CellToIndex(cell));
        }

        /// <summary>
        /// How much brighter the searchlights make a cell for the game: its ground glow with them minus the glow without.
        /// The game works out both, so sky, other lamps, caps and vacuum count as they do everywhere else.
        /// </summary>
        internal static float AddedGlow(Map map, IntVec3 cell)
        {
            if (!IsLit(map, cell)) return 0f;
            float with = map.glowGrid.GroundGlowAt(cell);
            bool previous = withoutSearchlights;
            withoutSearchlights = true;
            try { return with - map.glowGrid.GroundGlowAt(cell); }
            finally { withoutSearchlights = previous; }
        }

        // The simulation owns the change buffer. Queries see a complete published pose.
        // Zero removes a cell. Changed cells are dirtied on the GlowGrid's update thread.
        internal static void SetCells(Map map, Dictionary<int, byte> changes)
        {
            if (changes.Count == 0) return;
            var state = GetState(map);
            lock (state)
            {
                foreach (var entry in changes) state.Set(entry.Key, entry.Value);
            }
        }

        private static MapState GetState(Map map) => States.TryGetValue(map.glowGrid, out var state)
            ? state : AddState(map);

        private static MapState AddState(Map map) => States.GetValue(map.glowGrid, _ => new MapState(map));

        /// <summary>Removes all cells and returns how many there were.</summary>
        internal static int ClearMap(Map map)
        {
            if (map?.glowGrid == null || !States.TryGetValue(map.glowGrid, out var state)) return 0;
            lock (state)
            {
                int count = state.Intensities.Count;
                foreach (int index in state.Intensities.Keys) state.Pending.Add(index);
                state.Intensities.Clear();
                return count;
            }
        }

        internal static bool MeasureFlush { get; set; }
        internal static long FlushTicks(Map map) =>
            States.TryGetValue(map.glowGrid, out var state) ? state.FlushTicks : 0L;

        internal static bool HasMapState(Map map) => States.TryGetValue(map.glowGrid, out _);

        internal static void ForgetMap(Map map) => States.Remove(map.glowGrid);

        private static void AccumulatedGlowPostfix(GlowGrid __instance, int index, ref Color32 __result)
        {
            if (!States.TryGetValue(__instance, out var state)) return;
            byte intensity;
            lock (state)
                if (!state.Intensities.TryGetValue(index, out intensity)) return;
            if (withoutSearchlights) return;
            if (state.Map.terrainGrid.TerrainAt(index).exposesToVacuum) return;
            if (__result.r < intensity) __result.r = intensity;
            if (__result.g < intensity) __result.g = intensity;
            if (__result.b < intensity) __result.b = intensity;
        }

        private static void GlowGridUpdatePrefix(GlowGrid __instance)
        {
            if (!States.TryGetValue(__instance, out var state)) return;
            lock (state)
            {
                if (state.Pending.Count == 0 || state.Draining.Count != 0) return;
                (state.Draining, state.Pending) = (state.Pending, state.Draining);
            }
            long start = MeasureFlush ? Stopwatch.GetTimestamp() : 0L;
            try
            {
                var map = state.Map;
                foreach (int index in state.Draining)
                {
                    var cell = map.cellIndices.IndexToCell(index);
                    // Only our read-side overlay changed. Vanilla's flood buffers
                    // remain valid. Shared corner vertices can lie in another section.
                    map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.GroundGlow, true, false);
                    map.events.Notify_GlowChanged(cell);
                }
            }
            finally
            {
                state.Draining.Clear();
                if (start != 0L) state.FlushTicks += Stopwatch.GetTimestamp() - start;
            }
        }

        private sealed class MapState
        {
            internal readonly Map Map;
            internal readonly Dictionary<int, byte> Intensities = new Dictionary<int, byte>();
            internal HashSet<int> Pending = new HashSet<int>();
            internal HashSet<int> Draining = new HashSet<int>();
            internal long FlushTicks;

            internal MapState(Map map) { Map = map; }

            internal void Set(int index, byte intensity)
            {
                Intensities.TryGetValue(index, out byte previous);
                if (intensity == previous) return;
                if (intensity == 0) Intensities.Remove(index);
                else Intensities[index] = intensity;
                Pending.Add(index);
            }
        }
    }
}
