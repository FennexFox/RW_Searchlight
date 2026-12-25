using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using DirectedSearchlights;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightLightingPerformanceHarness
{
    internal static class TickProbe
    {
        private static long[] samples = new long[4000];
        private static long started;
        private static int writeIndex;
        private static bool enabled;
        private static bool inTick;
        private static bool captureStartBoundary;
        private static bool captureEndBoundary;

        public static void Initialize(int capacity) { samples = new long[Math.Max(4000, capacity)]; }

        public static void Begin()
        {
            writeIndex = 0;
            captureStartBoundary = true;
            captureEndBoundary = false;
            enabled = true;
        }

        public static long[] End()
        {
            enabled = false;
            return samples.Take(writeIndex).ToArray();
        }

        public static void StopAtBoundary()
        {
            enabled = false;
            captureEndBoundary = true;
        }

        [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
        private static class DoSingleTickPatch
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                inTick = enabled;
                if (inTick)
                {
                    if (captureStartBoundary)
                    {
                        captureStartBoundary = false;
                        LightingPerformanceCheck.CaptureMeasurementStart();
                    }
                    started = Stopwatch.GetTimestamp();
                }
            }

            [HarmonyPostfix]
            private static void Postfix()
            {
                if (!inTick) return;
                inTick = false;
                long elapsed = Stopwatch.GetTimestamp() - started;
                if (writeIndex < samples.Length) samples[writeIndex++] = elapsed;
                if (captureEndBoundary)
                {
                    captureEndBoundary = false;
                    LightingPerformanceCheck.CaptureMeasurementEnd();
                }
                LightingPerformanceCheck.CheckSampleTick();
            }
        }
    }

    internal static class PerformanceSeed
    {
        public static readonly string Value = ReadSeed();

        private static string ReadSeed()
        {
            GenCommandLine.TryGetCommandLineArg("ds-lighting-seed", out string seed);
            return string.IsNullOrWhiteSpace(seed) ? "SearchlightPerformance" : seed;
        }
    }

    [StaticConstructorOnStartup]
    internal static class PerformanceHarmonyBootstrap
    {
        static PerformanceHarmonyBootstrap()
        {
            new Harmony("searchlight.lightingperformance").PatchAll(typeof(PerformanceHarmonyBootstrap).Assembly);
        }
    }

    [HarmonyPatch(typeof(WorldGenerator), nameof(WorldGenerator.GenerateWorld))]
    internal static class FixedWorldSeedPatch
    {
        [HarmonyPrefix]
        private static void Prefix(ref string seedString) { seedString = PerformanceSeed.Value; }
    }

    [HarmonyPatch(typeof(GameInitData), nameof(GameInitData.ChooseRandomStartingTile))]
    internal static class FixedStartingTilePatch
    {
        [HarmonyPrefix]
        private static void Prefix() => Rand.PushState(GenText.StableStringHash(PerformanceSeed.Value));

        [HarmonyPostfix]
        private static void Postfix() => Rand.PopState();
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    internal static class MovingTargetDamagePatch
    {
        [HarmonyPrefix]
        private static void Prefix(Pawn __instance, ref DamageInfo dinfo) =>
            LightingPerformanceCheck.RecordMovingTargetDamage(__instance, dinfo);
    }

    [HarmonyPatch(typeof(WildAnimalSpawner), nameof(WildAnimalSpawner.WildAnimalSpawnerTick))]
    internal static class MovingTargetWildlifePatch
    {
        [HarmonyPrefix]
        private static bool Prefix() => !LightingPerformanceCheck.MovingTargetIsolationActive;
    }

    public sealed class LightingPerformanceCheck : GameComponent
    {
        private enum Workload { Static, Rotating, MovingTarget, ToggledDoor, CrossingStationary, CrossingRotating, CrossingTracking, NoCover, StaticCover, DenseCover, TowerWalls }
        private enum Phase { Setup, Warmup, Sample, FinishSample, Cleanup, MemoryCheck, Finished }
        private const int DoorToggleInterval = 90;
        private const int DoorGlowSampleDelay = 60;
        private static readonly Workload[] Workloads = { Workload.Static, Workload.Rotating, Workload.MovingTarget, Workload.ToggledDoor, Workload.TowerWalls };
        private const int TowerWallsPawns = 50;
        private static readonly List<Thing> towerWalls = new List<Thing>();
        private static readonly List<IntVec3> towerRoofs = new List<IntVec3>();
        private static int towerLitTicks, towerLitTicksAtSampleStart;
        private static readonly int[] FullCounts = { 0, 10, 50 };
        private static readonly List<Building_Searchlight> Lamps = new List<Building_Searchlight>();
        private static readonly BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo ThreadAllocatedBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Static | BindingFlags.Public);
        private static string resultPath;
        private static int warmupTicks = 600;
        private static int sampleTicks = 3600;
        private static int repeats = 3;
        private static int configuredPawnCount = 50;
        private static int[] counts = FullCounts;
        private static Workload[] workloads = Workloads;
        private static bool opticsProfileRequested;
        private static int workloadIndex, countIndex, repeatIndex, modeIndex;
        private static int phaseTick, nextDoorToggle, nextDoorGlowSample;
        private static bool walkingRight = true;
        private static int walkerTransitions, walkerTransitionsAtSampleStart;
        private static int walkerPathViolations, walkerPathViolationsAtSampleStart;
        private static IntVec3 lastWalkerPosition;
        private static IntVec3 walkerDestination, walkerDestinationAtSampleStart;
        private static bool movingTargetIsolation, storytellerWasEnabled;
        private static readonly List<Pawn> pausedAmbientPawns = new List<Pawn>();
        internal static bool MovingTargetIsolationActive => movingTargetIsolation;
        private static readonly List<Pawn> crossingPawns = new List<Pawn>();
        private static readonly List<IntVec3> crossingLastPositions = new List<IntVec3>();
        private static readonly List<bool> crossingMovingPositiveZ = new List<bool>();
        private static readonly List<int> crossingPawnMoveCounts = new List<int>();
        private static readonly List<int> crossingPawnMoveCountsAtSampleStart = new List<int>();
        private static int crossingMoves, crossingMovesAtSampleStart;
        private static long meshPoseRebuildsAtSampleStart, shadowRebuildsAtSampleStart;
        private static long shadowInvalidationsAtSampleStart, shadowAffectedLampsAtSampleStart;
        private static bool shadowRebuildCounterSupported, shadowInvalidationCountersSupported;
        private static int rotationChanges, rotationChangesAtSampleStart;
        private static float lastRotationHeading;
        private static int doorToggleCycles, doorOpenLitSamples, doorClosedDarkSamples;
        private static int doorToggleCyclesAtSampleStart, doorOpenSamplesAtSampleStart, doorClosedSamplesAtSampleStart;
        private static IntVec3 walkerStartCell;
        private static float rotatingHeadingStart;
        private static float latestOpenGlow = float.NaN, latestClosedGlow = float.NaN;
        private static Phase phase = Phase.Setup;
        private static Map map;
        private static IntVec3 origin, baseOrigin, movingTargetOrigin = IntVec3.Invalid;
        private static Pawn walker;
        private static readonly List<Building_Door> Doors = new List<Building_Door>();
        private static readonly List<Pawn> doorReceivers = new List<Pawn>();
        private static readonly List<IntVec3> doorReceiverCells = new List<IntVec3>();
        private static readonly List<Pawn> coverPawns = new List<Pawn>();
        private static readonly List<IntVec3> coverPawnCells = new List<IntVec3>();
        private static readonly List<Pawn> receiverPawns = new List<Pawn>();
        private static readonly List<IntVec3> receiverPawnCells = new List<IntVec3>();
        private static readonly List<Thing> coverBlockers = new List<Thing>();
        private static readonly List<IntVec3> coverBlockerCells = new List<IntVec3>();
        private static readonly List<string> coverBlockerKinds = new List<string>();
        private static long? workingSetBefore, workingSetAfter;
        private static long gcBytesBefore;
        private static int gc0Before, gc1Before, gc2Before;
        private static long gcBytesAfter;
        private static int gc0After, gc1After, gc2After;
        private static Dictionary<int, byte> publishedCells;
        private static object lightingMap;
        private static object searchlightMap;
        private static Type lightingMapType;
        private static Type integrationType;
        private static PropertyInfo measureFlush;
        private static MethodInfo flushTicks;
        private static long flushTicksStart;
        private static long[] stageStart;
        private static int unloadCycle;
        private static long managedMemoryBefore;
        private static bool allocationCounterValidated;
        private static string allocationCounterControlStatus = "unsupported";
        private static long allocationCounterProbeBytes;
        private static Type opticsProfilerType;
        private static PropertyInfo opticsEnabled;
        private static PropertyInfo opticsCounterNames;
        private static PropertyInfo opticsStageNames;
        private static MethodInfo opticsReset;
        private static MethodInfo opticsReadCounter;
        private static MethodInfo opticsReadStageCalls;
        private static MethodInfo opticsReadStageInclusiveTicks;
        private static MethodInfo opticsReadStageExclusiveTicks;
        private static string[] opticsCounters = new string[0];
        private static string[] opticsStages = new string[0];
        private static bool beamDiagnosticsEnabledAtSampleStart;
        private static bool flushTimingEnabledAtSampleStart;

        public LightingPerformanceCheck(Game game)
        {
            GenCommandLine.TryGetCommandLineArg("ds-lighting-performance-result", out resultPath);
            if (string.IsNullOrWhiteSpace(resultPath)) resultPath = Path.Combine(GenFilePaths.SaveDataFolderPath, "lighting-performance.txt");
            ReadOptions();
            ValidateAllocationCounter();
            TickProbe.Initialize(sampleTicks);
            Write("harness-created; assemblyMvid=" + typeof(Building_Searchlight).Assembly.ManifestModule.ModuleVersionId.ToString("D") +
                "; warmupTicks=" + warmupTicks + "; sampleTicks=" + sampleTicks + "; repeats=" + repeats +
                "; counts=" + string.Join(",", counts) + "; workloads=" + string.Join(",", workloads) +
                "; pawnCount=" + configuredPawnCount + "; opticsProfileRequested=" + opticsProfileRequested);
        }

        public override void StartedNewGame() => Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;

        public override void GameComponentUpdate()
        {
            if (phase != Phase.Finished && Current.ProgramState == ProgramState.Playing &&
                Find.TickManager.CurTimeSpeed != TimeSpeed.Ultrafast)
                Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
        }

        public override void GameComponentTick()
        {
            if (phase == Phase.Finished || Find.CurrentMap == null) return;
            try
            {
                int age = Find.TickManager.TicksGame - phaseTick;
                if (phase == Phase.Setup) Setup();
                else if (phase == Phase.Warmup && age >= warmupTicks) BeginSample();
                else if (phase == Phase.Sample && age >= sampleTicks) EndSample();
                else if (phase == Phase.FinishSample) FinishSample();
                else if (phase == Phase.Cleanup && age >= 30) AdvanceCase();
                else if (phase == Phase.MemoryCheck) RunMapUnloadCycle();
                if (phase == Phase.Warmup || phase == Phase.Sample) DriveWorkload();
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void ReadOptions()
        {
            string value;
            if (GenCommandLine.TryGetCommandLineArg("ds-lighting-warmup", out value) && int.TryParse(value, out int n)) warmupTicks = Math.Max(1, n);
            if (GenCommandLine.TryGetCommandLineArg("ds-lighting-sample", out value) && int.TryParse(value, out n)) sampleTicks = Math.Max(10, n);
            if (GenCommandLine.TryGetCommandLineArg("ds-lighting-repeats", out value) && int.TryParse(value, out n)) repeats = Math.Max(1, n);
            if (GenCommandLine.TryGetCommandLineArg("ds-lighting-pawns", out value))
            {
                if (!int.TryParse(value, out n) || n < 0 || n > 500) throw new ArgumentException("Invalid pawn count: " + value);
                configuredPawnCount = n;
            }
            if (GenCommandLine.TryGetCommandLineArg("ds-lighting-counts", out value)) counts = ParseInts(value, FullCounts);
            if (GenCommandLine.TryGetCommandLineArg("ds-lighting-workloads", out value))
                workloads = value.Split(',').Select(s => (Workload)Enum.Parse(typeof(Workload), s, true)).ToArray();
            opticsProfileRequested = GenCommandLine.CommandLineArgPassed("ds-optics-profile");
        }

        private static int[] ParseInts(string text, int[] fallback) => text.Split(',').Select(s =>
        {
            if (!int.TryParse(s, out int n) || n < 0 || n > 100) throw new ArgumentException("Invalid lamp count: " + s);
            return n;
        }).Distinct().ToArray();

        private static void ValidateAllocationCounter()
        {
            if (ThreadAllocatedBytes == null)
            {
                allocationCounterControlStatus = "unsupported";
                Write("allocation-counter-control; status=unsupported; metric=managedHeapEstimate; reason=api-missing");
                return;
            }

            try
            {
                long before = Convert.ToInt64(ThreadAllocatedBytes.Invoke(null, null));
                byte[][] payloads = new byte[8][];
                for (int i = 0; i < payloads.Length; i++) payloads[i] = new byte[65536];
                GC.KeepAlive(payloads);
                long after = Convert.ToInt64(ThreadAllocatedBytes.Invoke(null, null));
                allocationCounterProbeBytes = after - before;
                allocationCounterValidated = allocationCounterProbeBytes >= 8L * 65536L;
                allocationCounterControlStatus = allocationCounterValidated ? "passed" : "failed";
                Write("allocation-counter-control; status=" + allocationCounterControlStatus +
                    "; metric=" + (allocationCounterValidated ? "threadAllocatedBytes" : "managedHeapEstimate") +
                    "; allocatedBytes=" + allocationCounterProbeBytes + "; expectedMinimumBytes=" + (8L * 65536L));
            }
            catch (Exception ex)
            {
                allocationCounterValidated = false;
                allocationCounterControlStatus = "failed";
                Write("allocation-counter-control; status=failed; metric=managedHeapEstimate; reason=" + ex.GetType().Name);
            }
        }

        private static void Setup()
        {
            map = Find.CurrentMap;
            // Without this research a light needs an operator to track.
            Find.ResearchManager.FinishProject(ResearchProjectDef.Named("GunTurrets"), doCompletionLetter: false);
            // Full runs cross the day when RimWorld pauses for colony names.
            Faction.OfPlayer.Name = "Performance fixture";
            if (map.Parent is Settlement settlement)
            {
                settlement.Name = "Benchmark settlement";
                settlement.namedByPlayer = true;
            }
            baseOrigin = FindOpenFixture(map);
            origin = baseOrigin;
            Find.CameraDriver.SetRootPosAndSize(origin.ToVector3Shifted(), 30f);
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray())
            {
                pawn.jobs.StopAll();
                pawn.pather.StopDead();
                Job wait = JobMaker.MakeJob(JobDefOf.Wait);
                wait.expiryInterval = 100000;
                pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
            }
            GameDataSaveLoader.SaveGame("lighting-performance-baseline");
            Write("baseline-save; file=" + GenFilePaths.FilePathForSavedGame("lighting-performance-baseline") +
                "; worldSeed=" + ReadWorldSeed() + "; startingTile=" + map.Tile);
            lightingMapType = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.BeamLightingMap", true);
            integrationType = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.LightingIntegration", true);
            measureFlush = integrationType.GetProperty("MeasureFlush", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            flushTicks = integrationType.GetMethod("FlushTicks", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            BindingFlags anyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            if (!(bool)integrationType.GetProperty("Available", anyStatic).GetValue(null))
                throw new InvalidOperationException("The glow grid could not be patched; lit lamps would publish nothing.");
            publishedCells = (Dictionary<int, byte>)integrationType.GetMethod("CellMaximums", anyStatic).Invoke(null, new object[] { map });
            lightingMap = GetLightingDiagnostics();
            searchlightMap = GetSearchlightMapDiagnostics();
            if (lightingMap != null) SetDiagnosticCollection(true);
            InitializeOpticsProfiler();
            TickProbe.Begin();
            TickProbe.End();
            BuildCase();
            StartMode(0);
        }

        private static IntVec3 FindOpenFixture(Map currentMap)
        {
            IntVec3 desired = currentMap.Center;
            for (int r = 0; r < 60; ++r)
            for (int dx = -r; dx <= r; ++dx)
            for (int dz = -r; dz <= r; ++dz)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                IntVec3 c = desired + new IntVec3(dx, 0, dz);
                if (!c.InBounds(currentMap) || !c.Walkable(currentMap) || c.Roofed(currentMap)) continue;
                bool open = true;
                IntVec3 movingPawnStart = c + new IntVec3(38, 0, 0);
                IntVec3 movingPawnLeft = c + new IntVec3(35, 0, 0);
                IntVec3 movingPawnRight = c + new IntVec3(40, 0, 0);
                if (!movingPawnStart.Walkable(currentMap) || !movingPawnLeft.Walkable(currentMap) || !movingPawnRight.Walkable(currentMap)) open = false;
                for (int lane = -24; lane <= 25 && open; lane++)
                {
                    IntVec3 start = c + new IntVec3(-12, 0, lane);
                    IntVec3 end = start + new IntVec3(60, 0, 0);
                    IntVec3 doorCell = start + new IntVec3(24, 0, 0);
                    IntVec3 doorSample = start + new IntVec3(30, 0, 0);
                    IntVec3[] denseBlockers = {
                        start + new IntVec3(17, 0, 0), start + new IntVec3(23, 0, 1), start + new IntVec3(28, 0, 0),
                        start + new IntVec3(34, 0, 0), start + new IntVec3(39, 0, -1)
                    };
                    if (!start.InBounds(currentMap) || !end.InBounds(currentMap) ||
                        !start.Walkable(currentMap) || start.Roofed(currentMap) || !doorCell.Walkable(currentMap) || !doorSample.Walkable(currentMap) ||
                        !FixtureCellAvailable(currentMap, start + new IntVec3(30, 0, 0)) ||
                        denseBlockers.Any(cell => !cell.InBounds(currentMap) || !cell.Walkable(currentMap) || cell.Roofed(currentMap) ||
                            !FixtureCellAvailable(currentMap, cell)) ||
                        !BeamField.Clear(currentMap, start, end) ||
                        !BeamField.Clear(currentMap, start, movingPawnStart) ||
                        !BeamField.Clear(currentMap, start, movingPawnLeft) || !BeamField.Clear(currentMap, start, movingPawnRight)) open = false;
                }
                if (open) return c;
            }
            throw new InvalidOperationException("Could not find an open 120-cell test corridor.");
        }

        private static IntVec3 FindOpenMovingTargetFixture(Map currentMap, IntVec3 preferred)
        {
            for (int radius = 0; radius < 60; radius++)
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius) continue;
                IntVec3 candidate = preferred + new IntVec3(dx, 0, dz);
                IntVec3[] cells = MovingTargetCells(candidate).ToArray();
                if (cells.Any(cell => !cell.InBounds(currentMap) || !cell.Walkable(currentMap) ||
                    cell.Roofed(currentMap) || !MovingTargetCellUnoccupied(currentMap, cell))) continue;

                bool clear = true;
                for (int lane = -24; lane <= 25 && clear; lane++)
                {
                    IntVec3 lamp = candidate + new IntVec3(-12, 0, lane);
                    clear = lamp.InBounds(currentMap) && lamp.Walkable(currentMap) &&
                        MovingTargetCellUnoccupied(currentMap, lamp) &&
                        cells.All(cell => lamp.DistanceToSquared(cell) <= 60 * 60 && BeamField.Clear(currentMap, lamp, cell));
                }
                if (clear) return candidate;
            }
            throw new InvalidOperationException("Could not find six adjacent target cells visible from every MovingTarget lane.");
        }

        private static IEnumerable<IntVec3> MovingTargetCells(IntVec3 fixtureOrigin) =>
            Enumerable.Range(35, 6).Select(x => fixtureOrigin + new IntVec3(x, 0, 0));

        private static bool MovingTargetCellUnoccupied(Map currentMap, IntVec3 cell) =>
            !cell.GetThingList(currentMap).Any(thing => thing is Pawn || thing is Building);

        private static void PrepareMovingTargetPath()
        {
            foreach (IntVec3 cell in MovingTargetCells(origin))
            {
                if (cell.Fogged(map)) map.fogGrid.Unfog(cell);
                foreach (Thing thing in cell.GetThingList(map).ToArray())
                    if (thing is Plant || (thing.def.category == ThingCategory.Item && thing.BaseBlockChance() > 0f))
                        thing.Destroy(DestroyMode.Vanish);
                if (map.terrainGrid.TerrainAt(cell) != TerrainDefOf.Soil)
                    map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
            }
        }

        private static void BuildCase()
        {
            ClearCase();
            Workload workload = workloads[workloadIndex];
            int count = counts[countIndex];
            origin = baseOrigin;
            SetAmbientIsolation(workload == Workload.MovingTarget || workload == Workload.TowerWalls);
            if (workload == Workload.MovingTarget && count > 0)
            {
                if (!movingTargetOrigin.IsValid) movingTargetOrigin = FindOpenMovingTargetFixture(map, baseOrigin);
                origin = movingTargetOrigin;
                PrepareMovingTargetPath();
                Write("moving-target-arena; origin=" + origin + "; cells=" + string.Join(",", MovingTargetCells(origin)));
            }
            Find.CameraDriver.SetRootPosAndSize(origin.ToVector3Shifted(), 30f);
            if (IsCoverWorkload(workload) && count > 50)
                throw new ArgumentException("Cover workloads support at most 50 lamps so each has a distinct receiver lane.");
            bool crossingWorkload = IsCrossingWorkload(workload);
            if (crossingWorkload && count > 0) BuildCrossingPawns(count);
            if (workload == Workload.MovingTarget && count > 0)
            {
                PawnKindDef walkerKind = DefDatabase<PawnKindDef>.GetNamed("Pirate", false) ?? PawnKindDefOf.Colonist;
                var request = new PawnGenerationRequest(walkerKind, Faction.OfAncientsHostile,
                    developmentalStages: DevelopmentalStage.Adult, mustBeCapableOfViolence: true);
                // Use the same movement attributes in all repetitions without changing the map's RNG stream.
                Rand.PushState(1729);
                try { walker = PawnGenerator.GeneratePawn(request); }
                finally { Rand.PopState(); }
                GenSpawn.Spawn(walker, origin + new IntVec3(38, 0, 0), map);
                walker.jobs.StopAll();
                walker.pather.StopDead();
                // Drive the vanilla path follower ourselves so needs, health and AI do not interrupt the workload.
                Find.TickManager.DeRegisterAllTickabilityFor(walker);
                walkingRight = true;
                walkerDestination = origin + new IntVec3(39, 0, 0);
                walkerPathViolations = 0;
                StartWalkerMove();
                lastWalkerPosition = walker.Position;
                walkerTransitions = 0;
            }
            ThingDef lightDef = DefDatabase<ThingDef>.GetNamed(workload == Workload.TowerWalls ? "DS_SearchlightTower" : "DS_SearchlightTurret", true);
            if (workload == Workload.TowerWalls) BuildTowerWalls();
            for (int i = 0; i < count; i++)
            {
                int lane = count <= 1 ? 0 : (int)Math.Round(i * 49.0 / (count - 1));
                IntVec3 p = origin + new IntVec3(-12, 0, -24 + lane);
                Building_Searchlight lamp = (Building_Searchlight)GenSpawn.Spawn(lightDef, p, map);
                var breakdown = lamp.GetComp<CompBreakdownable>();
                if (breakdown != null) map.GetComponent<BreakdownManager>().Deregister(breakdown);
                lamp.GetComp<CompPowerTrader>().PowerOn = true;
                lamp.SetMode(IsRotatingWorkload(workload) || workload == Workload.MovingTarget
                    ? SearchlightMode.Sweep : SearchlightMode.Fixed);
                int aimDistance = workload == Workload.ToggledDoor ? 30 : 60;
                lamp.SetAimCell(p + new IntVec3(aimDistance, 0, 0));
                if (workload == Workload.MovingTarget)
                {
                    lamp.SetMode(SearchlightMode.Automatic);
                    lamp.SelectManualTarget(walker);
                }
                else if (workload == Workload.CrossingTracking)
                {
                    lamp.SetMode(SearchlightMode.Automatic);
                    lamp.SelectManualTarget(crossingPawns[i]);
                }
                Lamps.Add(lamp);
                if (workload == Workload.ToggledDoor)
                {
                    ThingDef doorDef = DefDatabase<ThingDef>.GetNamed("Door", true);
                    Thing door = ThingMaker.MakeThing(doorDef, GenStuff.DefaultStuffFor(doorDef));
                    Doors.Add((Building_Door)GenSpawn.Spawn(door, p + new IntVec3(24, 0, 0), map, Rot4.North));
                    IntVec3 receiverCell = p + new IntVec3(30, 0, 0);
                    var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                        developmentalStages: DevelopmentalStage.Adult);
                    Pawn receiver = PawnGenerator.GeneratePawn(request);
                    GenSpawn.Spawn(receiver, receiverCell, map);
                    map.fogGrid.Unfog(receiverCell);
                    receiver.jobs.StopAll();
                    receiver.pather.StopDead();
                    // The probe must stay spawned for lighting. A normal Wait
                    // job can be interrupted by pawn AI during the full run.
                    Find.TickManager.DeRegisterAllTickabilityFor(receiver);
                    doorReceivers.Add(receiver);
                    doorReceiverCells.Add(receiverCell);
                }
            }
            if (IsRotatingWorkload(workload))
                foreach (Building_Searchlight lamp in Lamps) lamp.SetSweepAngle(180f);
            if (IsCoverWorkload(workload)) BuildCoverPawns(configuredPawnCount, workload);
            rotationChanges = 0;
            towerLitTicks = 0;
            if (Lamps.Count > 0) lastRotationHeading = Lamps[0].AimHeading;
            nextDoorToggle = Find.TickManager.TicksGame + DoorToggleInterval;
            nextDoorGlowSample = int.MaxValue;
            doorToggleCycles = doorOpenLitSamples = doorClosedDarkSamples = 0;
            latestOpenGlow = latestClosedGlow = float.NaN;
            Write("case; workload=" + workload + "; lamps=" + count + "; mode=" + ModeName(modeIndex) +
                "; pawnCount=" + coverPawns.Count + "; receivers=" + receiverPawns.Count + "; receiverCells=" + string.Join(",", receiverPawnCells) +
                "; receiverArrangement=" + ReceiverArrangement(workload) + "; blockers=" + coverBlockers.Count +
                "; blockerKinds=" + CoverBlockerSummary() + "; blockerPlacements=" + CoverBlockerPlacements() +
                "; receiverModel=" + ReceiverModel(workload) +
                "; mapId=" + map.uniqueID + "; mapSize=" + map.Size + "; origin=" + origin + "; tile=" + map.Tile);
        }

        private static void ClearCase()
        {
            foreach (Building_Searchlight lamp in Lamps.ToArray()) if (!lamp.Destroyed) lamp.Destroy(DestroyMode.Vanish);
            Lamps.Clear();
            Pawn oldWalker = walker;
            walker = null;
            if (oldWalker != null && !oldWalker.Destroyed) oldWalker.Destroy(DestroyMode.Vanish);
            foreach (Pawn pawn in crossingPawns.ToArray()) if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
            crossingPawns.Clear();
            crossingLastPositions.Clear();
            crossingMovingPositiveZ.Clear();
            crossingPawnMoveCounts.Clear();
            crossingPawnMoveCountsAtSampleStart.Clear();
            foreach (Pawn pawn in coverPawns.ToArray()) if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
            coverPawns.Clear();
            coverPawnCells.Clear();
            receiverPawns.Clear();
            receiverPawnCells.Clear();
            foreach (Thing blocker in coverBlockers.ToArray()) if (!blocker.Destroyed) blocker.Destroy(DestroyMode.Vanish);
            coverBlockers.Clear();
            coverBlockerCells.Clear();
            coverBlockerKinds.Clear();
            foreach (Thing wall in towerWalls) if (!wall.Destroyed) wall.Destroy(DestroyMode.Vanish);
            towerWalls.Clear();
            foreach (IntVec3 cell in towerRoofs) map.roofGrid.SetRoof(cell, null);
            towerRoofs.Clear();
            foreach (Building_Door door in Doors.ToArray()) if (!door.Destroyed) door.Destroy(DestroyMode.Vanish);
            Doors.Clear();
            foreach (Pawn pawn in doorReceivers.ToArray()) if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
            doorReceivers.Clear();
            doorReceiverCells.Clear();
        }

        private static void SetAmbientIsolation(bool active)
        {
            if (movingTargetIsolation == active) return;
            movingTargetIsolation = active;
            if (active)
            {
                // A wild rat killed the tracked pawn in a long run. In TowerWalls, ticks with the lamps off
                // varied threefold between repeats. Hold ambient actors in both conditions of these cases.
                storytellerWasEnabled = DebugSettings.enableStoryteller;
                DebugSettings.enableStoryteller = false;
                pausedAmbientPawns.AddRange(map.mapPawns.AllPawnsSpawned);
                foreach (Pawn pawn in pausedAmbientPawns) Find.TickManager.DeRegisterAllTickabilityFor(pawn);
                Write("moving-target-isolation; ambientPawnsPaused=" + pausedAmbientPawns.Count);
            }
            else
            {
                foreach (Pawn pawn in pausedAmbientPawns)
                    if (pawn.Spawned && pawn.Map == map) Find.TickManager.RegisterAllTickabilityFor(pawn);
                pausedAmbientPawns.Clear();
                DebugSettings.enableStoryteller = storytellerWasEnabled;
            }
        }

        private static bool IsRotatingWorkload(Workload workload) =>
            workload == Workload.Rotating || workload == Workload.CrossingRotating || workload == Workload.TowerWalls;

        // Towers sweeping over a wall six cells ahead and a roofed building behind it, with held pawns
        // on both sides of the building and inside. Every ray that reaches a pawn passes over walls.
        private static void BuildTowerWalls()
        {
            IntVec3 lampLine = origin + new IntVec3(-12, 0, 0);
            for (int z = -30; z <= 31; z++)
            {
                foreach (int x in new[] { 6, 24, 32 })
                {
                    IntVec3 cell = lampLine + new IntVec3(x, 0, z);
                    towerWalls.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), cell, map));
                }
                for (int x = 24; x <= 32; x++)
                {
                    IntVec3 cell = lampLine + new IntVec3(x, 0, z);
                    if (cell.Roofed(map)) continue;
                    map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                    towerRoofs.Add(cell);
                }
            }
            int[] columns = { 12, 18, 28, 50, 56 };
            for (int i = 0; i < TowerWallsPawns; i++)
                SpawnHeldFixturePawn(lampLine + new IntVec3(columns[i % columns.Length], 0, -24 + 5 * (i / columns.Length) + i % columns.Length), i, hostile: false);
        }

        private static bool IsCrossingWorkload(Workload workload) =>
            workload == Workload.CrossingStationary || workload == Workload.CrossingRotating || workload == Workload.CrossingTracking;

        private static bool IsCoverWorkload(Workload workload) =>
            workload == Workload.NoCover || workload == Workload.StaticCover || workload == Workload.DenseCover;

        private static void BuildCrossingPawns(int count)
        {
            bool tracking = workloads[workloadIndex] == Workload.CrossingTracking;
            PawnKindDef walkerKind = tracking
                ? (DefDatabase<PawnKindDef>.GetNamed("Pirate", false) ?? PawnKindDefOf.Colonist)
                : PawnKindDefOf.Colonist;
            Faction faction = tracking ? Faction.OfAncientsHostile : Faction.OfPlayer;
            int seed = GenText.StableStringHash(PerformanceSeed.Value);
            for (int i = 0; i < count; i++)
            {
                int lane = LampLane(i, count);
                int crossingX = 12 + i * 2;
                IntVec3 negativeZ = origin + new IntVec3(crossingX, 0, -24 + lane - 4);
                IntVec3 positiveZ = origin + new IntVec3(crossingX, 0, -24 + lane + 4);
                bool movingPositiveZ = ((seed + i * 104729) & 1) == 0;
                Pawn pawn;
                Rand.PushState(unchecked(seed + i * 104729));
                try
                {
                    var request = new PawnGenerationRequest(walkerKind, faction,
                        developmentalStages: DevelopmentalStage.Adult, mustBeCapableOfViolence: true);
                    pawn = PawnGenerator.GeneratePawn(request);
                }
                finally { Rand.PopState(); }
                IntVec3 start = movingPositiveZ ? negativeZ : positiveZ;
                IntVec3 destination = movingPositiveZ ? positiveZ : negativeZ;
                bool clearCrossing = true;
                for (int dz = -4; dz <= 4; dz++)
                    if (!(origin + new IntVec3(crossingX, 0, -24 + lane + dz)).Walkable(map)) clearCrossing = false;
                if (!clearCrossing || !start.Walkable(map) || !destination.Walkable(map))
                    throw new InvalidOperationException("Crossing lane is not walkable: " + start + " -> " + destination);
                GenSpawn.Spawn(pawn, start, map);
                map.fogGrid.Unfog(start);
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, destination), JobCondition.InterruptForced);
                crossingPawns.Add(pawn);
                crossingLastPositions.Add(pawn.Position);
                crossingMovingPositiveZ.Add(movingPositiveZ);
                crossingPawnMoveCounts.Add(0);
            }
            crossingMoves = 0;
        }

        private static void BuildCoverPawns(int pawnCount, Workload workload)
        {
            if (Lamps.Count > 0 && pawnCount < Lamps.Count)
                throw new ArgumentException("PawnCount must be at least the lamp count for cover workloads; each beam needs one receiver.");
            int seed = GenText.StableStringHash(PerformanceSeed.Value);
            for (int i = 0; i < Lamps.Count; i++)
            {
                Building_Searchlight lamp = Lamps[i];
                IntVec3 cell = lamp.Position + new IntVec3(60, 0, 0);
                Pawn receiver = SpawnHeldFixturePawn(cell, i, hostile: true);
                receiverPawns.Add(receiver);
                receiverPawnCells.Add(cell);
                lamp.SetMode(SearchlightMode.Automatic);
                lamp.SetAimCell(cell);
                lamp.SelectManualTarget(receiver);
            }

            if (workload == Workload.StaticCover) BuildStaticCoverBlockers();
            else if (workload == Workload.DenseCover) BuildDenseCoverBlockers();

            for (int i = Lamps.Count; i < pawnCount; i++) SpawnHeldFixturePawn(FindNoCoverCell(), i, hostile: false);
        }

        private static Pawn SpawnHeldFixturePawn(IntVec3 cell, int index, bool hostile)
        {
            int seed = GenText.StableStringHash(PerformanceSeed.Value);
            PawnKindDef kind = hostile
                ? (DefDatabase<PawnKindDef>.GetNamed("Pirate", false) ?? PawnKindDefOf.Colonist)
                : PawnKindDefOf.Colonist;
            Faction faction = hostile ? Faction.OfAncientsHostile : Faction.OfPlayer;
            Pawn pawn;
            Rand.PushState(unchecked(seed + index * 104729));
            try
            {
                var request = new PawnGenerationRequest(kind, faction, developmentalStages: DevelopmentalStage.Adult);
                pawn = PawnGenerator.GeneratePawn(request);
            }
            finally { Rand.PopState(); }

            GenSpawn.Spawn(pawn, cell, map);
            if (!pawn.Spawned || pawn.Position != cell)
                throw new InvalidOperationException("Fixture pawn did not spawn at its requested cell: " + cell);
            map.fogGrid.Unfog(cell);
            pawn.jobs.StopAll();
            pawn.pather.StopDead();
            Find.TickManager.DeRegisterAllTickabilityFor(pawn);
            coverPawns.Add(pawn);
            coverPawnCells.Add(cell);
            return pawn;
        }

        private static IntVec3 FindNoCoverCell()
        {
            int zDirection = origin.z < map.Size.z / 2 ? 1 : -1;
            IntVec3 center = origin + new IntVec3(0, 0, 75 * zDirection);
            for (int radius = 0; radius < 60; radius++)
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius) continue;
                IntVec3 cell = center + new IntVec3(dx, 0, dz);
                if (!CanPlaceCoverPawn(cell)) continue;
                if (Lamps.Any(lamp => Math.Abs(cell.z - lamp.Position.z) < 8)) continue;
                return cell;
            }
            throw new InvalidOperationException("Could not find enough walkable off-beam cells for held ambient pawns.");
        }

        private static void BuildStaticCoverBlockers()
        {
            ThingDef chunk = DefDatabase<ThingDef>.GetNamed("ChunkGranite", true);
            foreach (Building_Searchlight lamp in Lamps)
            {
                IntVec3 cell = lamp.Position + new IntVec3(30, 0, 0);
                PlaceCoverBlocker(chunk, cell, "chunk");
            }
        }

        private static void BuildDenseCoverBlockers()
        {
            ThingDef chunk = DefDatabase<ThingDef>.GetNamed("ChunkGranite", true);
            ThingDef plant = FindCoverPlantDef();
            ThingDef partialBuilding = DefDatabase<ThingDef>.GetNamed("Sandbags", true);
            foreach (Building_Searchlight lamp in Lamps)
            {
                PlaceCoverBlocker(chunk, lamp.Position + new IntVec3(17, 0, 0), "chunk");
                PlaceCoverBlocker(plant, lamp.Position + new IntVec3(23, 0, 1), "plant");
                PlaceCoverBlocker(partialBuilding, lamp.Position + new IntVec3(28, 0, 0), "partialBuilding");
                PlaceCoverBlocker(chunk, lamp.Position + new IntVec3(34, 0, 0), "chunk");
                PlaceCoverBlocker(plant, lamp.Position + new IntVec3(39, 0, -1), "plant");
            }
        }

        private static ThingDef FindCoverPlantDef()
        {
            string[] candidates = { "Plant_TreeOak", "Plant_Bush", "Plant_Brambles", "Plant_TallGrass" };
            foreach (string name in candidates)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(name, false);
                if (def == null) continue;
                Thing probe = ThingMaker.MakeThing(def);
                if (ReadCoverOpacity(probe) > 0f) return def;
            }
            throw new InvalidOperationException("No vanilla plant definition has positive shadow opacity for DenseCover.");
        }

        private static void PlaceCoverBlocker(ThingDef def, IntVec3 cell, string kind)
        {
            if (def == null) throw new InvalidOperationException("Missing cover blocker definition for " + kind + ".");
            if (!cell.InBounds(map) || !cell.Walkable(map) || cell.Roofed(map) || coverBlockerCells.Contains(cell))
                throw new InvalidOperationException("Invalid or duplicate cover blocker cell: " + cell);
            if (map.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn || thing is Building_Searchlight || thing is Building_Door))
                throw new InvalidOperationException("Cover blocker cell is occupied by a pawn or fixture building: " + cell);

            Thing blocker = def.MadeFromStuff
                ? ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def))
                : ThingMaker.MakeThing(def);
            GenSpawn.Spawn(blocker, cell, map);
            if (!blocker.Spawned || blocker.Position != cell)
                throw new InvalidOperationException("Cover blocker did not spawn at its requested cell: " + kind + " @ " + cell);
            float opacity = ReadCoverOpacity(blocker);
            if (opacity <= 0f) throw new InvalidOperationException("Cover blocker has zero opacity: " + kind + " / " + def.defName);
            coverBlockers.Add(blocker);
            coverBlockerCells.Add(cell);
            coverBlockerKinds.Add(kind);
        }

        private static float ReadCoverOpacity(Thing thing)
        {
            Type shadowFieldType = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.BeamShadowField", true);
            MethodInfo opacity = shadowFieldType.GetMethod("Opacity", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (opacity == null) throw new MissingMethodException(shadowFieldType.FullName, "Opacity");
            return Convert.ToSingle(opacity.Invoke(null, new object[] { thing }));
        }

        private static bool CanPlaceCoverPawn(IntVec3 cell)
        {
            if (!cell.InBounds(map) || !cell.Walkable(map) || cell.Roofed(map) || coverPawnCells.Contains(cell)) return false;
            return !map.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn || thing is Building_Searchlight || thing is Building_Door);
        }

        private static bool FixtureCellAvailable(Map currentMap, IntVec3 cell) =>
            !currentMap.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn || thing is Building_Searchlight || thing is Building_Door);

        private static string CoverBlockerSummary() => coverBlockerKinds.Count == 0 ? "none" :
            string.Join(",", coverBlockerKinds.GroupBy(kind => kind)
                .OrderBy(group => group.Key).Select(group => group.Key + ":" + group.Count()));

        private static string CoverBlockerPlacements() => string.Join(",", coverBlockers.Select((blocker, i) =>
            coverBlockerKinds[i] + ":" + blocker.def.defName + "@" + coverBlockerCells[i]));

        private static int LampLane(int index, int count) => count <= 1 ? 0 : (int)Math.Round(index * 49.0 / (count - 1));

        private static void StartMode(int index)
        {
            modeIndex = index;
            foreach (Building_Searchlight lamp in Lamps) lamp.GetComp<CompPowerTrader>().PowerOn = LampsOn(modeIndex);
            if (workloads[workloadIndex] == Workload.CrossingRotating)
            {
                foreach (Building_Searchlight lamp in Lamps)
                {
                    lamp.SetMode(SearchlightMode.Fixed);
                    lamp.SetMode(SearchlightMode.Sweep);
                    lamp.SetSweepAngle(180f);
                }
                rotationChanges = 0;
                if (Lamps.Count > 0) lastRotationHeading = Lamps[0].AimHeading;
            }
            if (lightingMap == null) lightingMap = GetLightingDiagnostics();
            if (lightingMap != null) SetDiagnosticCollection(true);
            Write("mode-set; mode=" + ModeName(modeIndex));
            phase = Phase.Warmup;
            phaseTick = Find.TickManager.TicksGame;
        }

        // The first repeat measures the lamps off first; each following repeat reverses the order.
        private static bool LampsOn(int order) => (order == 0) == ((repeatIndex & 1) != 0);

        private static string ModeName(int order) => LampsOn(order) ? "LampsOn" : "LampsOff";

        // A switched-off lamp holds no lock, whichever target the fixture gave it.
        private static Pawn ExpectedLock(Pawn target) => LampsOn(modeIndex) ? target : null;

        // Runs after the tick has been timed, so it adds nothing to the measurement.
        internal static void CheckSampleTick()
        {
            if (phase != Phase.Sample && phase != Phase.FinishSample) return;
            bool on = LampsOn(modeIndex);
            for (int i = 0; i < Lamps.Count; i++)
                if (Lamps[i].IsOperating != on || (!on && Lamps[i].LockedTarget != null))
                {
                    Fail(new InvalidOperationException("Lamp state changed during a " + ModeName(modeIndex) + " sample; tick=" +
                        Find.TickManager.TicksGame + "; lamp=" + Lamps[i].Position + "; operating=" + Lamps[i].IsOperating +
                        "; locked=" + (Lamps[i].LockedTarget != null)));
                    return;
                }
            if (!on && publishedCells.Count != 0)
                Fail(new InvalidOperationException("Switched-off lamps left published light; tick=" + Find.TickManager.TicksGame +
                    "; cells=" + publishedCells.Count));
        }

        private static void BeginSample()
        {
            ValidateCase();
            ResetOpticsProfiler();
            walkerStartCell = walker == null ? IntVec3.Invalid : walker.Position;
            walkerTransitionsAtSampleStart = walkerTransitions;
            walkerPathViolationsAtSampleStart = walkerPathViolations;
            walkerDestinationAtSampleStart = walkerDestination;
            crossingMovesAtSampleStart = crossingMoves;
            crossingPawnMoveCountsAtSampleStart.Clear();
            crossingPawnMoveCountsAtSampleStart.AddRange(crossingPawnMoveCounts);
            rotationChangesAtSampleStart = rotationChanges;
            towerLitTicksAtSampleStart = towerLitTicks;
            rotatingHeadingStart = Lamps.Count == 0 ? 0f : Lamps[0].AimHeading;
            doorToggleCyclesAtSampleStart = doorToggleCycles;
            doorOpenSamplesAtSampleStart = doorOpenLitSamples;
            doorClosedSamplesAtSampleStart = doorClosedDarkSamples;
            stageStart = ReadCounters();
            flushTicksStart = ReadFlushTicks();
            meshPoseRebuildsAtSampleStart = SumLampCounter("MeshPoseCount", out _);
            shadowRebuildsAtSampleStart = SumLampCounter("ShadowInvalidationRebuildCount", out shadowRebuildCounterSupported);
            shadowInvalidationsAtSampleStart = ReadOptionalCounter(searchlightMap, "ShadowInvalidationNotifications", out shadowInvalidationCountersSupported);
            shadowAffectedLampsAtSampleStart = ReadOptionalCounter(searchlightMap, "ShadowInvalidatedLampCount", out bool affectedLampCounterSupported);
            shadowInvalidationCountersSupported &= affectedLampCounterSupported;
            if (measureFlush != null) measureFlush.SetValue(null, true);
            beamDiagnosticsEnabledAtSampleStart = ReadBeamDiagnosticsEnabled();
            flushTimingEnabledAtSampleStart = measureFlush != null;
            TickProbe.Begin();
            phase = Phase.Sample;
            phaseTick = Find.TickManager.TicksGame;
        }

        private static void EndSample()
        {
            TickProbe.StopAtBoundary();
            if (measureFlush != null) measureFlush.SetValue(null, false);
            SetDiagnosticCollection(false);
            phase = Phase.FinishSample;
        }

        private static void FinishSample()
        {
            long[] raw = TickProbe.End();
            if (Lamps.Any(lamp => lamp.IsOperating != LampsOn(modeIndex)))
                throw new InvalidOperationException("A measured lamp changed power state before the sample finished.");
            if (raw.Length != sampleTicks) throw new InvalidOperationException("Expected " + sampleTicks + " measured ticks; captured " + raw.Length + ".");
            double[] ms = raw.Select(t => t * 1000.0 / Stopwatch.Frequency).OrderBy(x => x).ToArray();
            long[] stageEnd = ReadCounters();
            long flushDelta = ReadFlushTicks() - flushTicksStart;
            long meshPoseRebuilds = SumLampCounter("MeshPoseCount", out _) - meshPoseRebuildsAtSampleStart;
            long shadowRebuilds = SumLampCounter("ShadowInvalidationRebuildCount", out _) - shadowRebuildsAtSampleStart;
            long shadowInvalidations = ReadOptionalCounter(searchlightMap, "ShadowInvalidationNotifications", out _)-shadowInvalidationsAtSampleStart;
            long shadowAffectedLamps = ReadOptionalCounter(searchlightMap, "ShadowInvalidatedLampCount", out _) - shadowAffectedLampsAtSampleStart;
            int pawnMoves = crossingMoves - crossingMovesAtSampleStart;
            int movingPawns = 0;
            for (int i = 0; i < crossingPawnMoveCounts.Count && i < crossingPawnMoveCountsAtSampleStart.Count; i++)
                if (crossingPawnMoveCounts[i] > crossingPawnMoveCountsAtSampleStart[i]) movingPawns++;
            Write("sample; mode=" + ModeName(modeIndex) + "; workload=" + workloads[workloadIndex] + "; lamps=" + counts[countIndex] +
                "; repeat=" + (repeatIndex + 1) + "; ticks=" + raw.Length + "; medianMs=" + Percentile(ms, 0.50).ToString("F5") +
                "; p95Ms=" + Percentile(ms, 0.95).ToString("F5") + "; meanMs=" + ms.Average().ToString("F5") +
                "; pawnCount=" + coverPawns.Count + "; receivers=" + receiverPawns.Count + "; blockers=" + coverBlockers.Count +
                "; blockerKinds=" + CoverBlockerSummary() + "; receiverArrangement=" + ReceiverArrangement(workloads[workloadIndex]) +
                "; receiverModel=" + ReceiverModel(workloads[workloadIndex]) +
                "; beamDiagnostics=" + (beamDiagnosticsEnabledAtSampleStart ? "enabled" : "unavailable-or-disabled") +
                "; flushTiming=" + (flushTimingEnabledAtSampleStart ? "enabled" : "unavailable") +
                "; allocationMetric=" + (allocationCounterValidated ? "threadAllocatedBytes" : "managedHeapEstimate") +
                "; allocationCounterControl=" + allocationCounterControlStatus + "; allocationCounterProbeBytes=" + allocationCounterProbeBytes +
                "; allocationDeltaBytes=" + (gcBytesAfter - gcBytesBefore) + "; gcCollections=" + (gc0After-gc0Before) + "," + (gc1After-gc1Before) + "," + (gc2After-gc2Before) +
                "; workingSetDelta=" + (workingSetBefore.HasValue && workingSetAfter.HasValue
                    ? (workingSetAfter.Value - workingSetBefore.Value).ToString() : "unavailable") +
                "; generationMs=" + StageMs(stageStart, stageEnd, 1).ToString("F5") +
                "; aggregationMs=" + StageMs(stageStart, stageEnd, 3).ToString("F5") +
                "; invalidationQueueMs=" + StageMs(stageStart, stageEnd, 5).ToString("F5") +
                "; deferredFlushMs=" + (flushDelta * 1000.0 / Stopwatch.Frequency).ToString("F5") +
                "; generatedCells=" + StageDelta(stageStart, stageEnd, 6) + "; aggregatedCells=" + StageDelta(stageStart, stageEnd, 7) +
                "; invalidatedCells=" + StageDelta(stageStart, stageEnd, 8) +
                "; rotationHeadingStart=" + rotatingHeadingStart + "; rotationHeadingEnd=" + (Lamps.Count == 0 ? 0f : Lamps[0].AimHeading) +
                "; rotationTransitions=" + (rotationChanges - rotationChangesAtSampleStart) +
                "; movingStart=" + walkerStartCell + "; movingEnd=" + (walker == null ? "none" : walker.Position.ToString()) +
                "; movingCellTransitions=" + (walkerTransitions - walkerTransitionsAtSampleStart) +
                "; movingGoalStart=" + walkerDestinationAtSampleStart + "; movingGoalEnd=" + walkerDestination +
                "; movingPathViolations=" + (walkerPathViolations - walkerPathViolationsAtSampleStart) +
                "; pawnCrossingMoves=" + pawnMoves +
                "; movingPawns=" + movingPawns +
                "; meshPoseRebuilds=" + meshPoseRebuilds +
                "; meshPoseRebuildsPerMove=" + RatioOrUnavailable(meshPoseRebuilds, pawnMoves) +
                "; shadowInvalidationRebuilds=" + (shadowRebuildCounterSupported ? shadowRebuilds.ToString() : "unsupported") +
                "; shadowInvalidationRebuildsPerMove=" + (shadowRebuildCounterSupported ? RatioOrUnavailable(shadowRebuilds, pawnMoves) : "unsupported") +
                "; shadowInvalidations=" + (shadowInvalidationCountersSupported ? shadowInvalidations.ToString() : "unsupported") +
                "; shadowAffectedLampsPerMove=" + (shadowInvalidationCountersSupported ? RatioOrUnavailable(shadowAffectedLamps, pawnMoves) : "unsupported") +
                OpticsProfileFields());
            int minimumRotationChanges = Math.Max(1, sampleTicks / 60);
            if (workloads[workloadIndex] == Workload.TowerWalls && Lamps.Count > 0 &&
                (towerLitTicks > towerLitTicksAtSampleStart) != LampsOn(modeIndex))
                throw new InvalidOperationException("Tower light over walls reached pawns in " + (towerLitTicks - towerLitTicksAtSampleStart) + " ticks.");
            if (IsRotatingWorkload(workloads[workloadIndex]) && Lamps.Count > 0 &&
                LampsOn(modeIndex) && rotationChanges - rotationChangesAtSampleStart < minimumRotationChanges)
                throw new InvalidOperationException("Rotating fixture changed heading too few times: " + (rotationChanges - rotationChangesAtSampleStart) +
                    "; locked=" + string.Join(", ", Lamps.Select(l => l.LockedTarget == null ? "none" : l.LockedTarget.kindDef.defName + "/" + l.LockedTarget.Faction + "/" + l.LockedTarget.Position)));
            if (workloads[workloadIndex] == Workload.MovingTarget && Lamps.Count > 0 &&
                (walker == null || !walker.Spawned || walkerTransitions - walkerTransitionsAtSampleStart < 2 ||
                    walkerPathViolations != walkerPathViolationsAtSampleStart || !IsWalkerOnCorridor(walker.Position) ||
                    Lamps.Any(l => l.LockedTarget != ExpectedLock(walker))))
                throw new InvalidOperationException("Moving target did not move and remain tracked; start=" + walkerStartCell +
                    "; end=" + (walker == null ? "null" : walker.Position.ToString()) + "; transitions=" + (walkerTransitions - walkerTransitionsAtSampleStart) +
                    "; pathViolations=" + (walkerPathViolations - walkerPathViolationsAtSampleStart) + "; goal=" + walkerDestination +
                    "; " + MovingTargetState());
            if (IsCrossingWorkload(workloads[workloadIndex]) && Lamps.Count > 0 &&
                (crossingPawns.Count != Lamps.Count || pawnMoves < Math.Max(1, crossingPawns.Count * sampleTicks / 1200) ||
                    movingPawns < (sampleTicks < 1200 ? 1 : crossingPawns.Count) || crossingPawns.Any(p => !p.Spawned) ||
                    (workloads[workloadIndex] == Workload.CrossingTracking && Lamps.Where((lamp, i) => lamp.LockedTarget != ExpectedLock(crossingPawns[i])).Any())))
                throw new InvalidOperationException("Seeded pawn crossings did not move through all lamp lanes or tracking locks were lost; moves=" +
                    pawnMoves + "; pawns=" + crossingPawns.Count + "; locks=" +
                    string.Join(" | ", Lamps.Select((l, i) => l.Position + ":" + (l.LockedTarget == null ? "none" : l.LockedTarget.thingIDNumber.ToString()) +
                        "/" + (i < crossingPawns.Count ? crossingPawns[i].thingIDNumber.ToString() : "missing"))));
            if (workloads[workloadIndex] == Workload.ToggledDoor && Lamps.Count > 0 &&
                (doorToggleCycles - doorToggleCyclesAtSampleStart < 10 ||
                    // Lit lamps must light the receiver through an open door; switched-off lamps must not.
                    (doorOpenLitSamples != doorOpenSamplesAtSampleStart) != LampsOn(modeIndex) ||
                    (latestOpenGlow > 0.01f) != LampsOn(modeIndex) ||
                    doorClosedDarkSamples == doorClosedSamplesAtSampleStart || latestClosedGlow > 0.01f || !DoorReceiversHeld()))
                throw new InvalidOperationException("Door fixture failed behind-door illumination check; cycles=" +
                    (doorToggleCycles - doorToggleCyclesAtSampleStart) + "; openGlow=" + latestOpenGlow +
                    "; closedGlow=" + latestClosedGlow + "; heldReceivers=" + DoorReceiversHeld());
            if (workloads[workloadIndex] == Workload.ToggledDoor)
                Write("door-activity; cycles=" + (doorToggleCycles - doorToggleCyclesAtSampleStart) +
                    "; openLitSamples=" + (doorOpenLitSamples - doorOpenSamplesAtSampleStart) +
                    "; closedDarkSamples=" + (doorClosedDarkSamples - doorClosedSamplesAtSampleStart) +
                    "; openGlow=" + latestOpenGlow + "; closedGlow=" + latestClosedGlow +
                    "; heldReceivers=" + doorReceivers.Count);
            phase = Phase.Cleanup;
            phaseTick = Find.TickManager.TicksGame;
        }

        private static double Percentile(double[] sorted, double percentile)
        {
            int index = Math.Max(0, (int)Math.Ceiling(percentile * sorted.Length) - 1);
            return sorted[index];
        }

        private static string RatioOrUnavailable(long numerator, int denominator) => denominator <= 0
            ? "unavailable" : ((double)numerator / denominator).ToString("F5", System.Globalization.CultureInfo.InvariantCulture);

        private static long SumLampCounter(string name, out bool supported)
        {
            supported = true;
            long total = 0;
            foreach (Building_Searchlight lamp in Lamps)
            {
                // Builds before issue #9 keep the renderer's counters on the beam.
                object value = ReadLampPart(lamp, "beam", name) ?? ReadLampPart(lamp, "beamRenderer", name);
                if (value == null) { supported = false; continue; }
                total += Convert.ToInt64(value);
            }
            return total;
        }

        private static object ReadLampPart(Building_Searchlight lamp, string part, string name)
        {
            object owner = ReadMember(lamp, part);
            object value = owner == null || owner is string ? null : ReadMember(owner, name);
            return value is string ? null : value;
        }

        private static long ReadOptionalCounter(object instance, string name, out bool supported)
        {
            object value = instance == null ? null : ReadMember(instance, name);
            // Builds before issue #9 keep the shadow counters on SearchlightMap itself.
            if (value is string && ReadMember(instance, "shadowCasters") is object casters && !(casters is string))
                value = ReadMember(casters, name);
            supported = value != null && !(value is string);
            return supported ? Convert.ToInt64(value) : 0L;
        }

        private static void DriveWorkload()
        {
            Workload workload = workloads[workloadIndex];
            if (workload == Workload.TowerWalls && publishedCells.Count > 0) towerLitTicks++;
            if (IsRotatingWorkload(workload) && Lamps.Count > 0)
            {
                float current = Lamps[0].AimHeading;
                if (Mathf.Abs(Mathf.DeltaAngle(lastRotationHeading, current)) > 0.01f) rotationChanges++;
                lastRotationHeading = current;
            }
            if (workload == Workload.ToggledDoor && Doors.Count > 0 && Find.TickManager.TicksGame >= nextDoorToggle)
            {
                foreach (Building_Door door in Doors)
                {
                    if (door.Open) typeof(Building_Door).GetMethod("DoorTryClose", AnyInstance).Invoke(door, null);
                    else door.StartManualOpenBy(null);
                }
                doorToggleCycles++;
                nextDoorGlowSample = Find.TickManager.TicksGame + DoorGlowSampleDelay;
                nextDoorToggle = Find.TickManager.TicksGame + DoorToggleInterval;
            }
            if (workload == Workload.ToggledDoor && Doors.Count > 0 && Find.TickManager.TicksGame >= nextDoorGlowSample)
            {
                IntVec3 sampleCell = Lamps[0].Position + new IntVec3(30, 0, 0);
                float glow = map.glowGrid.GroundGlowAt(sampleCell, ignoreSky: true);
                if (Doors[0].Open)
                {
                    latestOpenGlow = glow;
                    if (glow > 0.01f) doorOpenLitSamples++;
                }
                else
                {
                    latestClosedGlow = glow;
                    if (glow <= 0.01f) doorClosedDarkSamples++;
                }
                nextDoorGlowSample = int.MaxValue;
            }
            if (workload == Workload.MovingTarget && Lamps.Count > 0)
            {
                if (walker == null || !walker.Spawned)
                    throw new InvalidOperationException("Moving target left the map during the benchmark; " + MovingTargetState());
                if (phase == Phase.Sample)
                    foreach (Building_Searchlight lamp in Lamps)
                        if (lamp.LockedTarget != ExpectedLock(walker))
                            throw new InvalidOperationException("Moving target tracking was interrupted during sampling; " + MovingTargetState());

                walker.pather.PatherTick();
                if (walker.Position != lastWalkerPosition)
                {
                    walkerTransitions++;
                    int moved = Math.Abs(walker.Position.x - lastWalkerPosition.x) +
                        Math.Abs(walker.Position.z - lastWalkerPosition.z);
                    if (moved != 1 || !IsWalkerOnCorridor(walker.Position)) walkerPathViolations++;
                    lastWalkerPosition = walker.Position;
                }
                if (walker.Position == walkerDestination)
                {
                    if (walker.Position.x >= origin.x + 40) walkingRight = false;
                    else if (walker.Position.x <= origin.x + 35) walkingRight = true;
                    walkerDestination = walker.Position + new IntVec3(walkingRight ? 1 : -1, 0, 0);
                    StartWalkerMove();
                }
                else if (!walker.pather.Moving)
                    StartWalkerMove();
            }
            if (IsCrossingWorkload(workload)) DrivePawnCrossings();
        }

        private static void DrivePawnCrossings()
        {
            for (int i = 0; i < crossingPawns.Count; i++)
            {
                Pawn pawn = crossingPawns[i];
                if (pawn == null || !pawn.Spawned) continue;
                bool movingPositiveZ = crossingMovingPositiveZ[i];
                int lane = LampLane(i, crossingPawns.Count);
                int crossingX = 12 + i * 2;
                IntVec3 destination = origin + new IntVec3(crossingX, 0, -24 + lane + (movingPositiveZ ? 4 : -4));
                bool arrived = pawn.Position == destination;
                if (arrived)
                {
                    movingPositiveZ = !movingPositiveZ;
                    crossingMovingPositiveZ[i] = movingPositiveZ;
                    destination = origin + new IntVec3(crossingX, 0, -24 + lane + (movingPositiveZ ? 4 : -4));
                }
                Job currentJob = pawn.jobs.curJob;
                if (arrived || currentJob == null || currentJob.def != JobDefOf.Goto || currentJob.targetA.Cell != destination)
                {
                    pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, destination), JobCondition.InterruptForced);
                }
                if (pawn.Position != crossingLastPositions[i])
                {
                    crossingMoves++;
                    crossingPawnMoveCounts[i]++;
                    crossingLastPositions[i] = pawn.Position;
                }
            }
        }

        private static bool IsWalkerOnCorridor(IntVec3 cell) =>
            cell.z == origin.z && cell.x >= origin.x + 35 && cell.x <= origin.x + 40 &&
            cell.InBounds(map) && cell.Walkable(map) && !cell.Roofed(map);

        private static void StartWalkerMove() => walker.pather.StartPath(walkerDestination, PathEndMode.OnCell);

        private static string MovingTargetState()
        {
            if (walker == null) return "target missing";
            if (!walker.Spawned)
                return "target unspawned; destroyed=" + walker.Destroyed + "; dead=" + walker.Dead +
                    "; corpse=" + walker.Corpse + "; holder=" + walker.ParentHolder;
            IntVec3 cell = walker.Position;
            return "target=" + cell + "; goal=" + walkerDestination + "; moving=" + walker.pather.Moving +
                "; dead=" + walker.Dead + "; downed=" + walker.Downed + "; hostile=" + walker.HostileTo(Faction.OfPlayer) +
                "; invisible=" + walker.IsPsychologicallyInvisible() + "; fogged=" + cell.Fogged(map) +
                "; roofed=" + cell.Roofed(map) + "; lamps=" + string.Join(" | ", Lamps.Select(lamp =>
                    lamp.Position + ":operating=" + lamp.IsOperating + ", clear=" + BeamField.Clear(map, lamp.Position, cell) +
                    ", tracking=" + (lamp.LockedTarget == walker)));
        }

        internal static void RecordMovingTargetDamage(Pawn pawn, DamageInfo damage)
        {
            if (pawn != walker) return;
            Fail(new InvalidOperationException("Moving target took unintended damage; tick=" + Find.TickManager.TicksGame +
                "; position=" + pawn.Position + "; def=" + damage.Def + "; amount=" + damage.Amount +
                "; instigator=" + damage.Instigator));
        }

        private static long[] ReadCounters()
        {
            string[] names = { "SampleGenerationCalls", "SampleGenerationTicks", "AggregateCalls", "AggregateTicks", "InvalidationCalls", "InvalidationTicks", "SampledCells", "AggregatedCells", "InvalidatedCells" };
            return lightingMap == null ? new long[names.Length] : names.Select(n => Convert.ToInt64(ReadMember(lightingMap, n) ?? 0L)).ToArray();
        }

        private static long StageDelta(long[] before, long[] after, int index) => after[index] - before[index];
        private static double StageMs(long[] before, long[] after, int index) => StageDelta(before, after, index) * 1000.0 / Stopwatch.Frequency;
        private static long ReadFlushTicks() => flushTicks == null ? 0 : Convert.ToInt64(flushTicks.Invoke(null, new object[] { map }));

        private static void ValidateCase()
        {
            if (Lamps.Count != counts[countIndex] || Lamps.Any(l => l.IsOperating != LampsOn(modeIndex)))
                throw new InvalidOperationException("Lamp fixture did not reach the requested powered state.");
            ValidateCoverFixture();
            if (workloads[workloadIndex] == Workload.MovingTarget && Lamps.Count > 0 &&
                (walker == null || !walker.Spawned || walkerTransitions < 1 || walkerPathViolations != 0 ||
                    !IsWalkerOnCorridor(walker.Position) || Lamps.Any(l => l.LockedTarget != ExpectedLock(walker))))
                throw new InvalidOperationException("Moving target fixture did not move and acquire every lamp; transitions=" +
                    walkerTransitions + "; pathViolations=" + walkerPathViolations + "; " + MovingTargetState());
            if (IsCrossingWorkload(workloads[workloadIndex]) && Lamps.Count > 0 &&
                (crossingPawns.Count != Lamps.Count || crossingPawns.Any(p => !p.Spawned) ||
                    (workloads[workloadIndex] == Workload.CrossingTracking && Lamps.Where((lamp, i) => lamp.LockedTarget != ExpectedLock(crossingPawns[i])).Any())))
                throw new InvalidOperationException("Seeded pawn crossings did not move through all lamp lanes or tracking locks were lost; moves=" +
                    crossingMoves + "; pawns=" + crossingPawns.Count + "; locks=" +
                    string.Join(" | ", Lamps.Select((l, i) => l.Position + ":" + (l.LockedTarget == null ? "none" : l.LockedTarget.thingIDNumber.ToString()) +
                        "/" + (i < crossingPawns.Count ? crossingPawns[i].thingIDNumber.ToString() : "missing"))));
            if (workloads[workloadIndex] == Workload.ToggledDoor && Lamps.Count > 0 &&
                (Doors.Count != Lamps.Count || doorToggleCycles < 1 || !DoorReceiversHeld()))
                throw new InvalidOperationException("Door fixture did not toggle frequently during warmup or hold its receiver pawns.");
        }

        private static bool DoorReceiversHeld()
        {
            if (doorReceivers.Count != Lamps.Count || doorReceiverCells.Count != doorReceivers.Count) return false;
            for (int i = 0; i < doorReceivers.Count; i++)
                if (doorReceivers[i] == null || !doorReceivers[i].Spawned || doorReceivers[i].Position != doorReceiverCells[i]) return false;
            return true;
        }

        private static void ValidateCoverFixture()
        {
            Workload workload = workloads[workloadIndex];
            if (!IsCoverWorkload(workload)) return;
            if (coverPawns.Count != configuredPawnCount || coverPawnCells.Count != coverPawns.Count)
                throw new InvalidOperationException("Cover fixture did not spawn the requested receiver count: expected " +
                    configuredPawnCount + ", found " + coverPawns.Count + ".");
            if (receiverPawns.Count != Lamps.Count || receiverPawnCells.Count != receiverPawns.Count)
                throw new InvalidOperationException("Cover fixture needs one held receiver for each lamp: receivers=" + receiverPawns.Count +
                    "; lamps=" + Lamps.Count + ".");
            for (int i = 0; i < receiverPawns.Count; i++)
            {
                Pawn pawn = receiverPawns[i];
                Building_Searchlight lamp = Lamps[i];
                IntVec3 expected = lamp.Position + new IntVec3(60, 0, 0);
                if (pawn == null || !pawn.Spawned || pawn.Position != receiverPawnCells[i] || receiverPawnCells[i] != expected ||
                    lamp.LockedTarget != ExpectedLock(pawn) || !BeamField.Clear(map, lamp.Position, pawn.Position))
                    throw new InvalidOperationException("A held receiver or its manual lock changed: lamp=" + lamp.Position +
                        "; receiver=" + (pawn == null ? "null" : pawn.Position.ToString()) + "; expected=" + expected +
                        "; locked=" + (lamp.LockedTarget == null ? "none" : lamp.LockedTarget.thingIDNumber.ToString()));
            }
            for (int i = receiverPawns.Count; i < coverPawns.Count; i++)
            {
                Pawn pawn = coverPawns[i];
                if (pawn == null || !pawn.Spawned || pawn.Position != coverPawnCells[i])
                    throw new InvalidOperationException("An off-beam pawn moved or despawned: index=" + i + "; cell=" + coverPawnCells[i]);
                if (Lamps.Any(lamp => Math.Abs(pawn.Position.z - lamp.Position.z) < 8))
                    throw new InvalidOperationException("An off-beam pawn is inside a receiver lane: " + pawn.Position);
            }

            int expectedBlockersPerLamp = workload == Workload.StaticCover ? 1 : workload == Workload.DenseCover ? 5 : 0;
            if (coverBlockers.Count != Lamps.Count * expectedBlockersPerLamp || coverBlockerCells.Count != coverBlockers.Count ||
                coverBlockerKinds.Count != coverBlockers.Count)
                throw new InvalidOperationException("Cover fixture blocker count did not match the selected arrangement: " +
                    workload + "; expected=" + (Lamps.Count * expectedBlockersPerLamp) + "; actual=" + coverBlockers.Count);
            for (int i = 0; i < coverBlockers.Count; i++)
            {
                Thing blocker = coverBlockers[i];
                if (blocker == null || !blocker.Spawned || blocker.Position != coverBlockerCells[i] || ReadCoverOpacity(blocker) <= 0f)
                    throw new InvalidOperationException("Cover blocker was not present with positive opacity: index=" + i + "; cell=" + coverBlockerCells[i]);
            }
            for (int i = 0; i < Lamps.Count; i++)
            {
                if (!BeamField.Clear(map, Lamps[i].Position, receiverPawnCells[i]))
                    throw new InvalidOperationException("Cover blocker fixture clipped the beam to its held receiver: lamp=" + Lamps[i].Position +
                        "; receiver=" + receiverPawnCells[i]);
                if (workload == Workload.StaticCover)
                {
                    int blockerIndex = i;
                    if (coverBlockerCells[blockerIndex] != Lamps[i].Position + new IntVec3(30, 0, 0) ||
                        coverBlockers[blockerIndex].def.defName != "ChunkGranite" || coverBlockerKinds[blockerIndex] != "chunk")
                        throw new InvalidOperationException("StaticCover blocker was not placed on its expected beam centerline.");
                }
                else if (workload == Workload.DenseCover)
                {
                    IntVec3 lamp = Lamps[i].Position;
                    IntVec3[] expectedCells = {
                        lamp + new IntVec3(17, 0, 0), lamp + new IntVec3(23, 0, 1), lamp + new IntVec3(28, 0, 0),
                        lamp + new IntVec3(34, 0, 0), lamp + new IntVec3(39, 0, -1)
                    };
                    string plantDef = FindCoverPlantDef().defName;
                    string[] expectedDefs = { "ChunkGranite", plantDef, "Sandbags", "ChunkGranite", plantDef };
                    string[] expectedKinds = { "chunk", "plant", "partialBuilding", "chunk", "plant" };
                    for (int j = 0; j < expectedCells.Length; j++)
                    {
                        int blockerIndex = i * expectedCells.Length + j;
                        if (coverBlockerCells[blockerIndex] != expectedCells[j] || coverBlockers[blockerIndex].def.defName != expectedDefs[j] ||
                            coverBlockerKinds[blockerIndex] != expectedKinds[j])
                            throw new InvalidOperationException("DenseCover blocker was not placed at the expected mixed-cover cell: lamp=" + lamp +
                                "; blocker=" + j + "; expected=" + expectedDefs[j] + "@" + expectedCells[j]);
                    }
                }
            }
            if (workload == Workload.NoCover && coverBlockers.Count != 0)
                throw new InvalidOperationException("NoCover fixture unexpectedly contains explicit blockers.");
        }

        private static string ReadWorldSeed()
        {
            string actual = Find.World.info.seedString;
            if (!string.Equals(actual, PerformanceSeed.Value, StringComparison.Ordinal))
                throw new InvalidOperationException("World seed mismatch; expected " + PerformanceSeed.Value + ", got " + actual);
            return actual;
        }

        private static object ReadMember(object instance, string name)
        {
            PropertyInfo p = instance.GetType().GetProperty(name, AnyInstance);
            if (p != null) return p.GetValue(instance);
            FieldInfo f = instance.GetType().GetField(name, AnyInstance);
            return f == null ? "missing" : f.GetValue(instance);
        }

        private static void SetDiagnosticCollection(bool value)
        {
            PropertyInfo p = lightingMapType.GetProperty("DiagnosticsEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.CanWrite) p.SetValue(null, value);
        }

        private static bool ReadBeamDiagnosticsEnabled()
        {
            if (lightingMapType == null) return false;
            PropertyInfo p = lightingMapType.GetProperty("DiagnosticsEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return p != null && Convert.ToBoolean(p.GetValue(null, null));
        }

        private static void InitializeOpticsProfiler()
        {
            if (!opticsProfileRequested)
            {
                Write("optics-profiler; requested=false; beamDiagnostics=" + (ReadBeamDiagnosticsEnabled() ? "enabled" : "unavailable-or-disabled") +
                    "; flushCounter=" + (measureFlush == null ? "unavailable" : "available"));
                return;
            }

            opticsProfilerType = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.OpticsProfiler", false);
            if (opticsProfilerType == null) throw new InvalidOperationException("Optics profiling was requested but this assembly has no OpticsProfiler.");
            const BindingFlags staticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            opticsEnabled = opticsProfilerType.GetProperty("Enabled", staticMembers);
            opticsCounterNames = opticsProfilerType.GetProperty("CounterNames", staticMembers);
            opticsStageNames = opticsProfilerType.GetProperty("StageNames", staticMembers);
            opticsReset = opticsProfilerType.GetMethod("Reset", staticMembers);
            opticsReadCounter = opticsProfilerType.GetMethod("ReadCounter", staticMembers);
            opticsReadStageCalls = opticsProfilerType.GetMethod("ReadStageCalls", staticMembers);
            opticsReadStageInclusiveTicks = opticsProfilerType.GetMethod("ReadStageInclusiveTicks", staticMembers);
            opticsReadStageExclusiveTicks = opticsProfilerType.GetMethod("ReadStageExclusiveTicks", staticMembers);
            if (opticsEnabled == null || opticsCounterNames == null || opticsStageNames == null || opticsReset == null ||
                opticsReadCounter == null || opticsReadStageCalls == null || opticsReadStageInclusiveTicks == null || opticsReadStageExclusiveTicks == null)
                throw new MissingMemberException(opticsProfilerType.FullName, "Profiler reflection API is incomplete.");
            if (!Convert.ToBoolean(opticsEnabled.GetValue(null, null)))
                throw new InvalidOperationException("Optics profiling was requested but OpticsProfiler.Enabled is false; verify the launch flag.");
            opticsCounters = ReadProfilerNames(opticsCounterNames);
            opticsStages = ReadProfilerNames(opticsStageNames);
            Write("optics-profiler; requested=true; enabled=true; counters=" + opticsCounters.Length + "; stages=" + opticsStages.Length +
                "; beamDiagnostics=" + (ReadBeamDiagnosticsEnabled() ? "enabled" : "unavailable-or-disabled") +
                "; flushCounter=" + (measureFlush == null ? "unavailable" : "available") +
                "; stopwatchFrequency=" + Stopwatch.Frequency);
        }

        private static string[] ReadProfilerNames(PropertyInfo property)
        {
            IEnumerable<string> names = property.GetValue(null, null) as IEnumerable<string>;
            if (names == null) throw new InvalidOperationException("OpticsProfiler name list is not an IEnumerable<string>: " + property.Name);
            return names.ToArray();
        }

        private static void ResetOpticsProfiler()
        {
            if (opticsProfileRequested) opticsReset.Invoke(null, null);
        }

        private static string OpticsProfileFields()
        {
            if (!opticsProfileRequested) return "; opticsProfile=disabled";
            var fields = new StringBuilder("; opticsProfile=enabled; stopwatchFrequency=" + Stopwatch.Frequency +
                "; shadowOccupancyIndex=" + ReadShadowOccupancyIndexAvailability());
            foreach (string name in opticsCounters)
                fields.Append("; opticsCounter_").Append(name).Append('=').Append(Convert.ToInt64(opticsReadCounter.Invoke(null, new object[] { name })));
            foreach (string name in opticsStages)
            {
                fields.Append("; opticsStage_").Append(name).Append("Calls=").Append(Convert.ToInt64(opticsReadStageCalls.Invoke(null, new object[] { name })));
                fields.Append("; opticsStage_").Append(name).Append("InclusiveTicks=").Append(Convert.ToInt64(opticsReadStageInclusiveTicks.Invoke(null, new object[] { name })));
                fields.Append("; opticsStage_").Append(name).Append("ExclusiveTicks=").Append(Convert.ToInt64(opticsReadStageExclusiveTicks.Invoke(null, new object[] { name })));
            }
            return fields.ToString();
        }

        private static string ReadShadowOccupancyIndexAvailability()
        {
            if (searchlightMap == null) return "unavailable";
            PropertyInfo property = searchlightMap.GetType().GetProperty("ShadowOccupancyIndexAvailable", AnyInstance);
            if (property == null) return "unsupported";
            return Convert.ToBoolean(property.GetValue(searchlightMap, null)) ? "enabled" : "disabled";
        }

        private static string ReceiverArrangement(Workload workload)
        {
            if (workload == Workload.NoCover) return "no-cover";
            if (workload == Workload.StaticCover) return "static-cover";
            if (workload == Workload.DenseCover) return "dense-cover";
            return "none";
        }

        private static string ReceiverModel(Workload workload) => IsCoverWorkload(workload)
            ? "one-manual-target-per-beam-own-shadow-excluded" : "none";

        private static object GetLightingDiagnostics()
        {
            Type mapType = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.SearchlightMap", true);
            object searchlightMap = map.components.FirstOrDefault(c => mapType.IsInstanceOfType(c));
            PropertyInfo p = mapType.GetProperty("Lighting", AnyInstance);
            return searchlightMap == null || p == null ? null : p.GetValue(searchlightMap);
        }

        private static object GetSearchlightMapDiagnostics()
        {
            Type mapType = typeof(Building_Searchlight).Assembly.GetType("DirectedSearchlights.SearchlightMap", true);
            return map.components.FirstOrDefault(c => mapType.IsInstanceOfType(c));
        }

        private static void CaptureGc(out long bytes, out int g0, out int g1, out int g2)
        {
            bytes = allocationCounterValidated ? Convert.ToInt64(ThreadAllocatedBytes.Invoke(null, null)) : GC.GetTotalMemory(false);
            g0 = GC.CollectionCount(0); g1 = GC.CollectionCount(1); g2 = GC.CollectionCount(2);
        }

        internal static void CaptureMeasurementStart()
        {
            workingSetBefore = ReadWorkingSet();
            CaptureGc(out gcBytesBefore, out gc0Before, out gc1Before, out gc2Before);
        }

        internal static void CaptureMeasurementEnd()
        {
            CaptureGc(out gcBytesAfter, out gc0After, out gc1After, out gc2After);
            workingSetAfter = ReadWorkingSet();
        }

        private static long? ReadWorkingSet()
        {
            try
            {
                using (Process process = Process.GetCurrentProcess())
                {
                    long value = process.WorkingSet64;
                    return value > 0 ? (long?)value : null;
                }
            }
            catch { return null; }
        }

        private static void AdvanceCase()
        {
            if (modeIndex == 0) { StartMode(1); return; }
            ClearCase();
            if (++repeatIndex < repeats) { BuildCase(); StartMode(0); return; }
            repeatIndex = 0;
            if (++countIndex < counts.Length) { BuildCase(); StartMode(0); return; }
            countIndex = 0;
            if (++workloadIndex < workloads.Length) { BuildCase(); StartMode(0); return; }
            ClearCase();
            SetAmbientIsolation(false);
            SetDiagnosticCollection(false);
            managedMemoryBefore = GC.GetTotalMemory(true);
            unloadCycle = 0;
            phase = Phase.MemoryCheck;
        }

        private static void RunMapUnloadCycle()
        {
            if (unloadCycle >= 3)
            {
                long retained = GC.GetTotalMemory(true) - managedMemoryBefore;
                long? workingSet = ReadWorkingSet();
                Write("map-unload-memory; cycles=" + unloadCycle + "; managedRetainedDelta=" + retained +
                    "; workingSet=" + (workingSet.HasValue ? workingSet.Value.ToString() : "unavailable"));
                if (retained > 256L * 1024L * 1024L)
                    throw new InvalidOperationException("Managed memory retained more than 256 MiB after three map unloads: " + retained);
                Write("PASS; elapsedTicks=" + Find.TickManager.TicksGame + "; mapId=" + map.uniqueID);
                phase = Phase.Finished;
                Application.Quit();
                return;
            }

            List<PlanetTile> neighbors = new List<PlanetTile>();
            Find.WorldGrid.GetTileNeighbors(map.Tile, neighbors);
            PlanetTile tile = neighbors.First(t => !Find.World.Impassable(t) && Find.WorldObjects.MapParentAt(t) == null);
            Map away = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(70, 1, 70), WorldObjectDefOf.Site);
            Pawn resident = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(resident, away.Center, away);
            MapParent parent = away.Parent;
            Current.Game.DeinitAndRemoveMap(away, false);
            if (parent != null && !parent.Destroyed) parent.Destroy();
            unloadCycle++;
            Write("map-unload; cycle=" + unloadCycle + "; tile=" + tile);
        }

        private static void Write(string text)
        {
            string line = DateTime.UtcNow.ToString("O") + " " + text;
            File.AppendAllText(resultPath, line + Environment.NewLine);
            Log.Message("[SearchlightLightingPerformance] " + text);
        }

        private static void Fail(Exception ex)
        {
            try { Write("FAIL; " + ex); } catch { }
            phase = Phase.Finished;
            Application.Quit();
        }
    }
}
