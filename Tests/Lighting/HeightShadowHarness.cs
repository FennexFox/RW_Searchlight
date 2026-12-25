using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightLightingHarness
{
    /// <summary>
    /// Checks where shadows end for the turret and the tower. At every probed cell it compares
    /// the light on a pawn with the drawn beam, and with Combat Extended also the accuracy penalty.
    /// </summary>
    public sealed class HeightShadowCheck : GameComponent
    {
        private const int AimDistance = 60;
        private const int SettleTicks = 16;
        private const float SaturatedIntensity = 0.5f / 3.6f * 255f;
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;

        // A cell on the beam's center line and the share of the light that has to reach it.
        private readonly struct Probe
        {
            internal readonly int Distance;
            // Cells to the side of the beam's center line.
            internal readonly int Side;
            internal readonly float Transmission;
            // A change to the scene right before this cell is checked.
            internal readonly Action Before;
            internal Probe(int distance, float transmission, Action before = null, int side = 0)
            {
                Side = side;
                Distance = distance;
                Transmission = transmission;
                Before = before;
            }
        }

        private sealed class Scene
        {
            internal string Name;
            internal bool Tower;
            internal Action Build;
            internal Probe[] Probes;
            // Camera center and size of the screenshot.
            internal int View;
            internal float Zoom;
        }

        private readonly string output;
        private readonly bool requireCe;
        private readonly PauseRecorder pauseRecorder = new PauseRecorder();
        private readonly List<Thing> props = new List<Thing>();
        private readonly List<IntVec3> roofs = new List<IntVec3>();
        private readonly List<Scene> scenes = new List<Scene>();
        private readonly List<float> penalties = new List<float>();
        private readonly Dictionary<(bool tower, int distance, int side), byte> bare = new Dictionary<(bool, int, int), byte>();
        private readonly Dictionary<(bool tower, int distance, int side), float> barePenalties = new Dictionary<(bool, int, int), float>();
        private Map map;
        private IntVec3 origin;
        private Building_Searchlight turret, tower;
        private Pawn probe, shooter;
        private Building_Door door;
        private int sceneIndex = -1, probeIndex;
        private bool built, measuringBare = true, finished;
        private int nextTick, nextFrame, captureFrame;
        private string screenshot;

        private Building_Searchlight Lamp(bool isTower) => isTower ? tower : turret;

        public HeightShadowCheck(Game game)
        {
            GenCommandLine.TryGetCommandLineArg("ds-height-shadow-output", out output);
            requireCe = GenCommandLine.CommandLineArgPassed("ds-lighting-require-ce");
        }

        public override void GameComponentUpdate()
        {
            if (string.IsNullOrEmpty(output) || finished || Find.CurrentMap == null || Current.ProgramState != ProgramState.Playing) return;
            try
            {
                pauseRecorder.Update(Record);
                if (screenshot != null) { UpdateScreenshot(); return; }
                if (Find.TickManager.TicksGame < nextTick || Time.frameCount < nextFrame) return;
                if (map == null) Setup(Find.CurrentMap);
                else Advance();
            }
            catch (Exception ex) { Finish("FAIL " + ex); }
        }

        private void Setup(Map current)
        {
            map = current;
            Record($"game={VersionControl.CurrentVersionString}; CE={requireCe}; assemblyMvid={typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId:D}");
            Check(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "CombatExtended") == requireCe,
                "loaded CE matches the requested fixture");
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray()) pawn.DeSpawn();
            origin = map.Center + new IntVec3(-32, 0, 0);
            foreach (IntVec3 cell in new CellRect(origin.x - 12, origin.z - 22, 92, 45).ClipInsideMap(map))
            {
                map.roofGrid.SetRoof(cell, null);
                foreach (Thing thing in cell.GetThingList(map).ToArray())
                    if (thing is Plant || thing.def.IsEdifice() || thing.def.category == ThingCategory.Item || thing.TryGetComp<CompGlower>() != null)
                        thing.Destroy(DestroyMode.Vanish);
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
                if (cell.Fogged(map)) map.fogGrid.Unfog(cell);
            }
            map.weatherManager.TransitionTo(WeatherDefOf.Clear);
            map.weatherManager.curWeatherAge = (int)WeatherManager.TransitionTicks;
            for (int i = 0; i < 24 && GenLocalDate.HourOfDay(map) != 0; i++) Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 2500);

            // Both stand on the same line, so one set of distances serves both. Only one is on at a time.
            turret = SpawnLamp("DS_SearchlightTurret");
            Check(LampHeight("TurretLampHeight") == 2f && LampHeight("TowerLampHeight") == 6f, "the scenes expect lamp heights of 2 and 6 cells");
            probe = SpawnPawn(PawnKindDefOf.Colonist, 60);
            shooter = SpawnPawn(PawnKindDefOf.Colonist, -5);
            AddScenes();
            Find.UIRoot.screenshotMode.Active = true;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            Schedule(120);
        }

        private void AddScenes()
        {
            const float person = 0.65f, chunk = 0.5f;
            Add("turret-person-10", false, () => Animal(PawnKindDefOf.Colonist, 10), 16, 12f, P(11, person), P(20, person), P(21, 1f), P(40, 1f));
            Add("turret-chunk-12", false, () => Chunk(12), 16, 12f, P(13, chunk), P(16, chunk), P(17, 1f));
            Add("turret-rat-10", false, () => Animal(Kind("Rat"), 10), 16, 12f, P(13, 0.93f), P(14, 1f));
            Add("turret-elephant-10", false, () => Animal(Kind("Elephant"), 10), 24, 18f, P(11, 0.1f), P(30, 0.1f), P(60, 0.1f));
            Add("turret-wall-10", false, () => Wall(10), 14, 14f, P(9, 1f), P(11, 0f), P(30, 0f), P(60, 0f));
            // Walls that touch only at their corners. The line through (30, 0) and (31, 1) crosses the beam.
            Add("turret-diagonal-walls", false, DiagonalWalls, 34, 14f,
                P(32, 0f), P(40, 0f, side: 1), P(50, 0f, side: 1), P(50, 0f, side: -1), P(59, 0f), P(59, 0f, side: 1), P(59, 0f, side: -1));
            Add("tower-diagonal-walls", true, DiagonalWalls, 40, 18f,
                P(32, 0f), P(40, 0f, side: 1), P(44, 0f, side: 1), P(44, 0f), P(47, 1f), P(50, 1f, side: 1), P(50, 1f, side: -1));
            Add("tower-person-30", true, () => Animal(PawnKindDefOf.Colonist, 30), 33, 12f, P(31, person), P(36, person), P(37, 1f), P(50, 1f));
            Add("tower-person-10", true, () => Animal(PawnKindDefOf.Colonist, 10), 12, 12f, P(12, person), P(13, 1f));
            Add("tower-chunk-33", true, () => Chunk(33), 33, 12f, P(34, chunk), P(36, chunk), P(37, 1f));
            Add("tower-elephant-10", true, () => Animal(Kind("Elephant"), 10), 14, 12f, P(11, 0.1f), P(15, 0.1f), P(16, 1f));

            Add("tower-wall-4", true, () => Wall(4), 10, 14f, P(5, 0f), P(6, 0f), P(7, 1f), P(40, 1f));
            Add("tower-wall-removed", true, () => Wall(4), 10, 14f, P(5, 0f), P(5, 1f, ClearWalls));
            Add("tower-wall-20", true, () => Wall(20), 24, 18f, P(19, 1f), P(21, 0f), P(30, 0f), P(31, 1f));
            Add("tower-perimeter", true, () => Room(-6, 6, 6), 10, 18f, P(5, 1f), P(7, 0f), P(9, 0f), P(10, 1f), P(50, 1f));
            Add("tower-two-walls", true, () => { Wall(6); Wall(14); }, 14, 18f,
                P(7, 0f), P(9, 0f), P(10, 1f), P(13, 1f), P(15, 0f), P(21, 0f), P(22, 1f));
            // The far wall at 24 shades out to 36.75. Without its roof the room is lit past the first wall's strip.
            Add("tower-roofed-room", true, () => { Room(10, 24, 5); Roof(10, 24, 5); }, 24, 24f,
                P(12, 0f), P(17, 0f), P(23, 0f), P(36, 0f), P(37, 1f), P(17, 1f, ClearRoofs), P(17, 0f, () => Roof(10, 24, 5)));
            Add("tower-roof-only", true, () => Roof(8, 16, 4), 14, 18f, P(9, 1f), P(12, 1f), P(18, 1f));
            Add("tower-door", true, () => { Wall(8, gap: true); door = (Building_Door)Build(DefDatabase<ThingDef>.GetNamed("Door"), 8, 0); }, 12, 14f,
                P(9, 0f), P(12, 0f), P(13, 1f), P(9, 1f, OpenDoor), P(12, 1f), P(9, 0f, CloseDoor), P(13, 1f));
            Add("tower-mountain", true, () => { Rock(20, 24, "Granite"); }, 20, 18f, P(19, 1f), P(25, 0f), P(40, 0f), P(60, 0f));
            Add("tower-smoothed-rock", true, () => { Rock(20, 20, "SmoothedGranite"); }, 20, 18f, P(19, 1f), P(21, 0f), P(40, 0f));
            Add("tower-person-past-wall", true, () => { Wall(10); Animal(PawnKindDefOf.Colonist, 20); }, 18, 18f,
                P(15, 0f), P(16, 1f), P(21, person), P(24, person), P(25, 1f));
        }

        private void Advance()
        {
            if (measuringBare) { MeasureBare(); return; }
            Scene scene = scenes[sceneIndex];
            if (!built)
            {
                scene.Build();
                built = true;
                PlaceProbe(scene);
                return;
            }

            CheckProbe(scene, scene.Probes[probeIndex]);
            if (++probeIndex < scene.Probes.Length) { PlaceProbe(scene); return; }
            if (requireCe) CheckAccuracy(scene);

            // The probe itself casts a shadow, so photograph the scene without it.
            probe.Position = origin + new IntVec3(-7, 0, 0);
            Find.CameraDriver.SetRootPosAndSize(East(scene.View).ToVector3Shifted(), scene.Zoom);
            captureFrame = -1;
            screenshot = Path.Combine(Path.GetDirectoryName(output), scene.Name + ".png");
            nextTick = Find.TickManager.TicksGame + SettleTicks;
        }

        // The light at each probed distance with nothing in the way.
        private void MeasureBare()
        {
            bool isTower = turret.Destroyed;
            (int distance, int side)[] cells = scenes.Where(s => s.Tower == isTower).SelectMany(s => s.Probes).Select(p => (p.Distance, p.Side)).Distinct().ToArray();
            if (probeIndex > 0)
            {
                (int distance, int side) = cells[probeIndex - 1];
                Check(probe.Position == East(distance, side), "the probe pawn stayed where it was put");
                byte light = Published(probe.Position);
                Check(light > 0, $"unobstructed beam lights the pawn at {distance}, {side}");
                bare[(isTower, distance, side)] = light;
                if (requireCe) barePenalties[(isTower, distance, side)] = LightingShift(probe.Position);
            }
            if (probeIndex < cells.Length)
            {
                probe.Position = East(cells[probeIndex].distance, cells[probeIndex++].side);
                Schedule(probeIndex == 1 ? 60 : SettleTicks);
                return;
            }
            probeIndex = 0;
            measuringBare = false;
            sceneIndex = scenes.FindIndex(s => s.Tower == isTower);
            Record($"bare; tower={isTower}; cells={cells.Length}");
        }

        private void NextScene()
        {
            foreach (Thing prop in props) if (!prop.Destroyed) prop.Destroy(DestroyMode.Vanish);
            props.Clear();
            foreach (IntVec3 cell in roofs) map.roofGrid.SetRoof(cell, null);
            roofs.Clear();
            door = null;
            penalties.Clear();
            probeIndex = 0;
            built = false;
            bool wasTower = scenes[sceneIndex].Tower;
            if (++sceneIndex == scenes.Count) { Finish("PASS fresh"); return; }
            if (scenes[sceneIndex].Tower != wasTower)
            {
                turret.Destroy(DestroyMode.Vanish);
                tower = SpawnLamp("DS_SearchlightTower");
                measuringBare = true;
            }
            Schedule(SettleTicks);
        }

        private void PlaceProbe(Scene scene)
        {
            scene.Probes[probeIndex].Before?.Invoke();
            probe.Position = East(scene.Probes[probeIndex].Distance, scene.Probes[probeIndex].Side);
            Find.CameraDriver.SetRootPosAndSize(probe.Position.ToVector3Shifted(), 14f);
            Schedule(SettleTicks);
        }

        private void CheckProbe(Scene scene, Probe expected)
        {
            Building_Searchlight lamp = Lamp(scene.Tower);
            IntVec3 cell = East(expected.Distance, expected.Side);
            string where = $"{scene.Name} at {expected.Distance}, {expected.Side}";
            Check(lamp.IsOperating && lamp.AimRange == AimDistance && probe.Position == cell, where + ": the lamp and the pawn are in place");

            byte full = bare[(scene.Tower, expected.Distance, expected.Side)];
            byte light = expected.Transmission >= 1f ? full
                : (byte)Math.Floor(Math.Min(SaturatedIntensity, full) * expected.Transmission + 0.5f);
            float ground = map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
            Color32 color = map.glowGrid.VisualGlowAt(cell);
            int level = MeshLevel(lamp, cell);
            Record($"{where}; expected={expected.Transmission:F2}/{light}; published={Published(cell)}; ground={ground:F4}; color={color}; drawnLevel={level}");
            Check(Math.Abs(Published(cell) - light) <= 1, $"{where}: expected light {light}, found {Published(cell)}");
            Check(color.r == color.g && color.g == color.b, $"{where}: only the searchlight lights this cell, found {color}");
            Check(Math.Abs(ground - Math.Min(0.5f, color.r * (3.6f / 255f))) < 0.01f && Math.Abs(color.r - light) <= 1,
                $"{where}: the game reads the published light, found {ground} and {color}");
            Check(level == Mathf.RoundToInt(expected.Transmission * 15f), $"{where}: the drawn beam has transmission level {level}");
            if (requireCe) penalties.Add(LightingShift(cell));
        }

        // Combat Extended's spread grows with this penalty, which it takes from the light at the target.
        private float LightingShift(IntVec3 cell)
        {
            Type trackerType = GenTypes.GetTypeInAnyAssembly("CombatExtended.LightingTracker");
            object glow = trackerType.GetMethod("CombatGlowAtFor").Invoke(map.GetComponent(trackerType), new object[] { shooter.Position, cell });
            return Convert.ToSingle(GenTypes.GetTypeInAnyAssembly("CombatExtended.CE_Utility").GetMethod("GetLightingShift")
                .Invoke(null, new[] { shooter, glow }));
        }

        private void CheckAccuracy(Scene scene)
        {
            Probe[] probes = scene.Probes;
            float[] open = probes.Select(p => barePenalties[(scene.Tower, p.Distance, p.Side)]).ToArray();
            Record($"{scene.Name}; CE lighting penalty, with nothing in the way in brackets: " +
                string.Join(", ", probes.Select((p, i) => $"{p.Distance}={penalties[i]:F3} ({open[i]:F3})")));
            for (int i = 0; i < probes.Length; i++)
            {
                // CE averages the light around the target, so only equal or neighboring distances compare.
                if (probes[i].Transmission < 0.9f)
                    Check(penalties[i] > open[i] + 0.01f, $"{scene.Name}: CE aims worse at {probes[i].Distance} because of the shadow");
                if (i > 0 && probes[i].Transmission == 1f && probes[i - 1].Transmission < 0.9f &&
                    Math.Abs(probes[i].Distance - probes[i - 1].Distance) <= 1)
                    Check(penalties[i] < penalties[i - 1] - 0.01f,
                        $"{scene.Name}: CE aims better at {probes[i].Distance}, just past the shadow, than at {probes[i - 1].Distance}");
            }
        }

        private void UpdateScreenshot()
        {
            if (captureFrame < 0)
            {
                if (Find.TickManager.TicksGame < nextTick) return;
                Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                captureFrame = Time.frameCount + 8;
            }
            if (Time.frameCount == captureFrame) ScreenCapture.CaptureScreenshot(screenshot);
            if (Time.frameCount <= captureFrame || !File.Exists(screenshot) || new FileInfo(screenshot).Length == 0) return;
            screenshot = null;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            NextScene();
        }

        // Transmission level of the drawn beam over a cell's center. 0 where nothing is drawn.
        private int MeshLevel(Building_Searchlight lamp, IntVec3 cell)
        {
            object renderer = typeof(Building_Searchlight).GetField("beamRenderer", InstanceFields).GetValue(lamp);
            var mesh = (Mesh)renderer.GetType().GetField("mesh", InstanceFields).GetValue(renderer);
            Check(mesh != null, "the beam was drawn");
            Vector3[] vertices = mesh.vertices;
            Vector2[] uv = mesh.uv;
            int[] triangles = mesh.triangles;
            // Slightly beside the center line, which is an edge between two strips, and slightly outward:
            // some shadows end exactly at a cell's center, which then counts as lit.
            Vector3 point = cell.ToVector3Shifted() + new Vector3(0.01f, 0f, 0.003f);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                float area = Cross(a, b, c);
                if (Math.Abs(area) < 0.000001f || Cross(a, b, point) * area < 0f || Cross(b, c, point) * area < 0f || Cross(c, a, point) * area < 0f) continue;
                Vector2 tile = uv[triangles[i]];
                return Mathf.FloorToInt(tile.x * 4f) + 4 * Mathf.FloorToInt(tile.y * 4f);
            }
            return 0;
        }

        private static float Cross(Vector3 a, Vector3 b, Vector3 c) => (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);

        private static float LampHeight(string name) =>
            (float)typeof(Building_Searchlight).GetField(name, BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();

        private byte Published(IntVec3 cell) => ((Dictionary<int, byte>)typeof(Building_Searchlight).Assembly
            .GetType("DirectedSearchlights.LightingIntegration", true).GetMethod("CellMaximums", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { map })).TryGetValue(map.cellIndices.CellToIndex(cell), out byte value) ? value : (byte)0;

        private static Probe P(int distance, float transmission, Action before = null, int side = 0) => new Probe(distance, transmission, before, side);

        private void Add(string name, bool isTower, Action build, int view, float zoom, params Probe[] probes) =>
            scenes.Add(new Scene { Name = name, Tower = isTower, Build = build, Probes = probes, View = view, Zoom = zoom });

        private void Chunk(int distance) => props.Add(GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ChunkGranite")), East(distance), map));

        private Thing Build(ThingDef def, int x, int z)
        {
            Thing thing = GenSpawn.Spawn(ThingMaker.MakeThing(def, def.MadeFromStuff ? ThingDefOf.Steel : null), East(x, z), map);
            if (def.CanHaveFaction) thing.SetFaction(Faction.OfPlayer);
            props.Add(thing);
            return thing;
        }

        // Straight across the beam, whose half width is at most three cells.
        private void Wall(int distance, bool gap = false)
        {
            for (int z = -6; z <= 6; z++) if (z != 0 || !gap) Build(ThingDefOf.Wall, distance, z);
        }

        private void DiagonalWalls()
        {
            for (int z = -6; z <= 6; z++) Build(ThingDefOf.Wall, 30 + z, z);
        }

        private void Room(int near, int far, int halfDepth)
        {
            for (int x = near; x <= far; x++)
            for (int z = -halfDepth; z <= halfDepth; z++)
                if (x == near || x == far || Math.Abs(z) == halfDepth) Build(ThingDefOf.Wall, x, z);
        }

        private void Rock(int near, int far, string defName)
        {
            for (int x = near; x <= far; x++)
            for (int z = -8; z <= 8; z++) Build(DefDatabase<ThingDef>.GetNamed(defName), x, z);
        }

        private void Roof(int near, int far, int halfDepth)
        {
            for (int x = near; x <= far; x++)
            for (int z = -halfDepth; z <= halfDepth; z++)
            {
                map.roofGrid.SetRoof(East(x, z), RoofDefOf.RoofConstructed);
                roofs.Add(East(x, z));
            }
        }

        private void ClearRoofs()
        {
            foreach (IntVec3 cell in roofs) map.roofGrid.SetRoof(cell, null);
            roofs.Clear();
        }

        private void ClearWalls()
        {
            foreach (Thing prop in props) prop.Destroy(DestroyMode.Vanish);
            props.Clear();
        }

        private void OpenDoor()
        {
            door.StartManualOpenBy(null);
            Check(door.Open, "the door opened");
        }

        private void CloseDoor()
        {
            typeof(Building_Door).GetMethod("DoorTryClose", InstanceFields).Invoke(door, null);
            Check(!door.Open, "the door closed");
        }

        private void Animal(PawnKindDef kind, int distance) => props.Add(SpawnPawn(kind, distance));

        private static PawnKindDef Kind(string name) => DefDatabase<PawnKindDef>.GetNamed(name);

        private Pawn SpawnPawn(PawnKindDef kind, int distance)
        {
            bool humanlike = kind.RaceProps.Humanlike;
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, humanlike ? Faction.OfPlayer : null, forceGenerateNewPawn: true,
                fixedBiologicalAge: humanlike ? 30f : kind.RaceProps.lifeStageAges.Last().minAge + 1f));
            GenSpawn.Spawn(pawn, East(distance), map);
            pawn.pather.StopDead();
            pawn.jobs.StopAll();
            // Held in place: a pawn without ticks neither walks off nor changes size.
            Find.TickManager.DeRegisterAllTickabilityFor(pawn);
            return pawn;
        }

        private Building_Searchlight SpawnLamp(string defName)
        {
            var lamp = (Building_Searchlight)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed(defName), origin, map);
            var breakdown = lamp.GetComp<CompBreakdownable>();
            if (breakdown != null) map.GetComponent<BreakdownManager>().Deregister(breakdown);
            var cell = origin + new IntVec3(-1, 0, 0);
            if (cell.GetEdifice(map) == null) GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("VanometricPowerCell"), cell, map);
            lamp.SetAlertMode(DetectionAlertMode.Off);
            lamp.SetMode(SearchlightMode.Fixed);
            lamp.SetAimCell(East(AimDistance));
            Schedule(240);
            return lamp;
        }

        private IntVec3 East(int x, int z = 0) => origin + new IntVec3(x, 0, z);

        private void Schedule(int ticks)
        {
            nextTick = Math.Max(nextTick, Find.TickManager.TicksGame + ticks);
            nextFrame = Time.frameCount + 5;
        }

        private void Record(string line)
        {
            File.AppendAllText(output, line + Environment.NewLine);
            Log.Message("SearchlightHeightShadowHarness: " + line);
        }

        private void Finish(string result)
        {
            if (finished) return;
            finished = true;
            Record(result);
            Application.Quit(result.StartsWith("PASS", StringComparison.Ordinal) ? 0 : 1);
        }

        private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    }
}
