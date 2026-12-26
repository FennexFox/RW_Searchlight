using System;
using System.Linq;
using Verse;

/// <summary>Records letters and pauses, because a paused game stops the test clock until the run times out.</summary>
internal sealed class PauseRecorder
{
    private string previous = "";

    internal void Update(Action<string> write)
    {
        if (Current.ProgramState != ProgramState.Playing || Find.TickManager == null) return;
        TickManager ticks = Find.TickManager;
        string letters = string.Join(",", Find.LetterStack.LettersListForReading
            .Select(letter => letter.def.defName + "/" + letter.def.pauseMode + ":" + letter.Label));
        string windows = string.Join(",", Find.WindowStack.Windows
            .Where(window => window.forcePause).Select(window => window.GetType().Name));
        string state = !ticks.Paused && letters.Length == 0 ? "" :
            "paused=" + ticks.Paused + "; forcePaused=" + ticks.ForcePaused + "; speed=" + ticks.CurTimeSpeed +
            "; automaticPauseMode=" + Prefs.AutomaticPauseMode + "; pausingWindows=" + windows + "; letters=" + letters;
        if (state == previous) return;
        previous = state;
        write("game-state; tick=" + ticks.TicksGame + "; " + (state.Length == 0 ? "running; letters=" : state));
    }
}
