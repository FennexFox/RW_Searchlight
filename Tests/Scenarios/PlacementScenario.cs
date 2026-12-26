using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DirectedSearchlights;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace SearchlightScenarioHarness
{
    // Rotation, the operator's cell, reinstalling the turret, and lights on a gravship.
    public sealed partial class ScenarioCheck
    {
        private enum PlacementPhase { Tracking, Minified, TrackingAgain, Carried, Reinstalled, Loaded, InstalledAfterLoad }

        private const int PlacementStep = 20;
        private const string PlacementSave = "placement";
        private const float KeptSweepAngle = 70f;
        // The saved lamp faces north and aims here, so a reset on loading would show.
        private static readonly IntVec3 SavedAim = new IntVec3(9, 0, -12);
        private static PlacementPhase placementPhase;
        private static Pawn worker;
        private static MinifiedThing packed;
        private static Blueprint_Install blueprint;
        private static string SavedAimFile => Path.Combine(GenFilePaths.SaveDataFolderPath, "placement-aim.txt");

        private static void BeginPlacement()
        {
            // The mortar needs firm ground without rock, which a random map may not have here. It reaches farther west than
            // the ground that Setup clears.
            foreach (IntVec3 cell in CellRect.CenteredOn(origin, 4))
            {
                cell.GetEdifice(Find.CurrentMap)?.Destroy(DestroyMode.Vanish);
                Find.CurrentMap.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
            }
            worker = SpawnProbe(origin + new IntVec3(-2, 0, -12));
            foreach (string name in new[] { "DS_SearchlightTurret", "DS_SearchlightTower" })
                foreach (Rot4 rot in Rot4.AllRotations) CheckPlacement(ThingDef.Named(name), rot);
            Check(ThingDef.Named("DS_SearchlightTurret").Minifiable && !ThingDef.Named("DS_SearchlightTower").Minifiable,
                "only the turret can be reinstalled");
            Write("placement PASS; two buildings, four rotations, no shared operator's cell");

            turret = SpawnLamp("DS_SearchlightTurret", origin);
            turret.SetFactionDirect(Faction.OfPlayer);
            turret.SetMode(SearchlightMode.Sweep);
            turret.SetPolicy(AssignmentPolicy.Concentrate);
            turret.SetAlertMode(DetectionAlertMode.VisualAndSound);
            turret.SetAimCell(origin + new IntVec3(20, 0, 0));
            turret.SetSweepAngle(KeptSweepAngle);
            SpawnTarget(origin + new IntVec3(12, 0, 3));
            turret.SelectManualTarget(target);
            StartPlacementPhase(PlacementPhase.Tracking);
        }

        private static void TickPlacement(int age)
        {
            if (age < 90) return;
            CheckNoSearchlightErrors();
            switch (placementPhase)
            {
                case PlacementPhase.Tracking:
                    CheckTracking();
                    Check((Pawn)Read(turret, "manualTarget") == target, "the player's target is set before minifying");
                    packed = turret.Uninstall();
                    CheckPacked();
                    StartPlacementPhase(PlacementPhase.Minified);
                    break;
                case PlacementPhase.Minified:
                    // The game has ticked the minified turret since then.
                    CheckPacked();
                    Install(Rot4.East);
                    StartPlacementPhase(PlacementPhase.TrackingAgain);
                    break;
                case PlacementPhase.TrackingAgain:
                    CheckTracking();
                    // The order of the game's own job: the blueprint comes first, then the turret is minified and carried.
                    blueprint = GenConstruct.PlaceBlueprintForReinstall(turret, origin + new IntVec3(0, 0, 2), Find.CurrentMap, Rot4.North, Faction.OfPlayer);
                    packed = turret.Uninstall();
                    CheckPacked();
                    StartPlacementPhase(PlacementPhase.Carried);
                    break;
                case PlacementPhase.Carried:
                    CheckPacked();
                    FinishInstall(Rot4.North);
                    StartPlacementPhase(PlacementPhase.Reinstalled);
                    break;
                case PlacementPhase.Reinstalled:
                    // The hostile is outside the sector around the new direction.
                    Check(turret.IsOperating && turret.LockedTarget == null && Dark(target.Position),
                        "no light or lock stays on the old target; operating=" + turret.IsOperating + "; lock=" + turret.LockedTarget +
                        "; light=" + Published(target.Position) + "; glow=" + GroundGlow(target.Position) + "; aim=" + turret.AimHeading);
                    Write("reinstall PASS; minified, installed east, reinstalled north while lit and tracking");
                    target.DeSpawn(); target = null;
                    if (ModsConfig.OdysseyActive) CheckGravship();
                    else Write("gravship SKIPPED; Odyssey is not active");
                    packed = turret.Uninstall();
                    tower = SpawnLamp("DS_SearchlightTower", origin + new IntVec3(0, 0, 8));
                    tower.SetMode(SearchlightMode.Fixed);
                    tower.SetAimCell(tower.Position + SavedAim);
                    pendingSave = PlacementSave;
                    step = 99;
                    break;
                case PlacementPhase.Loaded:
                    CheckPacked();
                    float expected = Mathf.Atan2(SavedAim.x, SavedAim.z) * Mathf.Rad2Deg;
                    Check(Near(tower.SweepHeading, expected), "loading keeps the direction the player set");
                    Install(Rot4.West);
                    StartPlacementPhase(PlacementPhase.InstalledAfterLoad);
                    break;
                case PlacementPhase.InstalledAfterLoad:
                    Check(turret.Spawned, "the turret stays installed");
                    Write("placement-load PASS; aim kept, minified turret installed west after loading");
                    Finish(true);
                    break;
            }
        }

        // The lamp can turn for a few ticks between the request to save and the save.
        private static void RecordSavedAim()
        {
            Check(!Near(tower.AimHeading, tower.SweepHeading), "the saved lamp still has to turn");
            File.WriteAllText(SavedAimFile, tower.AimHeading.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void LoadedPlacement()
        {
            Map map = Find.CurrentMap;
            packed = map.listerThings.AllThings.OfType<MinifiedThing>().Single(t => t.InnerThing is Building_Searchlight);
            turret = (Building_Searchlight)packed.InnerThing;
            tower = map.listerThings.AllThings.OfType<Building_Searchlight>().Single();
            float savedAim = float.Parse(File.ReadAllText(SavedAimFile), CultureInfo.InvariantCulture);
            Check(Near(tower.AimHeading, savedAim), "loading keeps the present aim; " + tower.AimHeading + ", saved " + savedAim);
            worker = map.mapPawns.FreeColonistsSpawned.First();
            origin = tower.Position + new IntVec3(0, 0, -8);
            Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
            StartPlacementPhase(PlacementPhase.Loaded);
        }

        private static void CheckPlacement(ThingDef def, Rot4 rot)
        {
            Map map = Find.CurrentMap;
            string name = def.defName + " facing " + rot.ToStringHuman();
            IntVec3 cell = origin, behind = cell - rot.FacingCell;
            Check(CanPlace(def, cell, rot), name + " can be placed on open ground");
            Check(ThingUtility.InteractionCellWhenAt(def, cell, rot, map) == behind, name + " is operated from behind");

            // A wall blocks the building only from behind.
            foreach (IntVec3 side in GenAdj.CardinalDirections)
            {
                Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), cell + side, map);
                Check(CanPlace(def, cell, rot) == (cell + side != behind), name + " beside a wall at " + side);
                wall.Destroy(DestroyMode.Vanish);
            }

            Blueprint plan = GenConstruct.PlaceBlueprintForBuild(def, cell, map, rot, Faction.OfPlayer, null);
            Check(plan.Rotation == rot && !plan.Graphic.ShouldDrawRotated &&
                plan.Graphic.MatAt(rot).mainTexture.name.EndsWith(new[] { "_north", "_east", "_south", "_west" }[rot.AsInt]),
                name + " has the blueprint picture of its direction");
            CheckSharedCell(plan, def, name + " as a blueprint");
            plan.Destroy(DestroyMode.Vanish);

            var lamp = (Building_Searchlight)GenSpawn.Spawn(def, cell, map, rot);
            Check(lamp.Rotation == rot && lamp.OccupiedRect().Area == 1, name + " takes one cell");
            Check(!lamp.Graphic.ShouldDrawRotated && !lamp.Graphic.WestFlipped, name + " is drawn upright");
            CheckAim(lamp, rot.AsAngle, name);
            foreach (IntVec3 side in GenAdj.CardinalDirections)
                Check(CanPlace(ThingDefOf.Wall, cell + side, Rot4.North) == (cell + side != behind), name + " and a new wall at " + side);
            ThingDef mortarDef = ThingDef.Named("Turret_Mortar");
            foreach (ThingDef other in new[] { ThingDef.Named("DS_SearchlightTurret"), ThingDef.Named("DS_SearchlightTower"), mortarDef })
                CheckSharedCell(lamp, other, name);
            lamp.Destroy(DestroyMode.Vanish);

            Thing mortar = GenSpawn.Spawn(ThingMaker.MakeThing(mortarDef), cell, map, rot);
            CheckSharedCell(mortar, def, "a mortar facing " + rot.ToStringHuman());
            mortar.Destroy(DestroyMode.Vanish);
        }

        // The game refuses a building whose operator's cell is already another's, and accepts it one cell farther away.
        private static void CheckSharedCell(Thing placed, ThingDef def, string name)
        {
            Map map = Find.CurrentMap;
            var placedDef = placed.def.entityDefToBuild as ThingDef ?? placed.def;
            IntVec3 shared = ThingUtility.InteractionCellWhenAt(placedDef, placed.Position, placed.Rotation, map);
            string reason = (placed is Blueprint ? "InteractionSpotWillOverlap" : "InteractionSpotOverlaps").Translate(placed.LabelNoCount, placed);
            int tried = 0;
            foreach (Rot4 rot in Rot4.AllRotations)
            {
                IntVec3 cell = shared + shared - ThingUtility.InteractionCellWhenAt(def, shared, rot, map);
                if (GenAdj.OccupiedRect(cell, rot, def.size).Overlaps(placed.OccupiedRect())) continue;
                string pair = def.defName + " facing " + rot.ToStringHuman() + " by " + name;
                AcceptanceReport report = GenConstruct.CanPlaceBlueprintAt(def, cell, rot, map);
                Check(!report.Accepted && report.Reason == reason, pair + " cannot share the operator's cell: " + report.Reason);
                IntVec3 farther = cell + rot.FacingCell;
                Check(CanPlace(def, farther, rot), pair + " can stand one cell farther away; " + farther + " on " + farther.GetTerrain(map) + ": " +
                    GenConstruct.CanPlaceBlueprintAt(def, farther, rot, map, stuffDef: def.MadeFromStuff ? ThingDefOf.Steel : null).Reason);
                tried++;
            }
            Check(tried >= 2, def.defName + " was tried on " + tried + " sides of " + name);
        }

        private static bool CanPlace(ThingDef def, IntVec3 cell, Rot4 rot) =>
            GenConstruct.CanPlaceBlueprintAt(def, cell, rot, Find.CurrentMap, stuffDef: def.MadeFromStuff ? ThingDefOf.Steel : null).Accepted;

        private static void CheckTracking() => Check(turret.IsOperating && turret.LockedTarget == target &&
            Lit(target.Position) && Reservations(target) == 1, "the turret lights and tracks the hostile");

        private static void CheckPacked()
        {
            Check(!turret.Spawned && packed.InnerThing == turret, "the turret is minified");
            Check(turret.LockedTarget == null && Read(turret, "manualTarget") == null, "a minified turret has no target");
            Check(target == null || Reservations(target) == 0, "a minified turret reserves nothing");
            Check(PublishedLight().Count == 0 && (target == null || Dark(target.Position)), "a minified turret leaves no light");
            Check(packed.Graphic.path.EndsWith("SearchlightTurretMinified"), "the minified turret shows its head");
            CheckKeptSettings();
        }

        private static void CheckKeptSettings()
        {
            Check(turret.CurrentMode == SearchlightMode.Sweep && turret.Policy == AssignmentPolicy.Concentrate &&
                turret.AlertMode == DetectionAlertMode.VisualAndSound && Near(turret.SweepAngle, KeptSweepAngle) &&
                (float)Read(turret, "fixedRange") == 20f, "the turret keeps its settings");
        }

        private static void Install(Rot4 rot)
        {
            blueprint = GenConstruct.PlaceBlueprintForInstall(packed, origin, Find.CurrentMap, rot, Faction.OfPlayer);
            FinishInstall(rot);
        }

        private static void FinishInstall(Rot4 rot)
        {
            Check(blueprint.TryReplaceWithSolidThing(worker, out Thing made, out _) && made == turret, "the blueprint installs the same turret");
            Check(turret.Rotation == rot && packed.Destroyed, "the turret takes the rotation of the blueprint");
            CheckAim(turret, rot.AsAngle, "the reinstalled turret");
            CheckKeptSettings();
            turret.GetComp<CompPowerTrader>().PowerOn = true;
        }

        private static void CheckAim(Building_Searchlight lamp, float heading, string name)
        {
            foreach (string field in new[] { "aimHeading", "fixedHeading", "patrolHeading" })
                Check(Near((float)Read(lamp, field), heading), name + " has " + field + " " + Read(lamp, field) + ", expected " + heading);
        }

        // Moves a small ship with the calls of the game's launch and landing, without the world map and the cutscene.
        private static void CheckGravship()
        {
            Map map = Find.CurrentMap;
            IntVec3 center = origin + new IntVec3(30, 0, 0);
            foreach (IntVec3 cell in CellRect.CenteredOn(center, 4)) map.terrainGrid.SetFoundation(cell, TerrainDefOf.Substructure);
            var engine = (Building_GravEngine)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.GravEngine), center, map);
            engine.SetFactionDirect(Faction.OfPlayer);
            // The ship takes its launch direction from the console.
            Thing console = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("PilotConsole")), center + new IntVec3(-3, 0, 0), map);
            var lamp = (Building_Searchlight)GenSpawn.Spawn(ThingDef.Named("DS_SearchlightTurret"), center + new IntVec3(3, 0, 1), map, Rot4.East);
            lamp.SetMode(SearchlightMode.Fixed);
            lamp.SetAimCell(lamp.Position + new IntVec3(10, 0, 10));
            Set(lamp, "aimHeading", 45f);

            float heading = 45f;
            Rot4 facing = Rot4.East;
            // Unturned, turned once, turned twice, and turned once after a save in flight, which drops the game's own mark.
            foreach (var (turn, saved) in new[] { (0, false), (1, false), (2, false), (1, true) })
            {
                Gravship ship = GravshipUtility.GenerateGravship(engine);
                Check(ship != null && ship.Things.Contains(lamp) && !lamp.Spawned, "the ship takes the lamp");
                if (saved) lamp.PostSwapMap();
                ship.Rotation = new Rot4(turn);
                GravshipPlacementUtility.PlaceGravshipInMap(ship, center, map, out List<Thing> spawned);
                foreach (Thing thing in spawned) thing.PostSwapMap();
                Current.Game.Gravship = null;
                for (int i = 0; i < turn; i++) facing.Rotate(RotationDirection.Clockwise);
                heading = Mathf.Repeat(heading + 90f * turn, 360f);
                Check(lamp.Spawned && lamp.Rotation == facing, "the lamp turns with the ship");
                CheckAim(lamp, heading, "the lamp on a ship turned " + turn + " times");
            }
            lamp.Destroy(DestroyMode.Vanish);
            console.Destroy(DestroyMode.Vanish);
            engine.Destroy(DestroyMode.Vanish);
            Write("gravship PASS; landings turned by 0, 90 and 180 degrees, and by 90 without the mark that a save drops");
        }

        private static int Reservations(Pawn pawn) => (int)typeof(SearchlightMap)
            .GetMethod("ReservationsFor", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(Find.CurrentMap.GetComponent<SearchlightMap>(), new object[] { pawn });

        private static FieldInfo Field(string name) => typeof(Building_Searchlight).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        private static object Read(Building_Searchlight lamp, string name) => Field(name).GetValue(lamp);
        private static void Set(Building_Searchlight lamp, string name, float value) => Field(name).SetValue(lamp, value);
        private static bool Near(float heading, float expected) => Mathf.Abs(Mathf.DeltaAngle(heading, expected)) < 0.01f;

        // The game catches what a building throws while it ticks and only logs it.
        private static void CheckNoSearchlightErrors()
        {
            LogMessage error = Log.Messages.FirstOrDefault(m => m.type == LogMessageType.Error &&
                (m.text + m.StackTrace).Contains("DirectedSearchlights"));
            Check(error == null, "no error from the mod: " + error?.text);
        }

        private static void StartPlacementPhase(PlacementPhase phase)
        {
            placementPhase = phase;
            Next(PlacementStep);
        }
    }
}
