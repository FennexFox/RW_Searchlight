using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightLightingHarness
{
    /// <summary>Checks two lit maps, map removal, a failed glow grid patch, and loading saves from earlier versions.</summary>
    public sealed class LightingLifecycleCheck : GameComponent
    {
        private const string SaveName = "searchlight-lighting-lifecycle";
        private readonly string output;
        private readonly string phase;
        private readonly bool patchFails;
        private int readyTick;
        private int stage;
        private int unloadCycle;
        private bool finished;
        private readonly PauseRecorder pauseRecorder = new PauseRecorder();
        private Map home;
        private Map away;
        private Pawn homePawn;
        private Pawn awayPawn;
        private Building_Searchlight homeLamp;
        private Building_Searchlight awayLamp;
        private IntVec3 homeOrigin;
        private IntVec3 awayOrigin;

        public LightingLifecycleCheck(Game game)
        {
            GenCommandLine.TryGetCommandLineArg("ds-lifecycle-output", out output);
            GenCommandLine.TryGetCommandLineArg("ds-lifecycle-phase", out phase);
            patchFails = PatchFailureMod.Requested;
        }

        public override void GameComponentUpdate()
        {
            if (!finished && !string.IsNullOrEmpty(output)) pauseRecorder.Update(Record);
            if (finished || string.IsNullOrEmpty(output) || Current.ProgramState != ProgramState.Playing ||
                Find.CurrentMap == null || (stage != 0 && Find.TickManager.TicksGame < readyTick))
                return;

            try
            {
                if (phase.StartsWith("reload")) VerifyLoadedSave();
                else if (patchFails && stage != 0) VerifyUnlit();
                else if (stage == 0) PrepareLifecycle();
                else RunLifecycle();
            }
            catch (Exception ex)
            {
                Finish("FAIL " + ex);
            }
        }

        private void PrepareLifecycle()
        {
            home = Find.CurrentMap;
            Record($"game={VersionControl.CurrentVersionString}; assemblyMvid={typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId:D}");
            homeOrigin = home.Center;
            ClearArea(home, homeOrigin, 26);
            home.weatherManager.TransitionTo(WeatherDefOf.Clear);
            homeLamp = SpawnLamp(home, homeOrigin);
            homePawn = SpawnHeldPawn(home, homeOrigin + new IntVec3(10, 0, 0));
            if (patchFails)
            {
                homeLamp.SetMode(SearchlightMode.Fixed);
                SetAim(homeLamp, homeOrigin);
                Find.CameraDriver.SetRootPosAndSize(homeOrigin.ToVector3Shifted(), 24f);
                stage = 1;
                readyTick = Find.TickManager.TicksGame + 100;
                return;
            }

            PrepareAwayMap();
        }

        private void PrepareAwayMap()
        {
            var neighbors = new List<PlanetTile>();
            Find.WorldGrid.GetTileNeighbors(home.Tile, neighbors);
            PlanetTile tile = neighbors.First(t => !Find.World.Impassable(t) && Find.WorldObjects.MapParentAt(t) == null);
            away = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(70, 1, 70), WorldObjectDefOf.Site);
            awayOrigin = away.Center;
            ClearArea(away, awayOrigin, 26);
            awayPawn = SpawnHeldPawn(away, awayOrigin + new IntVec3(10, 0, 0));
            awayLamp = SpawnLamp(away, awayOrigin);
            homeLamp.SetMode(SearchlightMode.Fixed);
            awayLamp.SetMode(SearchlightMode.Fixed);
            SetAim(homeLamp, homeOrigin);
            SetAim(awayLamp, awayOrigin);
            Current.Game.CurrentMap = away;
            stage = 1;
            readyTick = Find.TickManager.TicksGame + 100;
        }

        private void RunLifecycle()
        {
            CheckPawnLit(home, homeOrigin, homePawn, "home map while viewing away map");
            CheckPawnLit(away, awayOrigin, awayPawn, "away map while viewing away map");

            Current.Game.CurrentMap = home;
            CheckPawnLit(home, homeOrigin, homePawn, "home map after camera switch");
            CheckPawnLit(away, awayOrigin, awayPawn, "away map after camera switch");

            System.WeakReference<Map> weakMap = RemoveAwayMap();
            CheckPawnLit(home, homeOrigin, homePawn, "home lighting remains after away map removal");
            unloadCycle++;
            RecordCollectedMap(unloadCycle, weakMap);
            if (unloadCycle < 3)
            {
                PrepareAwayMap();
                return;
            }

            SaveFixture();
        }

        // The runner rewrites the lighting component in this save to match earlier versions.
        private void SaveFixture()
        {
            GameDataSaveLoader.SaveGame(SaveName);
            var savePath = GenFilePaths.FilePathForSavedGame(SaveName);
            Check(File.Exists(savePath) && new FileInfo(savePath).Length > 0, "saved the isolated fixture");
            Record("saved=" + savePath);
            Finish("PASS fresh");
        }

        private void VerifyUnlit()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Check(!Available, "the glow grid patch failed as requested");
            var errors = Log.Messages.Where(message => message.type == LogMessageType.Error &&
                message.text.StartsWith("[Directed Searchlights]")).ToList();
            foreach (var error in errors) Record("logged error: " + error.text.Split('\n')[0]);
            Check(errors.Count == 1 && errors[0].text.Contains("Could not patch GlowGrid"), "the mod logged the failed patch once and nothing else");
            Check(homeLamp.IsOperating && Math.Abs(homeLamp.AimRange - 20f) < 0.05f, "the lamp runs and aims");
            object renderer = typeof(Building_Searchlight).GetField("beamRenderer", flags).GetValue(homeLamp);
            var mesh = (Mesh)renderer.GetType().GetField("mesh", flags).GetValue(renderer);
            Check(mesh != null && mesh.vertexCount > 0, "the beam is drawn");
            Check(homePawn.Position == homeOrigin + new IntVec3(10, 0, 0), "the held pawn stands in the beam");
            Check(Artificial(home, homePawn.Position) == 0f && Artificial(home, homeOrigin + new IntVec3(20, 0, 0)) == 0f,
                "the beam lights nothing");
            Check(!HasAdapterMapState(home), "no light is queued for a glow grid that cannot show it");
            Record($"unlit; meshVertices={mesh.vertexCount}; pawnGlow={Artificial(home, homePawn.Position):F4}");
            SaveFixture();
        }

        private void VerifyLoadedSave()
        {
            home = Find.CurrentMap;
            Record($"game={VersionControl.CurrentVersionString}; assemblyMvid={typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId:D}");
            Check(Available, "the glow grid is patched");
            GameplayLightingCheck.CheckNoLoadErrors(Record);
            homeLamp = home.listerThings.AllThings.OfType<Building_Searchlight>().Single();
            IntVec3 origin = homeLamp.Position;
            homePawn = home.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.Position == origin + new IntVec3(10, 0, 0));
            CheckPawnLit(home, origin, homePawn, "loaded map");
            Finish("PASS " + phase);
        }

        private static bool Available => (bool)typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.LightingIntegration")
            .GetProperty("Available", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

        private static void CheckPawnLit(Map map, IntVec3 origin, Pawn pawn, string label)
        {
            IntVec3 emptyLane = origin + new IntVec3(5, 0, 0);
            IntVec3 endpoint = origin + new IntVec3(20, 0, 0);
            Check(pawn != null && pawn.Spawned && pawn.Map == map && pawn.Position == origin + new IntVec3(10, 0, 0),
                label + " retains its held pawn in the beam");
            Check(Artificial(map, pawn.Position) > 0.01f, label + " lights the pawn-local sample");
            Check(Artificial(map, emptyLane) < 0.01f, label + " leaves empty mid-beam ground dark");
            float endpointGlow = Artificial(map, endpoint);
            Check(endpointGlow < 0.01f,
                $"{label} leaves the endpoint dark (ground glow={endpointGlow:F4}, pawn={endpoint.GetFirstPawn(map)})");
        }

        private System.WeakReference<Map> RemoveAwayMap()
        {
            Map removed = away;
            SearchlightMap controller = removed.GetComponent<SearchlightMap>();
            System.WeakReference<Map> weakMap = new System.WeakReference<Map>(removed);
            Check(awayLamp != null && awayLamp.Spawned && LightCount(controller) == 1,
                "away lamp remains registered when normal map removal begins");
            Check(HasAdapterMapState(removed), "active map has an adapter state before unloading");
            IDictionary published = PublishedCells(removed);
            Check(published.Count > 0 && LampSampleCount(controller) == 1,
                "active map has published cells before unloading (count=" + published.Count + ")");
            MapParent parent = removed.Parent;
            Current.Game.DeinitAndRemoveMap(removed, false);
            if (parent != null && !parent.Destroyed) parent.Destroy();
            Check(!Find.Maps.Contains(removed), "second map removed from the game");
            Check(published.Count == 0 && LampSampleCount(controller) == 0, "removed map released its sparse lighting samples");
            Check(ShadowPawnCount(controller) == 0, "removed map released tracked pawn references");
            Check(LightCount(controller) == 0, "removed map released registered lamp references");
            Check(!HasAdapterMapState(removed), "removed map was forgotten by the glow-grid adapter");
            awayLamp = null;
            awayPawn = null;
            away = null;
            return weakMap;
        }

        private void RecordCollectedMap(int cycle, System.WeakReference<Map> weakMap)
        {
            long bytesBefore = GC.GetTotalMemory(false);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long bytesAfter = GC.GetTotalMemory(false);
            bool retained = weakMap.TryGetTarget(out _);
            Record($"map unload cycle={cycle}; managedBytesBeforeGc={bytesBefore}; managedBytesAfterGc={bytesAfter}; weakMapRetainedByGame={retained}");
        }

        private static bool HasAdapterMapState(Map map) => (bool)InvokeAdapter("HasMapState", map);
        private static IDictionary PublishedCells(Map map) => (IDictionary)InvokeAdapter("CellMaximums", map);

        private static object InvokeAdapter(string name, Map map)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            Type adapter = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.LightingIntegration");
            MethodInfo method = adapter?.GetMethod(name, flags);
            if (method == null) throw new MissingMethodException("LightingIntegration." + name + "(Map)");
            return method.Invoke(null, new object[] { map });
        }

        private static int LampSampleCount(SearchlightMap controller)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            FieldInfo lightingField = typeof(SearchlightMap).GetField("lighting", flags);
            Check(lightingField != null, "lighting field can be reflected");
            object mapLighting = lightingField.GetValue(controller);
            Check(mapLighting != null, "map lighting state exists");
            FieldInfo samplesField = mapLighting.GetType().GetField("lamps", flags);
            Check(samplesField != null, "lamp samples can be reflected");
            object samples = samplesField.GetValue(mapLighting);
            Check(samples is IDictionary, "lamp samples are a reflected dictionary");
            return ((IDictionary)samples).Count;
        }

        private static int LightCount(SearchlightMap controller)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object lights = typeof(SearchlightMap).GetField("lights", flags)?.GetValue(controller);
            return lights is ICollection collection ? collection.Count : -1;
        }

        private static int ShadowPawnCount(SearchlightMap controller)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object casters = typeof(SearchlightMap).GetField("shadowCasters", flags)?.GetValue(controller);
            object pawns = casters?.GetType().GetField("pawns", flags)?.GetValue(casters);
            return pawns is ICollection collection ? collection.Count : -1;
        }

        private static Building_Searchlight SpawnLamp(Map map, IntVec3 cell)
        {
            Building_Searchlight lamp = (Building_Searchlight)GenSpawn.Spawn(
                DefDatabase<ThingDef>.GetNamed("DS_SearchlightTurret"), cell, map);
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            Check(lamp.IsOperating, "lamp powered on " + map);
            return lamp;
        }

        private static Pawn SpawnHeldPawn(Map map, IntVec3 cell)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(pawn, cell, map);
            var wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 500000;
            wait.playerForced = true;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
            return pawn;
        }

        private static void Hold(Pawn pawn)
        {
            pawn.pather.StopDead();
            var wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 500000;
            wait.playerForced = true;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
        }

        private static void SetAim(Building_Searchlight lamp, IntVec3 origin) =>
            lamp.SetAimCell(origin + new IntVec3(20, 0, 0));

        private static void ClearArea(Map map, IntVec3 center, int radius)
        {
            CellRect rect = new CellRect(center.x - radius, center.z - radius, radius * 2 + 1, radius * 2 + 1);
            foreach (IntVec3 cell in rect.Cells.Where(c => c.InBounds(map)))
            {
                foreach (Thing thing in cell.GetThingList(map).ToList())
                    if (thing.def.category == ThingCategory.Building || thing is Plant ||
                        (thing.def.category == ThingCategory.Item && thing.BaseBlockChance() > 0f))
                        thing.Destroy(DestroyMode.Vanish);
                if (cell.Roofed(map)) map.roofGrid.SetRoof(cell, null);
            }
        }

        private static float Artificial(Map map, IntVec3 cell) =>
            map.glowGrid.GroundGlowAt(cell, ignoreSky: true);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private void Record(string line)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.AppendAllText(output, line + Environment.NewLine);
            Log.Message("SearchlightLightingLifecycle: " + line);
        }

        private void Finish(string result)
        {
            finished = true;
            Record(result);
            Application.Quit(result.StartsWith("PASS", StringComparison.Ordinal) ? 0 : 1);
        }
    }

    /// <summary>Makes the mod's glow grid patch throw, as it does on an unsupported game version.</summary>
    public sealed class PatchFailureMod : Mod
    {
        internal static bool Requested => GenCommandLine.CommandLineArgPassed("ds-lifecycle-fail-patch");

        // Mod constructors run before the static constructor that applies the patch.
        public PatchFailureMod(ModContentPack content) : base(content)
        {
            if (!Requested) return;
            MethodInfo patch = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.LightingIntegration", true)
                .GetMethod("Patch", BindingFlags.Static | BindingFlags.NonPublic);
            new HarmonyLib.Harmony("searchlight.lightingharness.patchfailure")
                .Patch(patch, prefix: new HarmonyLib.HarmonyMethod(typeof(PatchFailureMod), nameof(Throw)));
        }

        private static void Throw() => throw new MissingMethodException("Requested by the lighting harness.");
    }
}
