using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DirectedSearchlights;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightShowcase
{
    /// <summary>
    /// Builds one scene for the Workshop page on a cleared field and saves pictures of it. A scene is a sequence of waits:
    /// a positive number is in ticks, and a negative one in frames while the game is paused.
    /// </summary>
    public sealed partial class Showcase : GameComponent
    {
        private const string SceneArgument = "ds-showcase-scene", OutputArgument = "ds-showcase-output";
        private const int West = 24, East = 80, HalfHeight = 24;
        private static readonly HashSet<Pawn> unhurt = new HashSet<Pawn>();
        private static Vector3? pointer;

        private readonly string scene, output;
        private readonly List<Pawn> held = new List<Pawn>();
        private readonly List<Building_Searchlight> lamps = new List<Building_Searchlight>();
        private IEnumerator<int> run;
        private int nextTick, nextFrame, lastTick = -1;
        private float lastProgress;
        private bool finished;
        private Map map;
        private IntVec3 origin;

        public Showcase(Game game)
        {
            GenCommandLine.TryGetCommandLineArg(SceneArgument, out scene);
            GenCommandLine.TryGetCommandLineArg(OutputArgument, out output);
        }

        private bool Active => !finished && !string.IsNullOrEmpty(scene) && !string.IsNullOrEmpty(output) && Find.CurrentMap != null;
        private static int Tick => Find.TickManager.TicksGame;

        public override void GameComponentTick()
        {
            if (!Active || run == null) return;
            try { foreach (Pawn pawn in held) Hold(pawn); }
            catch (Exception exception) { Fail(exception); }
        }

        public override void GameComponentUpdate()
        {
            if (!Active) return;
            try
            {
                if (run == null)
                {
                    Write("assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D"));
                    Prepare();
                    run = Scene(scene).GetEnumerator();
                }
                KeepRunning();
                if (Tick < nextTick || Time.frameCount < nextFrame) return;
                if (!run.MoveNext())
                {
                    finished = true;
                    Write("PASS");
                    Application.Quit(0);
                    return;
                }
                bool frames = run.Current < 0;
                Find.TickManager.CurTimeSpeed = frames ? TimeSpeed.Paused : TimeSpeed.Normal;
                nextTick = frames ? Tick : Tick + run.Current;
                nextFrame = Time.frameCount + (frames ? -run.Current : 1);
            }
            catch (Exception exception) { Fail(exception); }
        }

        // A window that pauses the game would hold a scene until the runner stops it, and the log would cover the picture.
        private void KeepRunning()
        {
            foreach (Window window in Find.WindowStack.Windows.Where(window => window.forcePause || window is LudeonTK.EditWindow_Log).ToArray())
            {
                Write("closed " + window.GetType().FullName);
                Find.WindowStack.TryRemove(window, false);
            }
            if (Tick != lastTick || Tick >= nextTick)
            {
                lastTick = Tick;
                lastProgress = Time.realtimeSinceStartup;
            }
            else if (Time.realtimeSinceStartup - lastProgress > 15f)
                throw new InvalidOperationException($"The game stopped at tick {Tick}; speed={Find.TickManager.CurTimeSpeed}; forcePaused={Find.TickManager.ForcePaused}; " +
                    "windows=" + string.Join(", ", Find.WindowStack.Windows.Select(window => window.GetType().FullName)));
        }

        private void Fail(Exception exception)
        {
            finished = true;
            Write("FAIL " + exception);
            Application.Quit(1);
        }

        private void Prepare()
        {
            Rand.PushState(20261226);
            try
            {
                map = Find.CurrentMap;
                origin = map.Center + new IntVec3(-20, 0, 0);
                DebugSettings.enableStoryteller = false;
                Prefs.DevMode = false;
                Prefs.AdaptiveTrainingEnabled = false;
                Find.UIRoot.screenshotMode.Active = true;
                // Some scenes are closer than the game lets a player zoom in.
                Find.CameraDriver.config.sizeRange.min = 4f;
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray()) pawn.Destroy(DestroyMode.Vanish);
                CellRect field = CellRect.FromLimits(origin.x - West, origin.z - HalfHeight, origin.x + East, origin.z + HalfHeight).ClipInsideMap(map);
                foreach (IntVec3 cell in field) ClearCell(cell);
                foreach (IntVec3 cell in field) Dress(cell);
                var harmony = new Harmony("searchlight.showcase");
                harmony.Patch(AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)), prefix: new HarmonyMethod(typeof(Showcase), nameof(SkipDamage)));
                harmony.Patch(AccessTools.Method(typeof(UI), nameof(UI.MouseMapPosition)), prefix: new HarmonyMethod(typeof(Showcase), nameof(PointAt)));
                SetNight();
                Write($"scene={scene}; game={VersionControl.CurrentVersionString}; screen={Screen.width}x{Screen.height}; map={map.Size}; origin={origin}");
            }
            finally { Rand.PopState(); }
        }

        private void ClearCell(IntVec3 cell)
        {
            map.roofGrid.SetRoof(cell, null);
            if (cell.Fogged(map)) map.fogGrid.Unfog(cell);
            // Steam geysers too, which the game does not let anyone remove.
            Thing.allowDestroyNonDestroyable = true;
            try { foreach (Thing thing in cell.GetThingList(map).ToArray()) if (!thing.Destroyed) thing.Destroy(DestroyMode.Vanish); }
            finally { Thing.allowDestroyNonDestroyable = false; }
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
        }

        // Patches of gravel and low grass. Trees and chunks would block the beams.
        private void Dress(IntVec3 cell)
        {
            if (Mathf.PerlinNoise(cell.x * 0.09f, cell.z * 0.09f) > 0.62f)
            {
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Gravel);
                return;
            }
            if (Mathf.PerlinNoise(cell.x * 0.13f + 50f, cell.z * 0.13f) < 0.48f || !Rand.Chance(0.55f)) return;
            var grass = (Plant)ThingMaker.MakeThing(ThingDef.Named("Plant_Grass"));
            grass.Growth = Rand.Range(0.4f, 0.9f);
            GenSpawn.Spawn(grass, cell, map);
        }

        /// <summary>
        /// Moves the clock to shortly before midnight, in clear weather. The game's moon shadows are shortest then and fall
        /// straight down, so they do not compete with the shadows in a beam.
        /// </summary>
        private void SetNight()
        {
            const float Start = 23.75f / 24f;
            Find.TickManager.DebugSetTicksGame(Tick + (int)(Mathf.Repeat(Start - GenLocalDate.DayPercent(map), 1f) * GenDate.TicksPerDay));
            Check(GenCelestial.CelestialSunGlow(map, Find.TickManager.TicksAbs) <= 0f, "it is dark at midnight");
            map.weatherManager.TransitionTo(WeatherDefOf.Clear);
            map.weatherManager.curWeatherAge = (int)WeatherManager.TransitionTicks;
            nextTick = Tick;
        }

        private IntVec3 At(int x, int z) => origin + new IntVec3(x, 0, z);

        private Thing Build(string name, IntVec3 cell, string stuff = null, Rot4? rotation = null, Faction faction = null)
        {
            ThingDef def = ThingDef.Named(name);
            ThingDef material = def.MadeFromStuff ? stuff == null ? GenStuff.DefaultStuffFor(def) : ThingDef.Named(stuff) : null;
            foreach (IntVec3 occupied in GenAdj.OccupiedRect(cell, rotation ?? Rot4.North, def.size)) occupied.GetPlant(map)?.Destroy(DestroyMode.Vanish);
            Thing thing = ThingMaker.MakeThing(def, material);
            if (def.CanHaveFaction) thing.SetFactionDirect(faction ?? Faction.OfPlayer);
            GenSpawn.Spawn(thing, cell, map, rotation ?? Rot4.North);
            thing.TryGetComp<CompRefuelable>()?.Refuel(100f);
            return thing;
        }

        private void Line(string name, int x1, int z1, int x2, int z2, string stuff = null)
        {
            foreach (IntVec3 cell in CellRect.FromLimits(Math.Min(x1, x2), Math.Min(z1, z2), Math.Max(x1, x2), Math.Max(z1, z2)))
                if (name == "HiddenConduit" || At(cell.x, cell.z).GetEdifice(map) == null) Build(name, At(cell.x, cell.z), stuff);
        }

        private void Floor(string name, int x1, int z1, int x2, int z2)
        {
            foreach (IntVec3 cell in CellRect.FromLimits(x1, z1, x2, z2))
            {
                At(cell.x, cell.z).GetPlant(map)?.Destroy(DestroyMode.Vanish);
                map.terrainGrid.SetTerrain(At(cell.x, cell.z), TerrainDef.Named(name));
            }
        }

        // The power source stays outside the picture.
        private void Grid(int x, int z1, int z2)
        {
            Line("HiddenConduit", x, z1, x, z2);
            Line("HiddenConduit", -West + 2, z1, x, z1);
            Build("VanometricPowerCell", At(-West + 1, z1));
        }

        private Building_Searchlight Light(bool tower, int x, int z, SearchlightMode mode, IntVec3 aim, Rot4? rotation = null)
        {
            var lamp = (Building_Searchlight)Build(tower ? "DS_SearchlightTower" : "DS_SearchlightTurret", At(x, z), null, rotation ?? Rot4.East);
            lamp.SetMode(mode);
            lamp.SetAimCell(aim);
            lamps.Add(lamp);
            return lamp;
        }

        private static void FinishGunTurrets() =>
            Find.ResearchManager.FinishProject(ResearchProjectDef.Named("GunTurrets"), doCompletionLetter: false);

        private Pawn Person(string kind, Faction faction, IntVec3 cell, Rot4 facing, string weapon = null, bool hold = false)
        {
            Pawn pawn;
            do pawn = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed(kind), faction);
            while (pawn.WorkTagIsDisabled(WorkTags.Violent) || !pawn.DevelopmentalStage.Adult() || pawn.Downed);
            cell.GetPlant(map)?.Destroy(DestroyMode.Vanish);
            GenSpawn.Spawn(pawn, cell, map, facing);
            if (weapon != null)
            {
                pawn.equipment.DestroyAllEquipment();
                pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named(weapon)));
            }
            if (pawn.drafter != null) pawn.drafter.Drafted = true;
            if (hold) held.Add(pawn);
            return pawn;
        }

        private Pawn Raider(int x, int z, string kind = "Pirate", string weapon = null, bool hold = false)
        {
            Pawn pawn = Person(kind, Faction.OfAncientsHostile, At(x, z), Rot4.West, weapon, hold);
            Check(pawn.HostileTo(Faction.OfPlayer), pawn + " is hostile");
            return pawn;
        }

        private void Walk(Pawn pawn, int x, int z)
        {
            Job walk = JobMaker.MakeJob(JobDefOf.Goto, At(x, z));
            walk.locomotionUrgency = LocomotionUrgency.Jog;
            pawn.jobs.StartJob(walk, JobCondition.InterruptForced);
        }

        private static void Hold(Pawn pawn)
        {
            // Combat Extended's hunkering is left alone.
            if (!pawn.Spawned || pawn.Downed || pawn.CurJobDef == JobDefOf.Wait || pawn.CurJobDef?.defName == "HunkerDown") return;
            Rot4 facing = pawn.Rotation;
            Job wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 1000000;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
            pawn.pather.StopDead();
            pawn.Rotation = facing;
        }

        /// <summary>Centers the view. The size is half the height of the view in cells.</summary>
        private void Look(float x, float z, float size) =>
            Find.CameraDriver.SetRootPosAndSize(origin.ToVector3Shifted() + new Vector3(x, 0f, z), size);

        /// <summary>Pauses, saves one picture and waits until it is on the disk.</summary>
        private IEnumerable<int> Shoot(string name, int settle = 8)
        {
            string path = Path.Combine(output, name + ".png");
            Check(!File.Exists(path), path + " is new");
            yield return -settle;
            ScreenCapture.CaptureScreenshot(path);
            int waited = 0;
            do
            {
                yield return -1;
                Check(++waited < 600, path + " was saved");
            }
            while (!File.Exists(path) || new FileInfo(path).Length == 0);
            if (settle > 1) Write($"picture={name}.png; tick={Tick}; hour={GenLocalDate.DayPercent(map) * 24f:F2}; sky={map.skyManager.CurSkyGlow:F2}; targets={Targets()}");
        }

        private string Targets() => string.Join(", ", lamps.Select(lamp => lamp.IsOperating ? lamp.LockedTarget?.ThingID ?? "none" : "off"));

        private void CheckLit() => Check(lamps.All(lamp => lamp.IsOperating), "every light has power and works: " + Targets());

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Expected: " + message);
        }

        private void Write(string line)
        {
            File.AppendAllText(Path.Combine(output, "showcase-results.txt"), line + Environment.NewLine);
            Log.Message("SearchlightShowcase: " + line);
        }

        private static bool SkipDamage(Thing __instance, ref DamageWorker.DamageResult __result)
        {
            if (!(__instance is Pawn pawn) || !unhurt.Contains(pawn)) return true;
            __result = new DamageWorker.DamageResult();
            return false;
        }

        // The game's window is off the screen, so the sweep editor gets a pointer of its own.
        private static bool PointAt(ref Vector3 __result)
        {
            if (pointer == null) return true;
            __result = pointer.Value;
            return false;
        }
    }
}
