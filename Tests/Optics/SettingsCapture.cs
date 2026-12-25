using System;
using System.IO;
using DirectedSearchlights;
using RimWorld;
using UnityEngine;
using Verse;

namespace SearchlightOpticsHarness
{
    /// <summary>Opens this mod's settings window and saves a picture of it, in the language the runner chose.</summary>
    public sealed class SettingsCapture : GameComponent
    {
        private int firstFrame = -1;
        private bool finished;

        public SettingsCapture(Game game) { }

        public override void GameComponentUpdate()
        {
            if (finished || !Yard.Selected("settings") || Find.CurrentMap == null) return;
            if (firstFrame < 0)
            {
                firstFrame = Time.frameCount;
                Yard.Write("created; assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D"));
            }
            int frame = Time.frameCount - firstFrame;
            string picture = Path.Combine(GenFilePaths.SaveDataFolderPath, "settings.png");
            if (frame == 200)
            {
                Find.WindowStack.Add(new Dialog_ModSettings(LoadedModManager.GetMod<SearchlightsMod>()));
                string tooltip = "DS_LitPawnsEasierToSuppressDesc".Translate();
                Yard.Write($"language={LanguageDatabase.activeLanguage.folderName}; tooltipHeight={Text.CalcHeight(tooltip, 260f)}");
            }
            if (frame == 230) ScreenCapture.CaptureScreenshot(picture);
            bool saved = frame > 240 && File.Exists(picture) && new FileInfo(picture).Length > 0;
            if (!saved && frame < 3000) return;
            finished = true;
            Yard.Write((saved ? "PASS; picture=" : "FAIL; no picture at ") + picture);
            Application.Quit(saved ? 0 : 1);
        }
    }
}
