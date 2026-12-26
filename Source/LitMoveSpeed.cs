using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace DirectedSearchlights
{
    /// <summary>
    /// Keeps searchlights from making hostiles walk faster. The game slows humanlike pawns in the dark, so a beam would
    /// take that away. Hostiles walk as fast as they would without searchlights. Sky and other lamps count as usual.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class LitMoveSpeed
    {
        static LitMoveSpeed()
        {
            if (!LightingIntegration.Available) return;
            var harmony = new Harmony("directedsearchlights.movespeed");
            try
            {
                // The game's private methods that read the glow are small enough to be inlined, so patch their callers.
                foreach (string name in new[] { nameof(StatPart.TransformValue), nameof(StatPart.ExplanationPart) })
                {
                    MethodInfo method = AccessTools.DeclaredMethod(typeof(StatPart_Glow), name) ??
                        throw new MissingMethodException("StatPart_Glow." + name + " was not found.");
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(LitMoveSpeed), nameof(Prefix)),
                        finalizer: new HarmonyMethod(typeof(LitMoveSpeed), nameof(Finalizer)));
                }
            }
            catch (Exception exception)
            {
                // With only one of the two patched, the speed and its explanation would disagree.
                harmony.UnpatchAll(harmony.Id);
                Log.Error("[Directed Searchlights] Could not patch StatPart_Glow on RimWorld " + VersionControl.CurrentVersionString +
                    ". Hostiles lit by a searchlight may walk faster in the dark. " + exception);
            }
        }

        private static void Prefix(StatPart_Glow __instance, StatRequest req, out bool __state)
        {
            __state = LightingIntegration.WithoutSearchlights;
            if (__instance.parentStat == StatDefOf.MoveSpeed && req.Thing is Pawn pawn && pawn.Spawned &&
                LightingIntegration.IsLit(pawn.Map, pawn.Position) && pawn.HostileTo(Faction.OfPlayer))
                LightingIntegration.WithoutSearchlights = true;
        }

        private static void Finalizer(bool __state) => LightingIntegration.WithoutSearchlights = __state;
    }
}
