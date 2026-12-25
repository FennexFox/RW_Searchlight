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

namespace SearchlightVisualHarness
{
    internal sealed class PreciseVisualFixture
    {
        private static readonly string[] Names = { "18-tiles", "60-tiles", "60-tiles-tip", "partial-wall", "full-wall", "empty-lane", "pawn-shadow" };
        private static readonly int[] CameraCenters = { 9, 30, 57, 29, 24, 38, 38 };
        private static readonly float[] CameraSizes = { 10f, 27f, 8f, 15f, 16f, 12f, 12f };
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly FieldInfo beamField = typeof(Building_Searchlight).GetField("beam", InstanceFields);
        private readonly MethodInfo sampleLight = typeof(BeamField).GetMethod("SampleLight", InstanceFields);
        private readonly Dictionary<int, byte> samples = new();
        private readonly Map map;
        private readonly Building_Searchlight lamp;
        private readonly IntVec3 origin;
        private readonly string output;
        private readonly Action<string> record;
        private readonly Action done;
        private readonly VisualLightMask mask;
        private readonly List<Thing> fixtureWalls = new();
        private readonly List<Pawn> probePawns = new();
        private readonly bool requireCe = GenCommandLine.CommandLineArgPassed("ds-visual-ce");
        private float unshadowedCombatGlow;
        private int scene;
        private int readyTick;
        private int captureFrame;
        private bool masked;
        private string screenshot;

        private static int Tick => Find.TickManager.TicksGame;
        private int Range => scene == 0 ? 18 : 60;

        internal PreciseVisualFixture(Map map, Building_Searchlight lamp, IntVec3 origin, string output,
            Action<string> record, Action done)
        {
            this.map = map;
            this.lamp = lamp;
            this.origin = origin;
            this.output = output;
            this.record = record;
            this.done = done;
            mask = map.GetComponent<VisualLightMask>();
            Check(beamField != null && sampleLight != null && mask != null,
                "visual fixture found the beam and its authoritative cell sampler");
            Check(Math.Abs(SearchlightSettings.Diameter - 4f) < 0.01f, "visual fixture runs with the default four-cell diameter");
            record("Harmony=" + ModLister.GetModWithIdentifier("brrainz.harmony")?.ModVersion);
            Check(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "CombatExtended") == requireCe,
                "visual fixture loaded the requested game profile");
            readyTick = Tick + 55;
        }

        internal void Update()
        {
            if (screenshot != null)
            {
                if (Time.frameCount == captureFrame)
                {
                    if (!masked) VerifyScene();
                    ScreenCapture.CaptureScreenshot(screenshot);
                }
                if (File.Exists(screenshot) && new FileInfo(screenshot).Length > 0)
                    Advance();
                return;
            }

            if (Tick < readyTick || GenLocalDate.HourOfDay(map) != 1 || map.skyManager.CurSkyGlow > 0.15f ||
                !lamp.IsOperating || Math.Abs(lamp.AimRange - Range) > 0.01f ||
                Math.Abs(Mathf.DeltaAngle(lamp.AimHeading, 90f)) > 0.01f)
                return;

            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            Find.CameraDriver.SetRootPosAndSize(East(CameraCenters[scene]).ToVector3Shifted(), CameraSizes[scene]);
            Capture();
        }

        private void Capture()
        {
            screenshot = Path.Combine(output, Names[scene] + (masked ? "-mask.png" : ".png"));
            captureFrame = Time.frameCount + 8;
        }

        private void Advance()
        {
            if (!masked)
            {
                masked = true;
                mask.Samples = samples;
                Capture();
                return;
            }

            mask.Samples = null;
            masked = false;
            screenshot = null;
            scene++;
            if (scene == Names.Length)
            {
                foreach (Pawn pawn in probePawns) pawn.Destroy();
                done();
                return;
            }

            if (scene == 1) lamp.SetAimCell(East(60));
            if (scene == 3) PlaceWall(1, 3);
            if (scene == 4) PlaceWall(-3, 0);
            if (scene == 5)
            {
                foreach (Thing wall in fixtureWalls) wall.Destroy();
                SpawnAdult(40);
            }
            if (scene == 6) SpawnAdult(36);
            readyTick = Tick + 25;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
        }

        private void SpawnAdult(int distance)
        {
            var pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            pawn.ageTracker.AgeBiologicalTicks = 30L * GenDate.TicksPerYear;
            GenSpawn.Spawn(pawn, East(distance), map);
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait), JobCondition.InterruptForced);
            probePawns.Add(pawn);
            record($"probe pawn={pawn.ThingID}; cell={pawn.Position}; bodySize={pawn.BodySize}");
        }

        private void PlaceWall(int firstZ, int lastZ)
        {
            for (int z = firstZ; z <= lastZ; z++)
                fixtureWalls.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), East(30, z), map));
        }

        private void VerifyScene()
        {
            var beam = (BeamField)beamField.GetValue(lamp);
            int reached = CaptureCheck.ReachedCentre(beam);
            Check(reached == (scene == 4 ? 29 : Range), $"{Names[scene]} beam centre reaches cell {reached}");
            sampleLight.Invoke(beam, new object[] { samples });
            var drawn = new DrawnBeam(lamp);
            Bounds outline = drawn.Outline.bounds;
            Check(drawn.Outline.vertexCount > 0 && drawn.Outline.triangles.Length > 0, "uploaded beam geometry contains triangles");
            Check(outline.min.x < East(1).x && outline.max.x > East(Range).x + 1f, "the drawn outline reaches past the aim point");
            float Ground(IntVec3 cell) => drawn.Transmission(cell, out _, out _);
            Check(drawn.GroundLight(East(5)) == 0f && drawn.GroundLight(East(Range * 2 / 5)) == 0f, "the light passes above the ground near the lamp");
            if (scene <= 3) Check(drawn.GroundLight(East(Range)) > 0.2f, "the uploaded beam lights the ground at the aim point");

            for (int x = 1; x <= Range + 3; x++)
            for (int z = -5; z <= 5; z++)
            {
                IntVec3 cell = East(x, z);
                byte expected = Intensity(cell);
                var raw = map.glowGrid.VisualGlowAt(cell);
                Check(raw.r == expected && raw.g == expected && raw.b == expected,
                    $"{Names[scene]} cell {cell} mask={expected}, live={raw}");
            }

            if (scene <= 4) Check(samples.Count == 0, "unoccupied vanilla beam has no gameplay light, lit pawns: " + LitPawns());
            if (scene <= 3)
                Check(drawn.GroundLight(East(Range * 5 / 4)) < 0.6f * drawn.GroundLight(East(Range)) &&
                      drawn.GroundLight(East(Range * 5 / 4)) > 0.05f && drawn.GroundLight(East(2 * Range + 1)) == 0f,
                    $"the drawn light thins out past the aim point and ends at twice its distance, light={drawn.GroundLight(East(Range)):F3}, {drawn.GroundLight(East(Range * 5 / 4)):F3}, {drawn.GroundLight(East(2 * Range + 1)):F3}");
            if (scene == 3)
                record("drawn beside the wall's edge at 45 cells: " + string.Join(", ", new[] { 2, 1, 0, -1, -2 }
                    .Select(z => $"{z}={Ground(East(45, z)):F3}")));
            if (scene == 3)
                // The wall's edge is half a cell from both cells, and the soft edge reaches into the shaded one.
                Check(Ground(East(45, 1)) < 0.3f && Ground(East(45, -1)) > 0.95f,
                    "the drawn beam follows the partial obstruction");
            if (scene == 4)
                Check(Ground(East(29)) > 0.999f && Ground(East(30)) < 0.001f && Ground(East(45)) < 0.001f,
                    "the drawn beam ends at the fully blocked wall's near face");

            if (scene >= 5)
            {
                float own = map.glowGrid.GroundGlowAt(East(36), ignoreSky: true);
                float behind = map.glowGrid.GroundGlowAt(East(40), ignoreSky: true);
                float expectedBehind = scene == 6 ? 0.325f : 0.50f;
                int expectedCells = (scene - 4) * (requireCe ? 9 : 1);
                Check(samples.Count == expectedCells && Math.Abs(own - (scene == 6 ? 0.50f : 0f)) < 0.015f && Math.Abs(behind - expectedBehind) < 0.015f,
                    $"{Names[scene]} ground glow, caster={own}, shadow={behind}, lit pawns: {LitPawns()}");
                float left = Ground(East(38));
                Check(Math.Abs(left - (scene == 6 ? 0.65f : 1f)) < 0.01f, "the drawn beam is darker behind the pawn");
                record($"scene={Names[scene]}; beamProbe={East(38)}; drawnTransmission={left:F3}");
                if (requireCe)
                {
                    Check(Intensity(East(40, 1)) > 0 && Intensity(East(40, 2)) == 0 && Intensity(East(38)) == 0,
                        "CE samples a clipped neighborhood around each pawn");
                    var trackerType = GenTypes.GetTypeInAnyAssembly("CombatExtended.LightingTracker");
                    var tracker = map.GetComponent(trackerType);
                    float combatGlow = (float)trackerType.GetMethod("CombatGlowAtFor")
                        .Invoke(tracker, new object[] { East(-2), East(40) });
                    if (scene == 5) unshadowedCombatGlow = combatGlow;
                    else Check(combatGlow > 0f && combatGlow < unshadowedCombatGlow, "CE target combat glow responds to cover");
                    record($"CE combat glow={combatGlow:F4}; reached cells={samples.Count}");
                }
            }
            var probes = scene switch
            {
                0 => new[] { East(9), East(18), East(19), East(9, 3) },
                1 or 2 => new[] { East(30), East(59, 1), East(60), East(61) },
                3 => new[] { East(29), East(30, 1), East(45, 1), East(45, -1) },
                >= 5 => new[] { East(35), East(36), East(40), East(40, 1) },
                _ => new[] { East(29), East(30), East(31), East(34) }
            };
            int renderChecks = 0;
            foreach (var cell in probes)
            {
                if (!Find.CameraDriver.CurrentViewRect.Contains(cell)) continue;
                byte expectedMesh = ExpectedOverlayCenter(cell);
                Color32 actualMesh = ReadOverlayCenter(cell);
                Check(actualMesh.r == expectedMesh && actualMesh.g == expectedMesh && actualMesh.b == expectedMesh,
                    $"{Names[scene]} ground-overlay mesh at {cell} expected={expectedMesh}, uploaded={actualMesh}");
                float glow = map.glowGrid.GroundGlowAt(cell, ignoreSky: true);
                record($"scene={Names[scene]}; cell={cell}; intensity={Intensity(cell)}; artificialGround={glow:F4}; overlayCenter={actualMesh}");
                renderChecks++;
            }
            Check(renderChecks >= 2, "camera includes multiple checked ground-overlay mesh samples");
            record($"scene={Names[scene]}; sampledCells={samples.Count}; sky={map.skyManager.CurSkyGlow:F4}; pairedMask={Names[scene]}-mask.png");
        }

        private string LitPawns() => string.Join(", ", map.mapPawns.AllPawnsSpawned
            .Where(pawn => samples.ContainsKey(map.cellIndices.CellToIndex(pawn.Position))).Select(pawn => pawn.LabelShort + " at " + (pawn.Position - origin)));

        private byte ExpectedOverlayCenter(IntVec3 cell)
        {
            // The live vanilla overlay averages eligible raw RGB at each shared
            // corner, then averages those four corner colors for its center.
            int total = 0;
            for (int z = 0; z <= 1; z++)
            for (int x = 0; x <= 1; x++)
            {
                int sum = 0;
                int count = 0;
                for (int nz = -1; nz <= 0; nz++)
                for (int nx = -1; nx <= 0; nx++)
                {
                    var neighbor = cell + new IntVec3(x + nx, 0, z + nz);
                    if (!neighbor.InBounds(map) || neighbor.GetEdifice(map)?.def.blockLight == true) continue;
                    sum += Intensity(neighbor);
                    count++;
                }
                if (count != 0) total += sum / count;
            }
            return (byte)(total / 4);
        }

        private Color32 ReadOverlayCenter(IntVec3 cell)
        {
            var section = map.mapDrawer.SectionAt(cell);
            var layer = section.GetLayer(typeof(SectionLayer_LightingOverlay));
            Check(layer != null && layer.Visible, "vanilla ground lighting layer is visible");
            var subMesh = layer.subMeshes.SingleOrDefault(candidate => candidate.material == MatBases.LightOverlay);
            Check(subMesh != null && subMesh.finalized && !subMesh.disabled, "vanilla ground overlay submesh is drawable");
            var colors = subMesh.mesh.colors32;
            var rect = section.CellRect;
            int cornerCount = (rect.Width + 1) * (rect.Height + 1);
            Check(colors.Length == cornerCount + rect.Area, "lighting mesh includes the expected corner and center colors");
            return colors[cornerCount + (cell.z - rect.minZ) * rect.Width + cell.x - rect.minX];
        }

        private byte Intensity(IntVec3 cell) =>
            samples.TryGetValue(map.cellIndices.CellToIndex(cell), out byte value) ? value : (byte)0;

        private IntVec3 East(int x, int z = 0) => origin + new IntVec3(x, 0, z);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    public sealed class VisualLightMask : MapComponent
    {
        private readonly List<IntVec3> cells = new();
        internal Dictionary<int, byte> Samples { private get; set; }

        public VisualLightMask(Map map) : base(map) { }

        public override void MapComponentDraw()
        {
            if (Samples == null || Find.CurrentMap != map) return;
            cells.Clear();
            foreach (var sample in Samples)
            {
                var cell = map.cellIndices.IndexToCell(sample.Key);
                cells.Add(cell);
                CellRenderer.RenderSpot(cell, 0.27f + 0.002f * sample.Value, 0.18f);
            }
            GenDraw.DrawFieldEdges(cells, new Color(0.12f, 0.90f, 0.78f, 0.85f));
        }
    }
}
