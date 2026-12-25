using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightVisualHarness
{
    public sealed class CaptureCheck : GameComponent
    {
        private readonly string output;
        private readonly bool renderedPerformance;
        private PreciseVisualFixture preciseFixture;
        private RenderedFrameFixture renderedFixture;
        private RotatingFrameFixture rotatingFixture;
        private Building_Searchlight lamp;
        private IntVec3 origin;
        private bool finished;
        private int frameToCapture;
        private string screenshotPath;
        private Building_Searchlight[] sentries;
        private Pawn[] hostiles;
        private int raidTick;

        public CaptureCheck(Game game)
        {
            GenCommandLine.TryGetCommandLineArg("ds-visual-output", out output);
            renderedPerformance = GenCommandLine.CommandLineArgPassed("ds-visual-rendered");
            if (!string.IsNullOrEmpty(output))
                Record("assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D"));
        }

        public override void GameComponentUpdate()
        {
            if (output == null || finished || (Find.CurrentMap == null && renderedFixture == null)) return;
            try
            {
                if (lamp == null)
                {
                    SetUpMap();
                    return;
                }

                if (renderedFixture != null)
                {
                    renderedFixture.Update();
                    return;
                }
                if (rotatingFixture != null)
                {
                    rotatingFixture.Update();
                    return;
                }
                lamp.GetComp<CompPowerTrader>().PowerOn = true;
                if (preciseFixture != null)
                {
                    preciseFixture.Update();
                    return;
                }
                if (sentries != null)
                    foreach (var sentry in sentries)
                        sentry.GetComp<CompPowerTrader>().PowerOn = true;
                if (screenshotPath != null)
                {
                    if (Time.frameCount == frameToCapture)
                        ScreenCapture.CaptureScreenshot(screenshotPath);
                    if (File.Exists(screenshotPath) && new FileInfo(screenshotPath).Length > 0)
                        Exit("PASS");
                    return;
                }

                if (Find.TickManager.TicksGame - raidTick >= 100)
                {
                    var locks = sentries.Select(s => s.LockedTarget).ToArray();
                    if (locks.Any(p => !hostiles.Contains(p)) || locks.Distinct().Count() != hostiles.Length)
                        throw new InvalidOperationException("Expected three separate hostile locks.");
                    Record("Spread target IDs: " + string.Join(", ", locks.Select(p => p.thingIDNumber)));
                    FrameCoordination();
                }
            }
            catch (Exception ex)
            {
                Exit("FAIL " + ex);
            }
        }

        private void SetUpMap()
        {
            var map = Find.CurrentMap;
            origin = new IntVec3(map.Center.x - 35, 0, map.Center.z);
            // The beam reaches far past the cleared ground, and wild animals walk into it.
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray()) pawn.DeSpawn();
            for (int z = -14; z <= 14; z++)
            // The beam reaches twice the aim distance of 60 cells.
            for (int x = -8; x <= 125; x++)
            {
                var cell = origin + new IntVec3(x, 0, z);
                if (!cell.InBounds(map)) continue;
                map.roofGrid.SetRoof(cell, null);
                if (cell.Fogged(map)) map.fogGrid.Unfog(cell);
                foreach (Thing thing in cell.GetThingList(map).ToList())
                    if (thing is Pawn || thing.def.category == ThingCategory.Item ||
                        thing.def.category == ThingCategory.Building || thing is Plant || thing.def.passability == Traversability.Impassable ||
                        thing.TryGetComp<CompGlower>() != null)
                        thing.Destroy(DestroyMode.Vanish);
            }
            // The rotating scenes also time earlier builds, which this check does not know.
            if (!GenCommandLine.CommandLineArgPassed("ds-visual-rotating")) CheckObstacles(map);
            // Without this research a light needs an operator to track.
            Find.ResearchManager.FinishProject(ResearchProjectDef.Named("GunTurrets"), doCompletionLetter: false);
            lamp = (Building_Searchlight)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("DS_SearchlightTurret"), origin, map);
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            lamp.SetMode(SearchlightMode.Fixed);
            lamp.SetAimCell(origin + new IntVec3(18, 0, 0));
            map.weatherManager.TransitionTo(WeatherDefOf.Clear);
            var ticks = Find.TickManager;
            for (int i = 0; i < 24 && GenLocalDate.HourOfDay(map) != 1; i++)
                ticks.DebugSetTicksGame(ticks.TicksGame + 2500);
            ticks.CurTimeSpeed = TimeSpeed.Superfast;
            Find.UIRoot.screenshotMode.Active = true;
            Record($"setup; game={VersionControl.CurrentVersionString}; map={map.Size}; origin={origin}; diameter={SearchlightSettings.Diameter}");
            if (GenCommandLine.CommandLineArgPassed("ds-visual-rotating"))
                rotatingFixture = new RotatingFrameFixture(map, lamp, origin, Record, Exit);
            else if (renderedPerformance)
                renderedFixture = new RenderedFrameFixture(map, lamp, origin,
                    GenCommandLine.CommandLineArgPassed("ds-visual-eager-baseline"), Record, Exit);
            else preciseFixture = new PreciseVisualFixture(map, lamp, origin, output, Record, SetUpDetectionScene);
        }

        private void CheckObstacles(Map map)
        {
            var beam = new BeamField();
            void Check(float heading, int expectedDistance)
            {
                beam.Update(map, origin, heading, 18f, 4f);
                int reached = ReachedCentre(beam);
                if (reached != expectedDistance)
                    throw new InvalidOperationException($"Obstacles at heading {heading}: reached={reached}");
            }
            Check(90f, 18);
            var steel = GenSpawn.Spawn(ThingDefOf.Steel, origin + new IntVec3(4, 0, 12), map);
            Check(90.05f, 18);
            steel.Destroy();
            Check(90f, 18);
            var wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel),
                origin + new IntVec3(8, 0, 0), map);
            Check(90.05f, 7);
            wall.Destroy();
            Check(90f, 18);
            Record("Obstacles: items leave the beam alone; a wall shortens it while it stands.");
        }

        // The last cell of the unbroken run, east of the lamp and up to the aim point, that the beam passes or lights.
        // Something as tall as the light is high is lit at any distance.
        internal static int ReachedCentre(BeamField beam)
        {
            var sample = typeof(BeamField).GetMethod("Reaches", BindingFlags.Instance | BindingFlags.NonPublic);
            // East of the lamp, along the middle of the beam: position, lane and depth.
            var arguments = new object[] { 0f, 0f, 0f, 0f };
            object pose = typeof(BeamField).GetProperty("Pose", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(beam);
            float range = (float)pose.GetType().GetField("Range", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pose);
            int reached = 0;
            while (reached + 1 <= range + 0.01f)
            {
                arguments[0] = (float)(reached + 1);
                arguments[3] = reached + 1 - BeamShadeReader.LensForward;
                if (!(bool)sample.Invoke(beam, arguments)) return reached;
                reached++;
            }
            return reached;
        }

        private void FrameCoordination()
        {
            const string name = "coordination.png";
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            Find.CameraDriver.SetRootPosAndSize((origin + new IntVec3(12, 0, 0)).ToVector3Shifted(), 16f);
            frameToCapture = Time.frameCount + 8;
            screenshotPath = Path.Combine(output, name);
            var map = Find.CurrentMap;
            foreach (var sentry in sentries)
            {
                var cell = sentry.LockedTarget.Position;
                float glow = map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
                Record($"{name}; aim={sentry.AimRange}; target={cell - origin}; skyGlow={map.skyManager.CurSkyGlow}; groundGlow={glow}");
                if (Math.Abs(glow - 0.5f) > 0.015f)
                    throw new InvalidOperationException($"Expected the locked target at {cell} to be lit at the beam focus, got {glow}.");
            }
        }

        private void SetUpDetectionScene()
        {
            var map = Find.CurrentMap;
            preciseFixture = null;
            sentries = new Building_Searchlight[3];
            hostiles = new Pawn[3];
            for (int i = 0; i < 3; i++)
            {
                int z = (i - 1) * 6;
                var position = origin + new IntVec3(0, 0, z);
                var sentry = i == 1 ? lamp : (Building_Searchlight)GenSpawn.Spawn(lamp.def, position, map);
                sentries[i] = sentry;
                sentry.SetMode(SearchlightMode.Automatic);
                var cell = i == 1
                    ? origin + new IntVec3(18, 0, 0)
                    : origin + new IntVec3(24, 0, (i - 1) * 12);
                var pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfAncientsHostile);
                GenSpawn.Spawn(pawn, cell, map);
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait), JobCondition.InterruptForced);
                hostiles[i] = pawn;
            }
            raidTick = Find.TickManager.TicksGame;
            Find.UIRoot.screenshotMode.Active = false;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
        }

        private void Record(string line)
        {
            File.AppendAllLines(Path.Combine(output, "visual-results.txt"), new[] { line });
            Log.Message("SearchlightVisualHarness: " + line);
        }

        private void Exit(string result)
        {
            finished = true;
            Record(result);
            Application.Quit();
        }
    }
}
