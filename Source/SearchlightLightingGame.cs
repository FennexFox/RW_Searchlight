using Verse;

namespace DirectedSearchlights
{
    // Saves from earlier versions list this component, sometimes with a "searchlightLightingMode"
    // value. The mode no longer exists and the value is ignored. Without this class, loading
    // those saves would log an error.
    public sealed class SearchlightLightingGame : GameComponent
    {
        public SearchlightLightingGame(Game game) { }
    }
}
