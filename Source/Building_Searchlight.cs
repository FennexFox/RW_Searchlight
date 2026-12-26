using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace DirectedSearchlights
{
    public enum SearchlightMode
    {
        Fixed,
        Sweep,
        Automatic
    }

    public partial class Building_Searchlight : Building
    {
        private const float BeamRange = 60f;
        private const float DefaultSweepHalfAngle = 45f;
        private const float MinSweepHalfAngle = 0.5f;
        private const float MaxSweepHalfAngle = 180f;
        private const float SweepDegreesPerTick = 0.4f;
        internal const int AcquireInterval = 30;
        private const float TurnDegreesPerTick = 2f;
        // Effective height above the ground plane for the head's tilt axis.
        private const float AimHeightCells = 2f;
        // Heights of the light sources above the ground, in cells. They set how long shadows are.
        internal const float TurretLampHeight = 2f;
        internal const float TowerLampHeight = 6f;

        private SearchlightMode mode = SearchlightMode.Automatic;
        private AssignmentPolicy policy = AssignmentPolicy.Spread;
        private DetectionAlertMode alertMode = SearchlightSettings.DefaultAlertMode;
        // While the light is off the map, its headings are relative to the way the building faces.
        private float fixedHeading;
        private float fixedRange = BeamRange;
        private float sweepHalfAngle = DefaultSweepHalfAngle;
        private float aimHeading;
        private float aimRange = BeamRange;
        private float patrolHeading;
        private float sweepOffset;
        private int sweepDirection = 1;
        private Pawn manualTarget;
        private Pawn lockedTarget;
        private Pawn fixedEnemy;
        private int lockSinceTick = -1;
        private BeamField beam;
        private BeamRenderer beamRenderer;
        private SearchlightMap searchlights;
        private CompPowerTrader power;
        private CompFlickable flick;
        private CompMannable crew;
        private enum PowerMode { AlwaysOn, NightOnly, EnemyOnly }
        private PowerMode powerMode;
        private bool powerSuspended;
        private int lastAcquireTick = -1;
        private int acquisitionCount;
        private static Graphic headGraphic;
        private static Graphic minifiedGraphic;

        public SearchlightMode CurrentMode => mode;
        public AssignmentPolicy Policy => policy;
        public DetectionAlertMode AlertMode => alertMode;
        public Pawn LockedTarget => lockedTarget;
        public float AimHeading => aimHeading;
        public float AimRange => aimRange;
        public float SweepAngle => SweepHalfAngle * 2f;
        public float SweepHeading => fixedHeading;
        public bool IsOperating => CanScan && !InEnemyStandby;
        /// <summary>Connected and switched on, also while the light waits on standby.</summary>
        protected bool HasPower => Spawned && power != null && power.PowerOn && (flick == null || flick.SwitchIsOn);
        private bool CanScan => HasPower && !InDaytimeStandby && (!RequiresOpenSky || !Position.Roofed(Map));
        // A fixed light that is always on or night only works without an operator, so CanScan does not ask for one.
        private bool IsOperated => !CompSearchlightOperator.Needed || crew.MannedNow;
        private bool CanTrack => CanScan && IsOperated;
        private bool InEnemyStandby => powerMode == PowerMode.EnemyOnly && (mode == SearchlightMode.Fixed ? fixedEnemy : lockedTarget) == null;
        private bool InDaytimeStandby => powerMode == PowerMode.NightOnly && Spawned && searchlights.IsDaylight;
        public int AcquisitionCount => acquisitionCount;
        public int LastAcquireTick => lastAcquireTick;
        internal int LockSinceTick => lockSinceTick;
        internal bool HasManualTarget => manualTarget != null;
        internal bool UsesFixedDetection => mode == SearchlightMode.Fixed && powerMode == PowerMode.EnemyOnly;
        internal bool HasFixedEnemy => fixedEnemy != null;
        internal DetectionAlertMode EffectiveAlertMode => mode == SearchlightMode.Fixed ? DetectionAlertMode.Off : alertMode;
        internal bool ScansForEnemies => mode != SearchlightMode.Fixed || powerMode == PowerMode.EnemyOnly;

        internal bool InvalidateShadows(IntVec3 cell) => beam?.InvalidateShadows(cell) ?? false;

        protected virtual bool DetectThroughWalls => false;
        protected virtual bool RequiresOpenSky => false;
        protected virtual float LampHeight => TurretLampHeight;
        /// <summary>How far north of its cell the head is drawn, in cells. This changes the picture, not the light.</summary>
        protected virtual float DrawnHeadOffset => 0f;

        private float SweepHalfAngle => IsFinite(sweepHalfAngle) ?
            Mathf.Clamp(sweepHalfAngle, MinSweepHalfAngle, MaxSweepHalfAngle) : DefaultSweepHalfAngle;

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            power = GetComp<CompPowerTrader>();
            flick = GetComp<CompFlickable>();
            crew = GetComp<CompMannable>();
            searchlights = map.GetComponent<SearchlightMap>();
            UpdateScheduledPower();
            if (!respawningAfterLoad) TurnAim(Rotation.AsAngle);
            if (beam == null)
            {
                beam = new BeamField(LampHeight);
                beamRenderer = new BeamRenderer(beam, DrawnHeadOffset);
            }
            searchlights.Register(this, respawningAfterLoad);
            if (!respawningAfterLoad) RefreshBeam();
        }

        public override void PostMapInit()
        {
            base.PostMapInit();
            RefreshBeam();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            searchlights?.Unregister(this);
            searchlights = null;
            manualTarget = null;
            fixedEnemy = null;
            ClearVisuals();
            DisposeBeam();
            // A gravship can land turned, and its lights turn with it. A reinstalled light points the way it faces.
            if (BeingTransportedOnGravship) TurnAim(-Rotation.AsAngle);
            else
            {
                fixedHeading = patrolHeading = aimHeading = 0f;
                aimRange = fixedRange;
                ResetSweepPhase();
            }
            base.DeSpawn(mode);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving && !IsFinite(sweepHalfAngle))
                sweepHalfAngle = DefaultSweepHalfAngle;
            Scribe_Values.Look(ref mode, "searchlightMode", SearchlightMode.Automatic);
            Scribe_Values.Look(ref powerMode, "searchlightPowerMode", PowerMode.AlwaysOn);
            Scribe_Values.Look(ref policy, "searchlightAssignmentPolicy", AssignmentPolicy.Independent);
            Scribe_Values.Look(ref alertMode, "searchlightAlertMode", DetectionAlertMode.Visual);
            Scribe_Values.Look(ref fixedHeading, "searchlightFixedHeading", float.NaN);
            Scribe_Values.Look(ref fixedRange, "searchlightFixedRange", BeamRange);
            Scribe_Values.Look(ref sweepHalfAngle, "searchlightSweepHalfAngle", DefaultSweepHalfAngle);
            Scribe_Values.Look(ref aimHeading, "searchlightAimHeading", 0f);
            Scribe_Values.Look(ref aimRange, "searchlightAimRange", BeamRange);
            Scribe_Values.Look(ref patrolHeading, "searchlightPatrolHeading", fixedHeading);
            Scribe_Values.Look(ref sweepOffset, "searchlightSweepOffset", 0f);
            Scribe_Values.Look(ref sweepDirection, "searchlightSweepDirection", 1);
            Scribe_References.Look(ref manualTarget, "searchlightManualTarget");
            Scribe_References.Look(ref lockedTarget, "searchlightLockedTarget");
            Scribe_Values.Look(ref lockSinceTick, "searchlightLockSinceTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (!Enum.IsDefined(typeof(PowerMode), powerMode)) powerMode = PowerMode.AlwaysOn;
                if (!Enum.IsDefined(typeof(SearchlightMode), mode)) mode = SearchlightMode.Automatic;
                if (!Enum.IsDefined(typeof(AssignmentPolicy), policy)) policy = AssignmentPolicy.Independent;
                if (!Enum.IsDefined(typeof(DetectionAlertMode), alertMode)) alertMode = DetectionAlertMode.Visual;
                if (float.IsNaN(fixedHeading) || float.IsInfinity(fixedHeading))
                    fixedHeading = Rotation.AsAngle;
                if (float.IsNaN(patrolHeading) || float.IsInfinity(patrolHeading))
                    patrolHeading = fixedHeading;
                if (!IsFinite(sweepHalfAngle)) sweepHalfAngle = DefaultSweepHalfAngle;
                sweepHalfAngle = Mathf.Clamp(sweepHalfAngle, MinSweepHalfAngle, MaxSweepHalfAngle);
                if (!IsFinite(sweepOffset)) sweepOffset = 0f;
                sweepOffset = Mathf.Clamp(sweepOffset, -SweepHalfAngle, SweepHalfAngle);
                fixedRange = Mathf.Clamp(fixedRange, 1f, BeamRange);
                aimRange = Mathf.Clamp(aimRange, 0f, BeamRange);
                sweepDirection = sweepDirection < 0 ? -1 : 1;
                lastAcquireTick = -1;
            }
        }

        protected override void Tick()
        {
            base.Tick();
            // The game also ticks a minified turret.
            if (!Spawned) return;
            int tick = Find.TickManager.TicksGame;
            searchlights.BeforeLightTick(tick);
            searchlights.Reconcile(this, tick);
            UpdateScheduledPower();
            if (!IsOperating)
            {
                ClearVisuals();
                return;
            }

            float desiredHeading;
            float desiredRange;
            Pawn trackedPawn = GetTrackedPawn();
            Vector2 trackingOffset = default;
            if (trackedPawn != null)
            {
                trackingOffset = GetTrackingOffset(trackedPawn);
                desiredHeading = Mathf.Atan2(trackingOffset.x, trackingOffset.y) * Mathf.Rad2Deg;
                desiredRange = Mathf.Min(BeamRange, trackingOffset.magnitude);
            }
            else if (mode != SearchlightMode.Fixed && !IsOperated) { desiredHeading = aimHeading; desiredRange = aimRange; }
            else if (mode == SearchlightMode.Sweep)
            {
                sweepOffset += SweepDegreesPerTick * sweepDirection;
                if (sweepOffset >= SweepHalfAngle) { sweepOffset = SweepHalfAngle; sweepDirection = -1; }
                else if (sweepOffset <= -SweepHalfAngle) { sweepOffset = -SweepHalfAngle; sweepDirection = 1; }
                desiredHeading = fixedHeading + sweepOffset;
                desiredRange = fixedRange;
            }
            else if (mode == SearchlightMode.Automatic)
            {
                patrolHeading = Mathf.Repeat(patrolHeading + SweepDegreesPerTick, 360f);
                desiredHeading = patrolHeading;
                desiredRange = fixedRange;
            }
            else { desiredHeading = fixedHeading; desiredRange = fixedRange; }

            aimHeading = Mathf.Repeat(Mathf.MoveTowardsAngle(aimHeading, desiredHeading, TurnDegreesPerTick), 360f);
            aimRange = TiltTowardsRange(aimRange, desiredRange);
            RefreshBeam(trackedPawn, trackingOffset);
        }

        private Pawn GetTrackedPawn()
            => mode != SearchlightMode.Fixed && lockedTarget != null && lockedTarget.Spawned && lockedTarget.Map == Map
                ? lockedTarget : null;

        private Vector2 GetTrackingOffset(Pawn pawn)
        {
            IntVec3 cell = pawn.Position - Position;
            var offset = new Vector2(cell.x, cell.z);
            var path = pawn.pather;
            if (path != null && path.Moving && path.nextCell.IsValid)
            {
                IntVec3 next = path.nextCell - Position;
                offset = Vector2.Lerp(offset, new Vector2(next.x, next.z), path.MovePercentage);
            }
            return offset;
        }

        private static float TiltTowardsRange(float current, float target)
        {
            if (current == target) return target;
            float pitch = Mathf.Atan2(current, AimHeightCells);
            float targetPitch = Mathf.Atan2(target, AimHeightCells);
            float next = Mathf.MoveTowards(pitch, targetPitch, TurnDegreesPerTick * Mathf.Deg2Rad);
            return next == targetPitch ? target : AimHeightCells * Mathf.Tan(next);
        }

        internal bool ScanDue(int tick)
        {
            return ScansForEnemies &&
                (tick + thingIDNumber) % AcquireInterval == 0 && CanTrack;
        }

        internal void RecordScan(int tick)
        {
            lastAcquireTick = tick;
            acquisitionCount++;
        }

        internal Pawn RetainedTarget()
        {
            if (mode == SearchlightMode.Fixed)
            {
                if (fixedEnemy != null && (!UsesFixedDetection || !CanTrack || !IsAwake(fixedEnemy) || !ValidTarget(fixedEnemy)))
                    fixedEnemy = null;
                return null;
            }
            if (manualTarget != null)
            {
                if (ValidTarget(manualTarget)) return CanTrack ? manualTarget : null;
                if (lockedTarget == manualTarget)
                {
                    manualTarget = null;
                    return null;
                }
                manualTarget = null;
            }
            // Only a target that the player chose is kept while it sleeps.
            return CanTrack && ValidTarget(lockedTarget) && IsAwake(lockedTarget) ? lockedTarget : null;
        }

        internal void ApplyLock(Pawn pawn, int tick)
        {
            if (pawn == null) lockSinceTick = -1;
            else if (lockedTarget != pawn || lockSinceTick < 0 || lockSinceTick > tick) lockSinceTick = tick;
            lockedTarget = pawn;
        }

        internal void RecordFixedEnemy(Pawn pawn) => fixedEnemy = pawn;

        private bool ValidTarget(Pawn pawn) => IsDetectableHostile(pawn, Map) &&
            WithinDetectionArea(pawn.Position, out _, pawn == lockedTarget || pawn == manualTarget || pawn == fixedEnemy);
        internal bool CanDetect(Pawn pawn) => ScansForEnemies && CanTrack && ValidTarget(pawn) && IsAwake(pawn);

        // The coordinator has already checked hostility and visibility state for this batch.
        internal bool TryDescribeCandidate(Pawn pawn, out TargetCandidate candidate)
        {
            candidate = default;
            if (!WithinDetectionArea(pawn.Position, out int distanceSquared)) return false;
            candidate = new TargetCandidate(pawn, distanceSquared,
                !DetectThroughWalls || BeamField.LightReaches(Map, Position, pawn.Position, LampHeight));
            return true;
        }

        private bool WithinDetectionArea(IntVec3 cell, out int distanceSquared, bool retained = false)
        {
            int dx = cell.x - Position.x;
            int dz = cell.z - Position.z;
            distanceSquared = dx * dx + dz * dz;
            if (distanceSquared > BeamRange * BeamRange) return false;
            if (!IsWithinSweepArc(cell)) return false;
            if (DetectThroughWalls)
                return !cell.Roofed(Map);
            return retained ? beam.ClearRetainedRay(Map, Position, cell, searchlights.EdificeRevision)
                : BeamField.Clear(Map, Position, cell);
        }

        internal static bool IsDetectableHostile(Pawn pawn, Map map)
        {
            return pawn != null && !pawn.Destroyed && pawn.Spawned && pawn.Map == map && !pawn.Dead &&
                !pawn.Downed && !pawn.IsPsychologicallyInvisible() && !pawn.Fogged() &&
                pawn.HostileTo(Faction.OfPlayer);
        }

        /// <summary>
        /// Whether a hostile is awake and active. One that is not is no reason to light up, but the player can choose it.
        /// A dormant pawn is still hostile for the game, and it can be dormant without a sleeping job.
        /// </summary>
        internal static bool IsAwake(Pawn pawn) =>
            pawn.Awake() && pawn.canBeDormant?.Awake != false && !pawn.IsDeactivated();

        /// <summary>
        /// Whether a hostile runs away in panic. Lights follow one only while there is no other hostile to light.
        /// Raiders who leave with loot or a captive are not in this state.
        /// </summary>
        internal static bool IsFleeing(Pawn pawn) => pawn.MentalStateDef == MentalStateDefOf.PanicFlee;

        private bool IsWithinSweepArc(IntVec3 cell)
        {
            return mode != SearchlightMode.Sweep ||
                (IsFinite(fixedHeading) &&
                    Mathf.Abs(Mathf.DeltaAngle(fixedHeading, HeadingTo(cell))) <= SweepHalfAngle);
        }

        private void ReleaseInvalidTargets()
        {
            searchlights?.Reconcile(this, Find.TickManager.TicksGame);
        }

        private float HeadingTo(IntVec3 cell)
        {
            return Mathf.Atan2(cell.x - Position.x, cell.z - Position.z) * Mathf.Rad2Deg;
        }

        private void RefreshBeam()
        {
            Pawn trackedPawn = GetTrackedPawn();
            RefreshBeam(trackedPawn, trackedPawn == null ? default : GetTrackingOffset(trackedPawn));
        }

        private void RefreshBeam(Pawn trackedPawn, Vector2 trackingOffset)
        {
            if (!IsOperating || beam == null) { ClearVisuals(); return; }
            beam.Update(Map, Position, aimHeading, aimRange, SearchlightSettings.Diameter, trackedPawn, trackingOffset);
            // Without the glow grid patch the beam is still drawn, but nothing can read its light.
            if (LightingIntegration.Available) searchlights.Lighting.Publish(this, beam);
        }

        private void ClearVisuals()
        {
            searchlights?.WithdrawField(this);
            beam?.Update(Map, Position, aimHeading, 0f, SearchlightSettings.Diameter);
        }

        internal void DrawBeam(List<DrawnPawn> pawns)
        {
            if (IsOperating) beamRenderer?.Draw(Map, pawns);
        }

        internal bool BeamVisibleIn(CellRect view)
        {
            // The beam from a raised head is drawn up to this far north of its ground.
            view.minZ -= Mathf.CeilToInt(DrawnHeadOffset);
            return IsOperating && beam != null && beam.VisibleIn(view);
        }

        internal void DisposeBeam()
        {
            DisposeRenderer();
            beam = null;
        }

        internal void DisposeRenderer()
        {
            beamRenderer?.Dispose();
            beamRenderer = null;
        }

        // The head is drawn apart from the base, so the game's picture of a minified turret would lack it.
        public override Graphic Graphic => ParentHolder is MinifiedThing
            ? minifiedGraphic ??= GraphicDatabase.Get<Graphic_Single>(
                "Things/Building/Searchlight/SearchlightTurretMinified", ShaderDatabase.Cutout)
            : base.Graphic;

        // The operator's control box stands at a corner on the operator's side. It never moves, so it is part of the map mesh.
        public override void Print(SectionLayer layer)
        {
            base.Print(layer);
            Graphic controls = GraphicDatabase.Get<Graphic_Multi>(def.graphicData.texPath + "Controls",
                ShaderDatabase.Transparent, new Vector2(2f, 2f), Color.white);
            Vector3 center = this.TrueCenter();
            // Behind a light that faces south, in front of the others and of the turret's head.
            center.y += Rotation == Rot4.South ? -0.02f : 0.06f;
            Printer_Plane.PrintPlane(layer, center, controls.drawSize, controls.MatAt(Rotation),
                flipUv: Rotation == Rot4.West && controls.WestFlipped);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            DrawHead(drawLoc);
        }

        protected virtual void DrawHead(Vector3 drawLoc)
        {
            if (headGraphic == null)
                headGraphic = GraphicDatabase.Get<Graphic_Single>(
                    "Things/Building/Searchlight/SearchlightHead", ShaderDatabase.Cutout);
            headGraphic.Draw(drawLoc + Vector3.up * 0.03f, Rot4.North, this, aimHeading);
        }

        public void SelectManualTarget(Pawn pawn)
        {
            if (pawn != null && !CanDesignate(pawn)) return;
            manualTarget = pawn;
            SetImmediateLock(CanTrack ? pawn : null);
            lastAcquireTick = -1;
            UpdateScheduledPower();
            RefreshBeam();
        }

        private bool CanDesignate(Pawn pawn) => mode != SearchlightMode.Fixed && ValidTarget(pawn);

        public void SetMode(SearchlightMode next)
        {
            mode = next;
            manualTarget = null;
            fixedEnemy = null;
            SetImmediateLock(null);
            if (next == SearchlightMode.Sweep) { sweepOffset = 0f; sweepDirection = 1; }
            lastAcquireTick = -1;
            UpdateScheduledPower();
            RefreshBeam();
        }

        public void SetPolicy(AssignmentPolicy next)
        {
            if (policy == next || !Enum.IsDefined(typeof(AssignmentPolicy), next)) return;
            policy = next;
            searchlights?.ResetRedistribution(this);
        }

        public void SetAlertMode(DetectionAlertMode next)
        {
            if (Enum.IsDefined(typeof(DetectionAlertMode), next)) alertMode = next;
        }

        private void SetImmediateLock(Pawn pawn)
        {
            if (searchlights != null) searchlights.ChangeLock(this, pawn, Find.TickManager.TicksGame);
            else ApplyLock(null, -1);
        }

        protected override void ReceiveCompSignal(string signal)
        {
            base.ReceiveCompSignal(signal);
            if (Spawned && (signal == CompPowerTrader.PowerTurnedOffSignal || signal == CompFlickable.FlickedOffSignal))
            {
                fixedEnemy = null;
                SetImmediateLock(null);
            }
        }

        public void SetAimCell(IntVec3 cell)
        {
            if (!Spawned || !cell.InBounds(Map) || cell == Position) return;
            fixedHeading = HeadingTo(cell);
            patrolHeading = fixedHeading;
            fixedRange = Mathf.Clamp(Mathf.Sqrt(cell.DistanceToSquared(Position)), 1f, BeamRange);
            ResetSweepPhase();
            ReleaseInvalidTargets();
        }

        public void SetSweepAngle(float fullAngle)
        {
            if (!IsFinite(fullAngle)) return;
            sweepHalfAngle = Mathf.Clamp(fullAngle * 0.5f, MinSweepHalfAngle, MaxSweepHalfAngle);
            if (!IsFinite(sweepOffset)) sweepOffset = 0f;
            sweepOffset = Mathf.Clamp(sweepOffset, -SweepHalfAngle, SweepHalfAngle);
            if (sweepOffset >= SweepHalfAngle) sweepDirection = -1;
            else if (sweepOffset <= -SweepHalfAngle) sweepDirection = 1;
            ReleaseInvalidTargets();
        }

        public void SetSweepHeading(float heading)
        {
            if (!IsFinite(heading)) return;
            fixedHeading = Mathf.Repeat(heading, 360f);
            patrolHeading = fixedHeading;
            ResetSweepPhase();
            ReleaseInvalidTargets();
        }

        private void TurnAim(float degrees)
        {
            fixedHeading = Mathf.Repeat(fixedHeading + degrees, 360f);
            patrolHeading = Mathf.Repeat(patrolHeading + degrees, 360f);
            aimHeading = Mathf.Repeat(aimHeading + degrees, 360f);
        }

        private void ResetSweepPhase()
        {
            sweepOffset = 0f;
            sweepDirection = 1;
        }

        private void UpdateScheduledPower()
        {
            if (power == null) return;
            if (InDaytimeStandby || InEnemyStandby)
            {
                power.PowerOutput = 0f;
                powerSuspended = true;
            }
            else if (powerSuspended)
            {
                power.SetUpPowerVars();
                powerSuspended = false;
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            string powerModeKey = "DS_" + powerMode;
            yield return new Command_Action
            {
                defaultLabel = "DS_PowerMode".Translate(powerModeKey.Translate()),
                defaultDesc = "DS_PowerModeDesc".Translate() + "\n\n" + (powerModeKey + "Desc").Translate(),
                icon = TexCommand.DesirePower,
                action = () =>
                {
                    powerMode = powerMode switch
                    {
                        PowerMode.AlwaysOn => PowerMode.NightOnly,
                        PowerMode.NightOnly => PowerMode.EnemyOnly,
                        _ => PowerMode.AlwaysOn
                    };
                    ReleaseInvalidTargets();
                    UpdateScheduledPower();
                    RefreshBeam();
                }
            };
            foreach (Gizmo gizmo in CoordinationGizmos()) yield return gizmo;
            if (mode == SearchlightMode.Sweep) yield return CreateSweepArcCommand();
            foreach (SearchlightMode choice in Enum.GetValues(typeof(SearchlightMode)))
            {
                SearchlightMode selected = choice;
                yield return new Command_Action
                {
                    defaultLabel = ("DS_Mode" + selected).Translate() + (mode == selected ? " ✓" : ""),
                    icon = selected == SearchlightMode.Fixed ? SearchlightIcons.Fixed :
                        selected == SearchlightMode.Sweep ? SearchlightIcons.Sweep : SearchlightIcons.Automatic,
                    action = () => SetMode(selected)
                };
            }
            if (mode != SearchlightMode.Fixed)
                yield return new Command_Target
            {
                defaultLabel = "DS_SelectTarget".Translate(),
                icon = SearchlightIcons.SelectTarget,
                targetingParams = new TargetingParameters
                {
                    canTargetPawns = true,
                    canTargetBuildings = false,
                    canTargetAnimals = true,
                    canTargetLocations = false,
                    validator = target => target.Thing is Pawn pawn && CanDesignate(pawn)
                },
                action = target => SelectManualTarget(target.Thing as Pawn)
            };
            if (manualTarget != null)
                yield return new Command_Action
                {
                    defaultLabel = "DS_ClearTarget".Translate(),
                    icon = SearchlightIcons.ClearTarget,
                    action = () => SelectManualTarget(null)
                };
            yield return new Command_Target
            {
                defaultLabel = "DS_SetDirection".Translate(),
                icon = SearchlightIcons.SetDirection,
                targetingParams = TargetingParameters.ForCell(),
                action = target =>
                {
                    SetAimCell(target.Cell);
                }
            };
        }
    }

    internal readonly struct TargetCandidate
    {
        public readonly Pawn Pawn;
        public readonly int DistanceSquared;
        public readonly bool Direct;

        public TargetCandidate(Pawn pawn, int distanceSquared, bool direct)
        {
            Pawn = pawn;
            DistanceSquared = distanceSquared;
            Direct = direct;
        }

        /// <summary>The policy sets the ranks. The lower one goes first.</summary>
        public bool Precedes(TargetCandidate other, int rank, int otherRank)
        {
            if (Direct != other.Direct) return Direct;
            if (rank != otherRank) return rank < otherRank;
            if (DistanceSquared != other.DistanceSquared) return DistanceSquared < other.DistanceSquared;
            return Pawn.thingIDNumber < other.Pawn.thingIDNumber;
        }
    }

    public class Building_SearchlightTower : Building_Searchlight
    {
        protected override bool DetectThroughWalls => true;
        protected override bool RequiresOpenSky => true;
        protected override float LampHeight => TowerLampHeight;
        protected override float DrawnHeadOffset => HeadOffset;

        private const string Textures = "Things/Building/Searchlight/SearchlightTower";
        // The middle of the lamp in the picture. The picture is lower than the lamp's height for light and shadow.
        private const float HeadOffset = 2.2f;
        private static Material upperMaterial, headMaterial, lensMaterial, baseLightsMaterial;

        // The map mesh holds the whole tower below pawns. The part above its cell and the head are drawn again above
        // pawns, because whoever stands there is behind the tower.
        protected override void DrawHead(Vector3 drawLoc)
        {
            if (upperMaterial == null)
            {
                upperMaterial = MaterialPool.MatFrom(Textures + "Upper", ShaderDatabase.Cutout);
                headMaterial = MaterialPool.MatFrom(Textures + "Head", ShaderDatabase.Cutout);
                lensMaterial = MaterialPool.MatFrom(Textures + "Lens", ShaderDatabase.TransparentPostLight);
                baseLightsMaterial = MaterialPool.MatFrom(Textures + "BaseLights", ShaderDatabase.TransparentPostLight);
            }
            // The base is what the player clicks, and it is far below the lit lamp. Its lights show it in the dark.
            // Above the base, below the control box and pawns.
            if (HasPower)
                Graphics.DrawMesh(MeshPool.GridPlane(def.graphicData.drawSize),
                    drawLoc + def.graphicData.drawOffset + Vector3.up * 0.04f, Quaternion.identity, baseLightsMaterial, 0);

            // Of two towers in a column, the southern one is in front.
            float altitude = AltitudeLayer.MoteOverhead.AltitudeFor(Spawned ? 2f * (1f - drawLoc.z / Map.Size.z) : 0f);
            Vector3 body = drawLoc + def.graphicData.drawOffset;
            body.y = altitude;
            Graphics.DrawMesh(MeshPool.GridPlane(def.graphicData.drawSize), body, Quaternion.identity, upperMaterial, 0);

            // The beam runs from the raised head to the aim point on the ground, so the head turns to its direction on screen.
            float heading = AimHeading * Mathf.Deg2Rad;
            float angle = Mathf.Atan2(Mathf.Sin(heading) * AimRange, Mathf.Cos(heading) * AimRange - HeadOffset) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.AngleAxis(angle, Vector3.up);
            var head = new Vector3(drawLoc.x, altitude + Altitudes.AltInc, drawLoc.z + HeadOffset);
            Graphics.DrawMesh(MeshPool.plane10, head, rotation, headMaterial, 0);
            if (!IsOperating) return;
            head.y += Altitudes.AltInc;
            Graphics.DrawMesh(MeshPool.plane10, head, rotation, lensMaterial, 0);
        }
    }
}
