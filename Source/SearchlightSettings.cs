using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    public sealed class SearchlightSettings : ModSettings
    {
        private float diameter = 4f;
        private DetectionAlertMode defaultAlertMode = DetectionAlertMode.Visual;
        private bool crouchingCounts;
        public static float Diameter => SearchlightsMod.Settings?.diameter ?? 4f;
        public static DetectionAlertMode DefaultAlertMode =>
            SearchlightsMod.Settings?.defaultAlertMode ?? DetectionAlertMode.Visual;

        /// <summary>Whether pawns that Combat Extended treats as crouching are lower, although they are drawn standing.</summary>
        internal static bool CrouchingCounts => SearchlightsMod.Settings?.crouchingCounts ?? false;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref diameter, "beamDiameter", 4f);
            Scribe_Values.Look(ref defaultAlertMode, "defaultAlertMode", DetectionAlertMode.Visual);
            Scribe_Values.Look(ref crouchingCounts, "crouchingCounts", false);
            diameter = float.IsNaN(diameter) ? 4f : Mathf.Clamp(diameter, 2f, 6f);
        }

        internal void Draw(Rect bounds)
        {
            var listing = new Listing_Standard();
            listing.Begin(bounds);
            if (!LightingIntegration.Available)
            {
                listing.Label("DS_LightingUnavailable".Translate());
                listing.Gap();
            }
            listing.Label("DS_BeamDiameter".Translate(diameter.ToString("0.0")));
            diameter = Mathf.Round(listing.Slider(diameter, 2f, 6f) * 10f) / 10f;
            listing.Gap();
            if (listing.ButtonTextLabeled("DS_DefaultAlertMode".Translate(),
                (CoordinationOptions.AlertModeKey + defaultAlertMode).Translate()))
            {
                CoordinationOptions.Show<DetectionAlertMode>(CoordinationOptions.AlertModeKey,
                    choice => choice == defaultAlertMode, choice => defaultAlertMode = choice);
            }
            if (PawnStature.KnowsCrouching)
            {
                listing.Gap();
                listing.CheckboxLabeled("DS_CrouchingCounts".Translate(), ref crouchingCounts, "DS_CrouchingCountsDesc".Translate());
            }
            listing.End();
        }
    }

    public sealed class SearchlightsMod : Mod
    {
        internal static SearchlightSettings Settings { get; private set; }
        public SearchlightsMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<SearchlightSettings>();
        }
        public override string SettingsCategory() => "Directed Searchlights";
        public override void DoSettingsWindowContents(Rect inRect) => Settings.Draw(inRect);
    }
}
