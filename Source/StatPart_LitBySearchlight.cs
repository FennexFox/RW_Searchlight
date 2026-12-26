using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    /// <summary>
    /// Raises Combat Extended's suppressability of a hostile by how much searchlights make it stand out from the dark.
    /// Patches/CombatExtended.xml adds it, so it does not run without Combat Extended.
    /// </summary>
    public sealed class StatPart_LitBySearchlight : StatPart
    {
        // The most that light other than the sky and sun lamps can add to the game's ground glow.
        private const float FullContrast = 0.5f;

        /// <summary>Whether the patch found Combat Extended's stat. Defs must be loaded.</summary>
        internal static bool Installed =>
            DefDatabase<StatDef>.GetNamedSilentFail("Suppressability")?.parts?.Any(part => part is StatPart_LitBySearchlight) == true;

        public override void TransformValue(StatRequest req, ref float val) => val *= Factor(req);

        public override string ExplanationPart(StatRequest req)
        {
            float factor = Factor(req);
            return factor > 1f ? "DS_LitBySearchlight".Translate() + ": x" + factor.ToStringPercent() : null;
        }

        private static float Factor(StatRequest req)
        {
            float largest = SearchlightSettings.SuppressionMultiplier;
            if (largest <= 1f || !(req.Thing is Pawn pawn) || !pawn.Spawned) return 1f;
            float contrast = LightingIntegration.AddedGlow(pawn.Map, pawn.Position);
            if (contrast <= 0f || !pawn.HostileTo(Faction.OfPlayer)) return 1f;
            return Mathf.Lerp(1f, largest, contrast / FullContrast);
        }
    }
}
