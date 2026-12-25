using System;
using System.Collections.Generic;
using System.Linq;
using DirectedSearchlights;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Profiler = SearchlightVisualHarness.RenderedFrameFixture.Profiler;
using Snapshot = SearchlightVisualHarness.RenderedFrameFixture.Snapshot;
using TimingSpeed = SearchlightVisualHarness.RenderedFrameFixture.TimingSpeed;

namespace SearchlightVisualHarness
{
    /// <summary>
    /// Times beams that turn all the time, so every drawn frame builds and uploads new meshes.
    /// Four turrets sweep over scattered cover, then four towers sweep over the same cover and walls.
    /// Last, twelve pawns walk back and forth through the beams of four turrets that hold still.
    /// The scenes run three times, because the first round also times code the game has not finished compiling.
    /// It checks nothing about light, so it also runs on earlier builds for comparison.
    /// </summary>
    internal sealed class RotatingFrameFixture
    {
        private const int TimingFrames = 300;
        private const int Lamps = 4;
        private const int Rounds = 3;

        private readonly Map map;
        private readonly IntVec3 origin;
        private readonly Action<string> record;
        private readonly Action<string> exit;
        private readonly Profiler profiler = new Profiler(typeof(Building_Searchlight).Assembly);
        private readonly List<Building_Searchlight> lamps = new List<Building_Searchlight>();
        private readonly List<double> frames = new List<double>();
        private int scene = -1, round = 1;
        private int readyTick;
        private bool timing;
        private TimingSpeed speed;
        private Snapshot before;
        private readonly List<Pawn> walkers = new List<Pawn>();

        internal RotatingFrameFixture(Map map, Building_Searchlight lamp, IntVec3 origin, Action<string> record, Action<string> exit)
        {
            this.map = map;
            this.origin = origin;
            this.record = record;
            this.exit = exit;
            if (!profiler.Enabled) throw new InvalidOperationException("OpticsProfiler is disabled; launch with -ds-optics-profile.");
            lamp.Destroy();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray()) pawn.DeSpawn();
            foreach (IntVec3 cell in new CellRect(origin.x - 8, origin.z - 40, 77, 81).ClipInsideMap(map))
            {
                map.roofGrid.SetRoof(cell, null);
                foreach (Thing thing in cell.GetThingList(map).ToArray())
                    if (thing is Plant || thing.def.category == ThingCategory.Item || thing.def.category == ThingCategory.Building)
                        thing.Destroy();
            }

            SpawnCover();
            Find.CameraDriver.SetRootPosAndSize(East(30, 0).ToVector3Shifted(), 32f);
            NextScene();
        }

        internal void Update()
        {
            foreach (Pawn walker in walkers)
                if (walker.CurJobDef != JobDefOf.Goto)
                    walker.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, new IntVec3(walker.Position.x, 0, origin.z + (walker.Position.z > origin.z ? -14 : 14))),
                        JobCondition.InterruptForced);
            if (!timing)
            {
                if (Find.TickManager.TicksGame < readyTick) return;
                if (lamps.Any(lamp => !lamp.IsOperating || lamp.AimRange != 60f)) return;
                frames.Clear();
                before = profiler.Capture();
                timing = true;
                return;
            }

            frames.Add(Time.unscaledDeltaTime * 1000d);
            if (frames.Count < TimingFrames) return;
            Snapshot after = profiler.Capture();
            string name = scene == 0 ? "rotating-turrets-cover" : scene == 1 ? "rotating-towers-walls" : "walking-pawns";
            // Earlier builds move the walkers' shadows only from cell to cell.
            if (scene < 2 && after.MeshBuilds - before.MeshBuilds < TimingFrames / 2)
                throw new InvalidOperationException($"{name} built only {after.MeshBuilds - before.MeshBuilds} meshes.");
            record($"round={round}; " + RenderedFrameFixture.TimingLine(name, speed, frames, before, after));
            timing = false;
            if (speed == TimingSpeed.Normal) SetSpeed(TimingSpeed.Superfast);
            else NextScene();
        }

        private void NextScene()
        {
            scene++;
            if (scene == 3)
            {
                if (round == Rounds) { exit("PASS"); return; }
                round++;
                scene = 0;
                walkers.Clear();
                ClearGround();
                SpawnCover();
            }
            foreach (Building_Searchlight lamp in lamps) lamp.Destroy();
            lamps.Clear();
            if (scene == 1) SpawnWalls();
            if (scene == 2) SpawnWalkers();
            ThingDef def = DefDatabase<ThingDef>.GetNamed(scene != 1 ? "DS_SearchlightTurret" : "DS_SearchlightTower");
            for (int i = 0; i < Lamps; i++)
            {
                var lamp = (Building_Searchlight)GenSpawn.Spawn(def, East(0, -9 + 6 * i), map);
                lamp.GetComp<CompPowerTrader>().PowerOn = true;
                lamp.SetMode(scene == 2 ? SearchlightMode.Fixed : SearchlightMode.Sweep);
                lamp.SetAimCell(lamp.Position + new IntVec3(60, 0, 0));
                if (scene != 2) lamp.SetSweepAngle(40f);
                lamps.Add(lamp);
            }
            SetSpeed(TimingSpeed.Normal);
        }

        // A perimeter wall, two roofed rooms behind it and a second wall.
        private void SpawnWalls()
        {
            for (int z = -24; z <= 24; z++)
            {
                Wall(6, z);
                if (Math.Abs(z) > 3) Wall(44, z);
            }
            foreach (int bottom in new[] { -12, 4 })
            for (int x = 20; x <= 30; x++)
            for (int z = bottom; z <= bottom + 8; z++)
            {
                if (x == 20 || x == 30 || z == bottom || z == bottom + 8) Wall(x, z);
                map.roofGrid.SetRoof(East(x, z), RoofDefOf.RoofConstructed);
            }
        }

        private void ClearGround()
        {
            foreach (IntVec3 cell in new CellRect(origin.x - 8, origin.z - 40, 77, 81).ClipInsideMap(map))
            {
                map.roofGrid.SetRoof(cell, null);
                foreach (Thing thing in cell.GetThingList(map).ToArray())
                    if (thing is Pawn || thing.def.category == ThingCategory.Item || thing.def.category == ThingCategory.Building)
                        thing.Destroy();
            }
        }

        // Scattered pawns, chunks and sandbags.
        private void SpawnCover()
        {
            var random = new System.Random(1911);
            for (int i = 0; i < 80; i++)
            {
                IntVec3 cell = East(random.Next(8, 58), random.Next(-24, 25));
                if (cell.GetThingList(map).Count > 0) continue;
                if (i < 12) SpawnPawn(cell);
                else if (i < 36) GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ChunkGranite")), cell, map);
                else GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Sandbags, ThingDefOf.Cloth), cell, map);
            }
        }

        private void SpawnWalkers()
        {
            ClearGround();
            for (int i = 0; i < 12; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
                GenSpawn.Spawn(pawn, East(8 + 4 * i, i % 2 == 0 ? -14 : 14), map);
                walkers.Add(pawn);
            }
        }

        private void Wall(int x, int z)
        {
            foreach (Thing thing in East(x, z).GetThingList(map).ToArray()) thing.Destroy();
            GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), East(x, z), map);
        }

        private void SpawnPawn(IntVec3 cell)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(pawn, cell, map);
            Find.TickManager.DeRegisterAllTickabilityFor(pawn);
        }

        private void SetSpeed(TimingSpeed next)
        {
            speed = next;
            Find.TickManager.CurTimeSpeed = next == TimingSpeed.Normal ? TimeSpeed.Normal : TimeSpeed.Superfast;
            readyTick = Find.TickManager.TicksGame + 90;
        }

        private IntVec3 East(int x, int z) => origin + new IntVec3(x, 0, z);
    }
}
