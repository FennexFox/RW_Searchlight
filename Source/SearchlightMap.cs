using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace DirectedSearchlights
{
    public sealed class SearchlightMap : MapComponent
    {
        private static readonly IComparer<Building_Searchlight> ById = Comparer<Building_Searchlight>.Create(
            (first, second) => first.thingIDNumber.CompareTo(second.thingIDNumber));
        private readonly List<Building_Searchlight> lights = new List<Building_Searchlight>();
        private readonly TargetCoordinator targets;
        private readonly DetectionAlerts alerts;
        private SearchlightLightingGame lightingGame;
        private BeamLightingMap lighting;
        private bool restoring;
        private readonly bool usesAtmosphereOverhaul;
        private int lastSolarTick = int.MinValue;
        private bool sunAboveHorizon;
        private ThingListChangedCallbacks obstacleCallbacks;
        private int edificeRevision;
        private readonly ShadowCasters shadowCasters;
        private int lastShadowPollTick = int.MinValue;

        public SearchlightMap(Map map) : base(map)
        {
            usesAtmosphereOverhaul = LoadedModManager.RunningModsListForReading.Any(mod =>
                string.Equals(mod.PackageIdPlayerFacing, "acutus.AtmosphereOverhaul.release", StringComparison.OrdinalIgnoreCase));
            alerts = new DetectionAlerts(map);
            targets = new TargetCoordinator(map, ReportAcquisition);
            shadowCasters = new ShadowCasters(map, lights);
        }

        internal bool IsDaylight
        {
            get
            {
                if (!usesAtmosphereOverhaul) return GenLocalDate.HourOfDay(map) is >= 6 and < 18;
                int tick = Find.TickManager.TicksAbs;
                if (lastSolarTick != tick)
                {
                    // AO maps sin(solar elevation) from [-0.05, 0.7] to celestial glow [0, 1].
                    // At the horizon that glow is 1/15, independent of weather and artificial light.
                    sunAboveHorizon = GenCelestial.CelestialSunGlow(map, tick) > 1f / 15f;
                    lastSolarTick = tick;
                }
                return sunAboveHorizon;
            }
        }

        internal int ReservationCount => targets.ReservationCount;
        internal bool PreciseLighting => (lightingGame ??= Current.Game.GetComponent<SearchlightLightingGame>())?.CurrentMode
            == SearchlightLightingMode.PreciseField;
        internal BeamLightingMap Lighting => lighting ??= new BeamLightingMap(map);
        internal void WithdrawField(Building_Searchlight light) => lighting?.Withdraw(light);

        internal void WithdrawLighting()
        {
            lighting?.Clear();
            foreach (Building_Searchlight light in lights) light.RemoveSpot();
        }

        internal void RestoreLighting()
        {
            foreach (Building_Searchlight light in lights) light.RefreshBeamAndSpot();
        }
        internal int ReservationsFor(Pawn pawn) => targets.ReservationsFor(pawn);
        internal int CandidateSnapshotBuildCount => targets.CandidateSnapshotBuildCount;
        internal int CandidateEvaluationCount => targets.CandidateEvaluationCount;

        internal int EdificeRevision
        {
            get
            {
                if (obstacleCallbacks == null)
                    EnsureThingCallbacks();
                return edificeRevision;
            }
        }

        private void EnsureThingCallbacks()
        {
            if (obstacleCallbacks != null) return;
            obstacleCallbacks = map.thingListChangedCallbacks;
            obstacleCallbacks.onThingAdded += ThingAdded;
            obstacleCallbacks.onThingRemoved += ThingRemoved;
        }

        private void ThingAdded(Thing thing)
        {
            EdificeChanged(thing);
            if (PreciseLighting) shadowCasters.ThingAdded(thing);
        }

        private void ThingRemoved(Thing thing)
        {
            EdificeChanged(thing);
            if (PreciseLighting) shadowCasters.ThingRemoved(thing);
        }

        private void EdificeChanged(Thing thing)
        {
            if (thing is Building && thing.def.IsEdifice()) edificeRevision++;
        }

        internal void SetPreciseShadowTracking(bool enabled)
        {
            lastShadowPollTick = int.MinValue;
            shadowCasters.Stop();
            if (enabled) StartShadowTracking();
        }

        private void StartShadowTracking()
        {
            EnsureThingCallbacks();
            shadowCasters.Start();
        }

        public void Register(Building_Searchlight light) => Register(light, false);

        internal void Register(Building_Searchlight light, bool respawningAfterLoad)
        {
            int index = lights.BinarySearch(light, ById);
            if (index < 0) lights.Insert(~index, light);
            restoring |= respawningAfterLoad;
        }

        public void Unregister(Building_Searchlight light)
        {
            WithdrawField(light);
            targets.ChangeLock(light, null, -1);
            targets.ResetRedistribution(light);
            lights.Remove(light);
        }

        public override void FinalizeInit()
        {
            if (PreciseLighting) StartShadowTracking();
            if (!restoring) return;
            int tick = Find.TickManager.TicksGame;
            foreach (Building_Searchlight light in lights) targets.Reconcile(light, tick);
            alerts.Restored(lights);
            restoring = false;
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars) restoring = true;
            alerts.ExposeData();
        }

        public override void MapComponentTick() => alerts.Tick(Find.TickManager.TicksGame, lights);

        // Poll once before any lamp samples its beam. This also catches moves
        // made between simulation ticks, after the previous map post-tick.
        internal void BeforeLightTick(int tick)
        {
            if (lastShadowPollTick != tick)
            {
                lastShadowPollTick = tick;
                if (PreciseLighting)
                {
                    StartShadowTracking();
                    shadowCasters.PollPawns();
                }
                else if (shadowCasters.Tracking) SetPreciseShadowTracking(false);
            }
            targets.Tick(tick, lights);
        }

        internal void Reconcile(Building_Searchlight light, int tick) => targets.Reconcile(light, tick);
        internal void ChangeLock(Building_Searchlight light, Pawn pawn, int tick) => targets.ChangeLock(light, pawn, tick);
        internal void ResetRedistribution(Building_Searchlight light) => targets.ResetRedistribution(light);

        private void ReportAcquisition(Building_Searchlight light, Pawn pawn, int tick)
        {
            if (!restoring) alerts.Acquired(light, pawn, tick);
        }

        public override void MapComponentDraw()
        {
            if (Find.CurrentMap != map) return;
            CellRect view = Find.CameraDriver.CurrentViewRect;
            foreach (Building_Searchlight light in lights)
                if (light.BeamVisibleIn(view)) light.DrawBeam();
            alerts.Draw(lights);
        }

        public override void MapRemoved()
        {
            WithdrawLighting();
            LightingIntegration.ForgetMap(map);
            if (obstacleCallbacks != null)
            {
                obstacleCallbacks.onThingAdded -= ThingAdded;
                obstacleCallbacks.onThingRemoved -= ThingRemoved;
                obstacleCallbacks = null;
            }
            foreach (Building_Searchlight light in lights)
            {
                light.ApplyLock(null, -1);
                light.DisposeBeam();
            }
            lights.Clear();
            targets.Clear();
            alerts.Clear();
            shadowCasters.Stop();
        }
    }
}
