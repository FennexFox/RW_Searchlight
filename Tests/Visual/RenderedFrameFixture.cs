using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SearchlightVisualHarness
{
    /// <summary>
    /// Exercises precise pawn shadows and the rendered map path. Frame samples are
    /// collected only after camera/map setup, so setup work is excluded from timings.
    /// </summary>
    internal sealed class RenderedFrameFixture
    {
        private enum Phase
        {
            WaitForInitialBeam,
            WaitForUnshadowed,
            WaitForShadowed,
            WaitForFirstVisibleDraw,
            WaitForVisibleReady,
            Timing,
            FindOffscreenView,
            WaitForOffscreenAim,
            PrepareNoncurrent,
            WaitForNoncurrentAim,
            PreparePausedReentry,
            PausedHold,
            WaitForPausedAim,
            WaitForPausedFreshMesh,
            WaitForPowerOff,
            HoldPoweredOff,
            WaitForRestartFreshMesh,
            Finished
        }

        private enum TimingScene { Visible, Offscreen, Noncurrent }
        internal enum TimingSpeed { Normal, Superfast }

        private const int TimingFrames = 180;
        private const int HoldFrames = 30;
        private const int TickSettle = 35;
        private const int PhaseTimeoutFrames = 720;
        private const float IntensityTolerance = 0.001f;
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly Map map;
        private readonly Building_Searchlight lamp;
        private readonly IntVec3 origin;
        private readonly bool eagerBaseline;
        private readonly Action<string> record;
        private readonly Action<string> exit;
        private readonly BeamField beam;
        private readonly Profiler profiler;
        private readonly FieldInfo fillPercentField;
        private readonly FieldInfo bodySizeField;
        private readonly Dictionary<ThingDef, float> originalFillPercent = new Dictionary<ThingDef, float>();
        private readonly Dictionary<RaceProperties, float> originalBodySize = new Dictionary<RaceProperties, float>();
        private readonly List<double> frameIntervalsMs = new List<double>();
        private readonly TimingScene[] timingScenes =
        {
            TimingScene.Visible, TimingScene.Offscreen, TimingScene.Noncurrent,
            TimingScene.Visible, TimingScene.Offscreen, TimingScene.Noncurrent
        };
        private readonly TimingSpeed[] timingSpeeds =
        {
            TimingSpeed.Normal, TimingSpeed.Normal, TimingSpeed.Normal,
            TimingSpeed.Superfast, TimingSpeed.Superfast, TimingSpeed.Superfast
        };

        private Pawn receiver;
        private Pawn blocker;
        private Phase phase;
        private int phaseStartedFrame;
        private int readyTick;
        private int timingIndex;
        private int requestedAimRange;
        private int noncurrentAimRange;
        private float unshadowedIntensity;
        private float shadowedWithoutDraw;
        private float rangeBeforePause;
        private Snapshot phaseStartedSnapshot;
        private bool finished;

        internal RenderedFrameFixture(Map map, Building_Searchlight lamp, IntVec3 origin,
            bool eagerBaseline, Action<string> record, Action<string> exit)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            this.lamp = lamp ?? throw new ArgumentNullException(nameof(lamp));
            this.origin = origin;
            this.eagerBaseline = eagerBaseline;
            this.record = record ?? throw new ArgumentNullException(nameof(record));
            this.exit = exit ?? throw new ArgumentNullException(nameof(exit));
            beam = GetBeam(lamp);
            profiler = new Profiler(typeof(Building_Searchlight).Assembly);
            if (!profiler.Enabled)
                throw new InvalidOperationException("OpticsProfiler is disabled; launch with -ds-optics-profile.");

            fillPercentField = typeof(ThingDef).GetField("fillPercent", InstanceFields | BindingFlags.Public);
            bodySizeField = typeof(RaceProperties).GetField("baseBodySize", InstanceFields | BindingFlags.Public);
            if (fillPercentField == null || bodySizeField == null)
                throw new InvalidOperationException("Fixture could not configure a partial pawn blocker.");

            // Quicktest can remain on the initial game tick at Normal while the
            // hidden window is settling. Accelerate only fixture setup; each
            // timing window selects its measured speed explicitly.
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            map.weatherManager.TransitionTo(WeatherDefOf.Clear);
            PointOffscreenCamera();
            SpawnPawns();

            lamp.SetMode(SearchlightMode.Fixed);
            lamp.SetAimCell(East(60));
            profiler.Reset();
            phase = Phase.WaitForInitialBeam;
            phaseStartedFrame = Time.frameCount;
            record("rendered-fixture; mode=" + (eagerBaseline ? "eager-baseline" : "lazy-build") +
                "; diagnostics=OpticsProfiler");
        }

        internal void Update()
        {
            if (finished) return;
            if (phase == Phase.WaitForInitialBeam || phase == Phase.WaitForUnshadowed ||
                phase == Phase.WaitForShadowed)
                Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            bool noncurrentPhase = phase == Phase.WaitForNoncurrentAim || phase == Phase.PreparePausedReentry ||
                (phase == Phase.Timing && timingScenes[timingIndex] == TimingScene.Noncurrent);
            if (!noncurrentPhase && Find.CurrentMap != map)
                throw new InvalidOperationException("Rendered fixture expected its home map to remain current.");

            if (phase == Phase.Timing) frameIntervalsMs.Add(Time.unscaledDeltaTime * 1000d);

            switch (phase)
            {
                case Phase.WaitForInitialBeam: UpdateInitialBeam(); break;
                case Phase.WaitForUnshadowed: UpdateUnshadowed(); break;
                case Phase.WaitForShadowed: UpdateShadowed(); break;
                case Phase.WaitForFirstVisibleDraw: UpdateFirstVisibleDraw(); break;
                case Phase.WaitForVisibleReady: UpdateVisibleReady(); break;
                case Phase.Timing: UpdateTiming(); break;
                case Phase.FindOffscreenView: UpdateFindOffscreenView(); break;
                case Phase.WaitForOffscreenAim: UpdateOffscreenAim(); break;
                case Phase.PrepareNoncurrent: PrepareNoncurrent(); break;
                case Phase.WaitForNoncurrentAim: UpdateNoncurrentAim(); break;
                case Phase.PreparePausedReentry: PreparePausedReentry(); break;
                case Phase.PausedHold: UpdatePausedHold(); break;
                case Phase.WaitForPausedAim: UpdatePausedAim(); break;
                case Phase.WaitForPausedFreshMesh: UpdatePausedFreshMesh(); break;
                case Phase.WaitForPowerOff: UpdatePowerOff(); break;
                case Phase.HoldPoweredOff: UpdatePoweredOffHold(); break;
                case Phase.WaitForRestartFreshMesh: UpdateRestartFreshMesh(); break;
                case Phase.Finished: Finish(); break;
            }

            if (phase != Phase.Finished && Time.frameCount - phaseStartedFrame > PhaseTimeoutFrames)
                throw new InvalidOperationException("Rendered fixture timed out in phase " + phase + ": ticks=" +
                    Find.TickManager.TicksGame + "; speed=" + Find.TickManager.CurTimeSpeed +
                    "; currentHome=" + (Find.CurrentMap == map) + "; currentNull=" + (Find.CurrentMap == null) +
                    "; paused=" + Find.TickManager.Paused + "; readyTick=" + readyTick +
                    "; aim=" + lamp.AimRange.ToString("F2") + "; heading=" + lamp.AimHeading.ToString("F2") +
                    "; reached=" + CaptureCheck.ReachedCentre(beam) + "; requestedNoncurrent=" + noncurrentAimRange +
                    "; mapCount=" + Find.Maps.Count + ".");
        }

        private void UpdateInitialBeam()
        {
            if (!lamp.IsOperating || Math.Abs(lamp.AimRange - 60f) > 0.2f ||
                Math.Abs(Mathf.DeltaAngle(lamp.AimHeading, 90f)) > 0.2f || CaptureCheck.ReachedCentre(beam) != 60) return;
            Check(!beam.VisibleIn(Find.CameraDriver.CurrentViewRect), "initial beam is offscreen");
            readyTick = Find.TickManager.TicksGame + TickSettle;
            StartPhase(Phase.WaitForUnshadowed);
        }

        private void UpdateUnshadowed()
        {
            if (Find.TickManager.TicksGame < readyTick) return;
            unshadowedIntensity = GroundGlow(map, receiver.Position);
            record("receiver-baseline; aim=" + lamp.AimRange.ToString("F2") + "; heading=" +
                lamp.AimHeading.ToString("F2") + "; reached=" + CaptureCheck.ReachedCentre(beam) + "; receiver=" +
                receiver.Position + "; ground=" + unshadowedIntensity.ToString("F5") +
                "; rgb=" + map.glowGrid.VisualGlowAt(receiver.Position));
            Check(unshadowedIntensity > 0f, "receiver receives precise beam light without a blocker");
            // Its shadow is as long as its distance from the turret, so it covers the receiver at 48.
            blocker = SpawnPawn(East(26));
            SetFill(blocker.def, 0f);
            SetSize(blocker, 1f);
            readyTick = Find.TickManager.TicksGame + TickSettle;
            phaseStartedSnapshot = profiler.Capture();
            StartPhase(Phase.WaitForShadowed);
            record("shadow-baseline; receiver=" + receiver.Position + "; unblockedGround=" + unshadowedIntensity.ToString("F4"));
        }

        private void UpdateShadowed()
        {
            if (Find.TickManager.TicksGame < readyTick) return;
            Check(!beam.VisibleIn(Find.CameraDriver.CurrentViewRect), "partial-shadow update remains offscreen");
            shadowedWithoutDraw = GroundGlow(map, receiver.Position);
            Check(shadowedWithoutDraw > 0f, "receiver remains lit through a partial pawn shadow");
            Check(shadowedWithoutDraw < unshadowedIntensity - IntensityTolerance,
                "blocker attenuates receiver gameplay glow");

            Snapshot current = profiler.Capture();
            Check(current.DrawCalls == phaseStartedSnapshot.DrawCalls,
                "simulation updated receiver glow without issuing Draw");
            Check(current.MeshUploads == phaseStartedSnapshot.MeshUploads,
                "offscreen shadow simulation did not upload a mesh");
            if (!eagerBaseline)
                Check(current.MeshBuilds == phaseStartedSnapshot.MeshBuilds,
                    "offscreen shadow simulation deferred visual geometry construction");

            record("partial-shadow; blocker=" + blocker.Position + "; receiver=" + receiver.Position +
                "; unblocked=" + unshadowedIntensity.ToString("F4") +
                "; shadowedNoDraw=" + shadowedWithoutDraw.ToString("F4") +
                "; meshBuildDelta=" + (current.MeshBuilds - phaseStartedSnapshot.MeshBuilds) +
                "; baselineExempt=" + eagerBaseline);
            PointVisibleCamera(60);
            StartPhase(Phase.WaitForFirstVisibleDraw, current);
        }

        private void UpdateFirstVisibleDraw()
        {
            if (!beam.VisibleIn(Find.CameraDriver.CurrentViewRect)) return;
            Snapshot current = profiler.Capture();
            if (current.DrawCalls <= phaseStartedSnapshot.DrawCalls ||
                current.MeshUploads <= phaseStartedSnapshot.MeshUploads) return;

            float shadowedWithDraw = GroundGlow(map, receiver.Position);
            Check(Math.Abs(shadowedWithDraw - shadowedWithoutDraw) <= IntensityTolerance,
                "actual receiver gameplay intensity is identical before and after Draw");
            Check(CaptureCheck.ReachedCentre(beam) == 60, "visible draw uses the current beam pose");
            record("draw-intensity; withoutDraw=" + shadowedWithoutDraw.ToString("F4") +
                "; withDraw=" + shadowedWithDraw.ToString("F4") + "; delta=" +
                Math.Abs(shadowedWithDraw - shadowedWithoutDraw).ToString("F5") +
                "; drawDelta=" + (current.DrawCalls - phaseStartedSnapshot.DrawCalls) +
                "; meshBuildDelta=" + (current.MeshBuilds - phaseStartedSnapshot.MeshBuilds) +
                "; meshUploadDelta=" + (current.MeshUploads - phaseStartedSnapshot.MeshUploads));
            timingIndex = 0;
            ConfigureNextTimingCase();
        }

        private void UpdateVisibleReady()
        {
            if (!lamp.IsOperating || Math.Abs(lamp.AimRange - requestedAimRange) > 0.2f ||
                Math.Abs(Mathf.DeltaAngle(lamp.AimHeading, 90f)) > 0.2f ||
                CaptureCheck.ReachedCentre(beam) != requestedAimRange ||
                !beam.VisibleIn(Find.CameraDriver.CurrentViewRect)) return;
            Snapshot current = profiler.Capture();
            if (current.DrawCalls <= phaseStartedSnapshot.DrawCalls) return;
            StartTimingCase();
        }

        private void ConfigureNextTimingCase()
        {
            if (timingIndex >= timingScenes.Length)
            {
                phase = Phase.PreparePausedReentry;
                phaseStartedFrame = Time.frameCount;
                return;
            }

            TimingScene scene = timingScenes[timingIndex];
            TimingSpeed speed = timingSpeeds[timingIndex];
            Find.TickManager.CurTimeSpeed = ToTimeSpeed(speed);
            switch (scene)
            {
                case TimingScene.Visible:
                    Current.Game.CurrentMap = map;
                    lamp.GetComp<CompPowerTrader>().PowerOn = true;
                    requestedAimRange = 60;
                    lamp.SetAimCell(East(requestedAimRange));
                    PointVisibleCamera(requestedAimRange);
                    phase = Phase.WaitForVisibleReady;
                    phaseStartedSnapshot = profiler.Capture();
                    phaseStartedFrame = Time.frameCount;
                    break;
                case TimingScene.Offscreen:
                    Current.Game.CurrentMap = map;
                    lamp.GetComp<CompPowerTrader>().PowerOn = true;
                    requestedAimRange = timingIndex == 1 ? 44 : 46;
                    PointOffscreenCamera();
                    phase = Phase.FindOffscreenView;
                    phaseStartedFrame = Time.frameCount;
                    break;
                case TimingScene.Noncurrent:
                    phase = Phase.PrepareNoncurrent;
                    phaseStartedFrame = Time.frameCount;
                    break;
            }
        }

        private void UpdateTiming()
        {
            if (frameIntervalsMs.Count < TimingFrames) return;
            Snapshot current = profiler.Capture();
            if (frameIntervalsMs.Count != TimingFrames)
                throw new InvalidOperationException("Expected exactly " + TimingFrames +
                    " rendered-frame interval samples, got " + frameIntervalsMs.Count + ".");

            TimingScene scene = timingScenes[timingIndex];
            TimingSpeed speed = timingSpeeds[timingIndex];
            CheckTimingScene(scene, phaseStartedSnapshot, current);
            record(TimingLine(scene.ToString(), speed, frameIntervalsMs, phaseStartedSnapshot, current));
            timingIndex++;
            frameIntervalsMs.Clear();
            ConfigureNextTimingCase();
        }

        private void CheckTimingScene(TimingScene scene, Snapshot before, Snapshot after)
        {
            if (scene == TimingScene.Visible)
            {
                Check(beam.VisibleIn(Find.CameraDriver.CurrentViewRect), "visible timing scene overlaps the camera");
                Check(after.DrawCalls > before.DrawCalls, "visible timing scene issued mesh draws");
                return;
            }

            if (scene == TimingScene.Offscreen)
                Check(!beam.VisibleIn(Find.CameraDriver.CurrentViewRect), "offscreen timing scene stays outside the camera");
            Check(after.DrawCalls == before.DrawCalls, scene + " timing scene issued no mesh draws");
            Check(after.MeshUploads == before.MeshUploads, scene + " timing scene issued no mesh uploads");
            if (scene != TimingScene.Visible && !eagerBaseline)
                Check(after.MeshBuilds == before.MeshBuilds, scene + " timing deferred visual geometry construction");
            if (scene == TimingScene.Noncurrent)
            {
                Check(Find.CurrentMap == null && Find.Maps.Contains(map),
                    "noncurrent timing kept the searchlight map loaded with no current map selected");
                Check(Math.Abs(lamp.AimRange - noncurrentAimRange) < 0.2f,
                    "noncurrent searchlight kept its simulated aim");
            }
        }

        private void UpdateFindOffscreenView()
        {
            if (beam.VisibleIn(Find.CameraDriver.CurrentViewRect)) return;
            phaseStartedSnapshot = profiler.Capture();
            lamp.SetAimCell(East(requestedAimRange));
            phase = Phase.WaitForOffscreenAim;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdateOffscreenAim()
        {
            if (!lamp.IsOperating || Math.Abs(lamp.AimRange - requestedAimRange) > 0.2f ||
                CaptureCheck.ReachedCentre(beam) != requestedAimRange) return;
            Check(!beam.VisibleIn(Find.CameraDriver.CurrentViewRect), "offscreen aim update stayed outside the view");
            Snapshot current = profiler.Capture();
            Check(current.DrawCalls == phaseStartedSnapshot.DrawCalls, "offscreen aim update issued no mesh draw");
            Check(current.MeshUploads == phaseStartedSnapshot.MeshUploads, "offscreen aim update issued no mesh upload");
            if (!eagerBaseline)
                Check(current.MeshBuilds == phaseStartedSnapshot.MeshBuilds,
                    "offscreen aim update deferred visual geometry construction");
            StartTimingCase();
        }

        private void PrepareNoncurrent()
        {
            Check(Find.Maps.Contains(map), "fixture map remains registered before noncurrent timing");
            Current.Game.CurrentMap = null;
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            noncurrentAimRange = timingIndex == 2 ? 28 : 32;
            lamp.SetAimCell(East(noncurrentAimRange));
            Find.TickManager.CurTimeSpeed = ToTimeSpeed(timingSpeeds[timingIndex]);
            phaseStartedSnapshot = profiler.Capture();
            phaseStartedFrame = Time.frameCount;
            phase = Phase.WaitForNoncurrentAim;
        }

        private void UpdateNoncurrentAim()
        {
            if (Find.CurrentMap != null || !Find.Maps.Contains(map) || !lamp.IsOperating ||
                Math.Abs(lamp.AimRange - noncurrentAimRange) > 0.2f ||
                Math.Abs(Mathf.DeltaAngle(lamp.AimHeading, 90f)) > 0.2f ||
                CaptureCheck.ReachedCentre(beam) != noncurrentAimRange) return;

            Check(Find.CurrentMap == null && Find.Maps.Contains(map),
                "loaded searchlight map stayed noncurrent while its aim updated");
            Snapshot current = profiler.Capture();
            Check(current.DrawCalls == phaseStartedSnapshot.DrawCalls,
                "noncurrent searchlight update did not issue a mesh draw");
            Check(current.MeshUploads == phaseStartedSnapshot.MeshUploads,
                "noncurrent searchlight update did not upload a mesh");
            if (!eagerBaseline)
                Check(current.MeshBuilds == phaseStartedSnapshot.MeshBuilds,
                    "noncurrent searchlight update deferred visual geometry construction");
            phaseStartedSnapshot = current;
            StartTimingCase();
        }

        private void StartTimingCase()
        {
            phase = Phase.Timing;
            phaseStartedFrame = Time.frameCount;
            phaseStartedSnapshot = profiler.Capture();
            frameIntervalsMs.Clear();
        }

        private void PreparePausedReentry()
        {
            Current.Game.CurrentMap = map;
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            requestedAimRange = 34;
            PointVisibleCamera(requestedAimRange);
            lamp.SetAimCell(East(requestedAimRange));
            phaseStartedSnapshot = profiler.Capture();
            phase = Phase.WaitForPausedAim;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdatePausedAim()
        {
            if (Math.Abs(lamp.AimRange - requestedAimRange) > 0.2f ||
                CaptureCheck.ReachedCentre(beam) != requestedAimRange ||
                !beam.VisibleIn(Find.CameraDriver.CurrentViewRect)) return;
            Snapshot current = profiler.Capture();
            if (current.DrawCalls <= phaseStartedSnapshot.DrawCalls || current.MeshUploads <= phaseStartedSnapshot.MeshUploads) return;

            rangeBeforePause = lamp.AimRange;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            phaseStartedSnapshot = current;
            requestedAimRange = 40;
            lamp.SetAimCell(East(requestedAimRange));
            phase = Phase.PausedHold;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdatePausedHold()
        {
            if (Time.frameCount - phaseStartedFrame < HoldFrames) return;
            Snapshot current = profiler.Capture();
            Check(Math.Abs(lamp.AimRange - rangeBeforePause) < 0.2f,
                "aim stayed paused while the renderer remained active");
            Check(current.DrawCalls > phaseStartedSnapshot.DrawCalls,
                "visible beam kept drawing while the game was paused");
            record("paused; frames=" + (Time.frameCount - phaseStartedFrame) + "; draws=" +
                (current.DrawCalls - phaseStartedSnapshot.DrawCalls) + "; aim=" + lamp.AimRange);
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            phaseStartedSnapshot = current;
            phase = Phase.WaitForPausedFreshMesh;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdatePausedFreshMesh()
        {
            if (Math.Abs(lamp.AimRange - requestedAimRange) > 0.2f) return;
            Snapshot current = profiler.Capture();
            if (current.MeshUploads <= phaseStartedSnapshot.MeshUploads) return;
            Check(current.MeshBuilds - phaseStartedSnapshot.MeshBuilds == 1,
                "paused reentry built exactly one fresh beam mesh");
            Check(current.MeshUploads - phaseStartedSnapshot.MeshUploads == 1,
                "paused reentry uploaded exactly one fresh beam mesh");
            Check(CaptureCheck.ReachedCentre(beam) == requestedAimRange &&
                beam.VisibleIn(Find.CameraDriver.CurrentViewRect),
                "paused reentry uses visible current geometry");
            record("paused-reentry; aim=" + lamp.AimRange + "; buildDelta=" +
                (current.MeshBuilds - phaseStartedSnapshot.MeshBuilds) + "; uploadDelta=" +
                (current.MeshUploads - phaseStartedSnapshot.MeshUploads));

            lamp.GetComp<CompPowerTrader>().PowerOn = false;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            phaseStartedSnapshot = current;
            phase = Phase.WaitForPowerOff;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdatePowerOff()
        {
            if (CaptureCheck.ReachedCentre(beam) != 0 || beam.VisibleIn(Find.CameraDriver.CurrentViewRect)) return;
            Check(!lamp.IsOperating, "powered-off searchlight stopped operating");
            phaseStartedSnapshot = profiler.Capture();
            phase = Phase.HoldPoweredOff;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdatePoweredOffHold()
        {
            if (Time.frameCount - phaseStartedFrame < HoldFrames) return;
            Snapshot current = profiler.Capture();
            Check(current.DrawCalls == phaseStartedSnapshot.DrawCalls,
                "powered-off geometry did not draw stale triangles");
            Check(current.MeshUploads == phaseStartedSnapshot.MeshUploads,
                "powered-off geometry did not upload stale mesh data");
            record("off; frames=" + (Time.frameCount - phaseStartedFrame) + "; draws=0; meshUploads=0");

            requestedAimRange = 48;
            lamp.SetAimCell(East(requestedAimRange));
            PointVisibleCamera(requestedAimRange);
            phaseStartedSnapshot = current;
            lamp.GetComp<CompPowerTrader>().PowerOn = true;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            phase = Phase.WaitForRestartFreshMesh;
            phaseStartedFrame = Time.frameCount;
        }

        private void UpdateRestartFreshMesh()
        {
            if (Math.Abs(lamp.AimRange - requestedAimRange) > 0.2f ||
                CaptureCheck.ReachedCentre(beam) != requestedAimRange ||
                !beam.VisibleIn(Find.CameraDriver.CurrentViewRect)) return;
            Snapshot current = profiler.Capture();
            if (current.MeshUploads <= phaseStartedSnapshot.MeshUploads) return;
            Check(current.MeshBuilds - phaseStartedSnapshot.MeshBuilds == 1,
                "restart built exactly one fresh beam mesh");
            Check(current.MeshUploads - phaseStartedSnapshot.MeshUploads == 1,
                "restart uploaded exactly one fresh beam mesh");
            Check(CaptureCheck.ReachedCentre(beam) == requestedAimRange, "restart restored valid beam geometry");
            record("restart; aim=" + lamp.AimRange + "; reached=" + CaptureCheck.ReachedCentre(beam) +
                "; buildDelta=" + (current.MeshBuilds - phaseStartedSnapshot.MeshBuilds) +
                "; uploadDelta=" + (current.MeshUploads - phaseStartedSnapshot.MeshUploads));
            Finish();
        }

        private void PointVisibleCamera(int range)
        {
            Find.CameraDriver.SetRootPosAndSize(
                (origin + new IntVec3(Math.Max(1, range / 2), 0, 0)).ToVector3Shifted(), 18f);
        }

        private void PointOffscreenCamera()
        {
            Find.CameraDriver.SetRootPosAndSize(new IntVec3(map.Center.x, 0, map.Size.z - 8).ToVector3Shifted(), 8f);
        }

        private void SpawnPawns()
        {
            receiver = SpawnPawn(East(48));
        }

        private Pawn SpawnPawn(IntVec3 cell)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            pawn.ageTracker.AgeBiologicalTicks = 30L * GenDate.TicksPerYear;
            GenSpawn.Spawn(pawn, cell, map);
            pawn.drafter.Drafted = true;
            pawn.drafter.FireAtWill = false;
            pawn.pather.StopDead();
            Job wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.playerForced = true;
            wait.expiryInterval = 500000;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
            return pawn;
        }

        private void SetFill(ThingDef def, float value)
        {
            if (!originalFillPercent.ContainsKey(def))
                originalFillPercent.Add(def, (float)fillPercentField.GetValue(def));
            fillPercentField.SetValue(def, value);
        }

        private void SetSize(Pawn pawn, float value)
        {
            RaceProperties race = pawn.def.race;
            if (!originalBodySize.ContainsKey(race))
                originalBodySize.Add(race, (float)bodySizeField.GetValue(race));
            bodySizeField.SetValue(race, value);
        }

        private IntVec3 East(int distance) => origin + new IntVec3(distance, 0, 0);
        private static float GroundGlow(Map targetMap, IntVec3 cell) => targetMap.glowGrid.GroundGlowAt(cell, ignoreSky: true);

        private static BeamField GetBeam(Building_Searchlight building)
        {
            var field = typeof(Building_Searchlight).GetField("beam", InstanceFields);
            return (BeamField)field.GetValue(building);
        }

        private static TimeSpeed ToTimeSpeed(TimingSpeed speed) =>
            speed == TimingSpeed.Normal ? TimeSpeed.Normal : TimeSpeed.Superfast;

        internal static string TimingLine(string scene, TimingSpeed speed, List<double> frames,
            Snapshot before, Snapshot after)
        {
            double[] sorted = frames.Where(value => value > 0d && !double.IsNaN(value) && !double.IsInfinity(value))
                .OrderBy(value => value).ToArray();
            if (sorted.Length == 0) throw new InvalidOperationException("Frame interval sampler produced no positive samples.");
            double median = Percentile50(sorted);
            double p95 = Percentile(sorted, 0.95d);
            double drawMs = (after.DrawTicks - before.DrawTicks) * 1000d / Stopwatch.Frequency;
            double buildMs = (after.VisualBuildTicks - before.VisualBuildTicks) * 1000d / Stopwatch.Frequency;
            double uploadMs = (after.MeshUploadTicks - before.MeshUploadTicks) * 1000d / Stopwatch.Frequency;
            return $"frame-timing; scene={scene.ToLowerInvariant()}; speed={speed.ToString().ToLowerInvariant()}; " +
                $"frames={sorted.Length}; medianMs={median:F3}; p95Ms={p95:F3}; medianFps={1000d / median:F1}; " +
                $"draws={after.DrawCalls - before.DrawCalls}; meshBuilds={after.MeshBuilds - before.MeshBuilds}; " +
                $"meshUploads={after.MeshUploads - before.MeshUploads}; perUploadMs={(buildMs + uploadMs) / Math.Max(1, after.MeshUploads - before.MeshUploads):F3}; drawStageCalls={after.DrawStageCalls - before.DrawStageCalls}; " +
                $"drawStageMs={drawMs:F2}; " +
                $"visualBuildStageMs={buildMs:F2}; meshUploadStageMs={uploadMs:F2}; stages=" +
                // Time outside nested stages.
                string.Join(",", after.Exclusive.Select(stage => (stage.Key, Ms: (stage.Value - before.Exclusive[stage.Key]) * 1000d / Stopwatch.Frequency))
                    .Where(stage => stage.Ms >= 0.05d).OrderByDescending(stage => stage.Ms).Select(stage => $"{stage.Key}:{stage.Ms:F2}"));
        }

        private static double Percentile50(double[] sorted)
        {
            int middle = sorted.Length / 2;
            return sorted.Length % 2 == 0 ? (sorted[middle - 1] + sorted[middle]) * 0.5d : sorted[middle];
        }

        private static double Percentile(double[] sorted, double percentile)
        {
            int index = Math.Max(0, (int)Math.Ceiling(percentile * sorted.Length) - 1);
            return sorted[Math.Min(index, sorted.Length - 1)];
        }

        private void StartPhase(Phase next)
        {
            phase = next;
            phaseStartedFrame = Time.frameCount;
        }

        private void StartPhase(Phase next, Snapshot snapshot)
        {
            StartPhase(next);
            phaseStartedSnapshot = snapshot;
        }

        private void Finish()
        {
            if (finished) return;
            finished = true;
            phase = Phase.Finished;
            foreach (KeyValuePair<ThingDef, float> entry in originalFillPercent)
                fillPercentField.SetValue(entry.Key, entry.Value);
            foreach (KeyValuePair<RaceProperties, float> entry in originalBodySize)
                bodySizeField.SetValue(entry.Key, entry.Value);
            exit("PASS");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal sealed class Profiler
        {
            private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private readonly Type type;
            private readonly MethodInfo readCounter;
            private readonly MethodInfo readStageCalls;
            private readonly MethodInfo readStageInclusiveTicks;

            internal Profiler(Assembly assembly)
            {
                type = assembly.GetType("DirectedSearchlights.OpticsProfiler", false);
                if (type == null) throw new InvalidOperationException("OpticsProfiler type is missing from the loaded mod assembly.");
                readCounter = RequireMethod("ReadCounter");
                readStageCalls = RequireMethod("ReadStageCalls");
                readStageInclusiveTicks = RequireMethod("ReadStageInclusiveTicks");
            }

            internal bool Enabled => Convert.ToBoolean(type.GetProperty("Enabled", StaticFlags).GetValue(null, null));
            internal void Reset() => type.GetMethod("Reset", StaticFlags).Invoke(null, null);

            internal Snapshot Capture()
            {
                return new Snapshot
                {
                    DrawCalls = ReadCounter("DrawCalls"),
                    MeshBuilds = ReadCounter("MeshBuilds"),
                    MeshUploads = ReadCounter("MeshUploads"),
                    DrawTicks = ReadStageInclusive("Draw"),
                    VisualBuildTicks = ReadStageInclusive("VisualBuild"),
                    MeshUploadTicks = ReadStageInclusive("MeshUpload"),
                    DrawStageCalls = ReadStageCalls("Draw"),
                    Exclusive = ((string[])type.GetProperty("StageNames", StaticFlags).GetValue(null, null))
                        .ToDictionary(name => name, name => Convert.ToInt64(RequireMethod("ReadStageExclusiveTicks").Invoke(null, new object[] { name })))
                };
            }

            private long ReadCounter(string name) => Convert.ToInt64(readCounter.Invoke(null, new object[] { name }));
            private long ReadStageCalls(string name) => Convert.ToInt64(readStageCalls.Invoke(null, new object[] { name }));
            private long ReadStageInclusive(string name) => Convert.ToInt64(readStageInclusiveTicks.Invoke(null, new object[] { name }));

            private MethodInfo RequireMethod(string name)
            {
                MethodInfo method = type.GetMethod(name, StaticFlags);
                if (method == null) throw new InvalidOperationException("OpticsProfiler is missing " + name + ".");
                return method;
            }
        }

        internal struct Snapshot
        {
            internal long DrawCalls;
            internal long MeshBuilds;
            internal long MeshUploads;
            internal long DrawTicks;
            internal long VisualBuildTicks;
            internal long MeshUploadTicks;
            internal long DrawStageCalls;
            internal Dictionary<string, long> Exclusive;
        }
    }
}
