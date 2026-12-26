# Directed Searchlights

Directed Searchlights adds powered, directional searchlights for RimWorld 1.7.
Turrets and towers can track hostile pawns up to 60 cells away. At the
default beam diameter, a target 60 cells away is illuminated by a beam about
3.8 degrees wide (four cells across at the target).

The mod includes English and Korean in-game text.

## Installation and controls

To play from this repository, [build and link the mod](#build). It requires
[Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).
Enable Harmony and **Directed Searchlights** in RimWorld's Mods menu, with
Harmony first, and restart the game. The mod includes a built assembly. After
researching Advanced Lights, build either light from the Security category and
connect it to power:

| Building | Power | Cost |
|---|---:|---|
| Searchlight turret | 150 W | 50 steel, 1 industrial component |
| Searchlight tower | 250 W | 100 steel, 2 industrial components |

The tower's power and cost are provisional. Balancing is not finished.

Both buildings can be rotated when you place them. The preview and the blueprint
show the lamp turned that way, and a new light starts aimed in that direction. It
can still aim anywhere.

The cell behind the light, opposite to the way it faces, is its operator's place.
A control box beside the light shows that side, also in the preview and the
blueprint. The game marks the cell in the preview, as it does for a mortar. It
refuses a place where a building blocks that cell or where another building already
uses it as its own operator's cell. It also refuses later buildings that would block
it. A wall may stand on the other three sides.

The turret can be uninstalled and reinstalled. It then points the way it now faces
and keeps its other settings, such as mode, range, target sharing, alerts and sweep
angle. A target chosen by hand is cleared. The tower cannot be moved. On a
gravship that lands turned, both lights turn their aim with the ship.

The turret operates under a roof. The tower stops operating if its cell becomes
roofed. Click **Power Mode** on either building to cycle through three settings.

1. **Always on** (default) runs the selected beam mode while powered and switched on.
2. **Night only** suspends the beam, detection and power draw from 06:00 until
   18:00 local time. With Atmosphere Overhaul active it follows local sunrise and sunset.
3. **Activate on detection** scans day and night with the beam off and zero
   power draw until it detects an eligible enemy. Fixed lights illuminate their
   designated area. Sweep and Automatic lights track the target.

Each light saves its power mode.

| Mode | Behavior |
|---|---|
| Fixed | Holds the direction and range set by the selected aim cell. |
| Sweep | Sweeps within a configurable sector (90 degrees by default, adjustable from 1 to 360 degrees). Targets must remain inside that sector. If it loses its target, it resumes its sweep. |
| Automatic | Patrols through 360 degrees and tracks valid hostile pawns. |

### Operating a light by hand

Until Gun Turrets is researched, a light needs an operator to look for enemies.
Select a colonist, right-click the light and choose the order to man it, as for a
mortar. The colonist walks to the cell behind the light and stays until you give
another order, also when hungry or tired. The operator stands on the ground and
controls the lamp by cable, also for the tower. Anyone who can man a mortar can
do it, and so can colonists incapable of violence. Skills have no effect.

| | Without an operator | With an operator, or after Gun Turrets |
|---|---|---|
| Fixed, Always on or Night only | Works | Works |
| Sweep and Automatic | Stays lit on its last aim. No turning, detection, tracking or alerts | Works |
| Activate on detection, in every mode | Stays dark | Works |

An operated light picks its targets, and you can still choose one. When the
operator leaves, the light releases its target. A target chosen by hand is
remembered for the next operator, as it is through a power loss. The inspect pane
says when a light needs an operator.

The research also changes lights that are already built. The order disappears, and
whoever is operating a light goes back to other work. If the difficulty disables
turrets, the research is not available and the lights keep working by hand.

Select a building and designate an aim cell to set its direction and patrol
range. In Sweep and Automatic modes, **Select target** gives a valid hostile
pawn priority. The turret can acquire hostiles it can see. The tower can also
detect unroofed hostiles behind cover and prefers visible targets under all
three sharing policies. Walls and closed doors
stop the turret's beam. The tower's lamp is higher, so its light passes over
them and leaves a dark strip behind. For the tower, a target past that strip
counts as visible. When tracking a moving target, the head can pan and tilt by
up to 2 degrees per tick on each axis. Tilt projects onto the ground from an
effective pivot height of two cells, so a small tilt moves the beam farther
at long range. With the head already facing the target, moving the aim from
15 to 60 cells takes 3 ticks. Turning sideways through 90 degrees takes 45.

In Sweep mode, choose **Adjust sweep sector** to open the map preview.

1. Move the mouse to aim the center of the sector.
2. Middle-click to adjust the full sweep angle. Move toward the light to narrow
   the sector or away to widen it. Middle-click again to lock the angle.
3. Hold Ctrl to preview which cells the beam can reach within the sector, up
   to 60 cells away. Left-click to apply, or right-click or press Escape to cancel.

Each light saves its own sector and shows the outline when selected. Editing
the sector preserves the patrol range set with **Set direction**.

### Sharing targets and reporting hostiles

In Sweep and Automatic modes, the **Target sharing** setting controls how a
light chooses among eligible hostiles on its map.

| Policy | When the light needs a target |
|---|---|
| Spread | Prefer the least-reserved target it can see. A light sharing a lock can move to a free, visible target after holding its lock for at least 120 ticks and finding the same alternative on two consecutive scans. |
| Independent | Prefer the nearest target it can see, whatever other lights do, and keep a valid lock. |
| Concentrate | Prefer the most-reserved target it can see, then the nearest. A light also moves from a valid lock to a visible target that more lights have reserved, after the same 120 ticks and two scans. Groups of equal size stay as they are, and any number of lights can gather. |

New lights start in Spread. A manual target takes priority in all three
policies. Several lights can be assigned to the same pawn by hand.

Lights pass over hostiles that are asleep or dormant, such as a dormant mechanoid
cluster. Those do not trigger **Activate on detection** or an alert either. A light
releases a target that falls asleep and can take it again when it wakes. A target
chosen by hand stays, also while it sleeps, and raises an alert when it wakes.

Hostiles fleeing in panic come last. A light follows one only while it can detect
no other hostile, and leaves it as soon as it finds one, under all three policies.
A target chosen by hand stays here too.

With Concentrate, lights that stand apart reach the target from several
directions, so it can stay lit when something blocks one beam. For the game's
light, overlapping beams do not add up.

**Detection alerts** offers Off, Visual, or Visual + sound. Visual is the
default. You can change the default for newly built lights in Mod Settings.
Detections on the same map within 60 ticks share a message. Click it to visit
the original detection cell. For three seconds at normal speed, a dark triangle with a
red border and a red exclamation mark appears over the head of each hostile that
a light can still detect, including unroofed targets a tower detects behind a
wall. It keeps its brightness at night and a readable size when you zoom
out. The light still has to reach a pawn to illuminate it.

A repeat alert requires a fresh acquisition, at least 2,500 ticks since the
previous notification, and a period of 120 consecutive ticks outside every
operating detector's coverage. Switching targets while an enemy remains
detectable does not rearm the alert. Lights with alerts turned off still
contribute to detection coverage.

Combat Extended is optional.

## Beam and illumination

The mod setting controls the beam diameter at the aim distance, from 2 to 6
cells. For aim distance `d` and diameter `w`, the full beam angle is
`min(24 degrees, 2 * atan(w / (2 * d)))`. An obstruction does not change the
zoom: it remains based on the aim distance. With the default four-cell
diameter, a turret's beam is about two cells wide where it is blocked halfway along a
60-cell aim.

The light is a cone from the lamp down to the aim point, so it passes above the
ground close to the lamp. Past the aim point it thins out, and it ends at twice
the aim distance at the latest. At the default diameter, this ground is lit
along the middle of the beam, in cells from the lamp:

| Aim distance | Turret | Tower |
|---|---|---|
| 10 | 5 to 20 | 7 to 17 |
| 30 | 15 to 60 | 22 to 46 |
| 60 | 30 to 120 | 45 to 90 |

The tower is drawn about three cells tall on its one cell. Click its base to
select it. Two small amber lights on the base show where it is in the dark. They are
on while the tower has power, also on standby, and light nothing around them. The visible beam starts at the raised lamp and passes over pawns and
walls on its way down. The picture is lower than the lamp's height of 6 cells,
which sets the light and shadows.

A pawn in front of the lit ground can still reach up into the cone. It gets
light by the share of its height that is inside: a little when only the head
is lit, all of it where the lit ground begins. With an aim of 30 cells, this
starts for a human about 8 cells from a turret and 19 from a tower. The part of
the pawn's picture inside the cone is drawn lit, from the head down, while the
ground around it stays dark. A pawn lying down is lit evenly.

The beam gives gameplay light to every spawned pawn it reaches, including
animals and friendlies. The drawn beam lights the ground in its own color.
In vanilla only the occupied pawn cell receives gameplay light. With Combat
Extended, each reached pawn also samples the surrounding eight cells used by
CE at that pawn's height, clipped to the cone, walls and cover. Contributions move with the
pawns. Overlapping searchlights use the strongest contribution. All other
ground stays dark for the game's light checks, even at the end of the beam.

If the mod cannot change the game's lighting on an installation, it logs an
error and Mod Settings shows a message. Beams are then still drawn, but they
light nothing. A save made that way gets its light back on an installation
where the mod works.

Cover casts a directional shadow on both the
visible beam and the ground light used by the game. A stone chunk blocks 50%
of the light behind it. Pawns with a positive cover value use it. Other pawns
block 35% per unit of current body size, up to 90%. The cell occupied by the
first pawn still gets the incoming light. Two ordinary adults in successive
cells leave about 42% of the original searchlight contribution behind them.
In a shared cell the strongest cover counts, for as far as its shadow reaches.

The shadow's length depends on height. The turret's lamp counts as 2 cells
high and the tower's as 6. Behind an object, the shadow ends at
`distance from the lamp to the object's far side * lamp height / (lamp height - object height)`.
An object as tall as the lamp, or taller, shades to the end of the beam.
Drawn shadows have soft edges that widen with distance, and a walking pawn's
shadow moves smoothly with it. The game's light is still counted by cell.

| Object | Height in cells |
|---|---|
| Wall, closed door | 2 |
| Partial cover | Its cover value, such as 0.5 for a stone chunk |
| Pawn | Square root of its body size: hare 0.45, human 1, elephant 2 |
| Pawn lying down, asleep or downed | 0.3 of its standing height |

Pawns that Combat Extended (CE) suppresses lie down, so they count as lying.
CE also treats pawns as crouching while they are drafted and standing still,
shoot, reload or give first aid, although they are drawn standing. With CE, **Lower crouching pawns** in Mod
Settings gives them CE's crouching height, about 0.6 for a human in the open and
higher beside cover. It is off by default.

A human 10 cells from the lamp shades the next 10 cells for a turret and 2 for
a tower. The strip behind a wall is 2 cells long when the tower stands 4 cells
from it, and 10 cells long at 20.

Light that has passed over a wall does not reach roofed cells, and a roof there
shades the ground behind it like a wall. Natural rock and
the edge of the map stop the tower's light completely.

CE combines this light with the shooter's night-vision
capability. The checks with CE passed on its version 17.8.0.0 for RimWorld 1.7.

### Walking speed

In the dark, the game slows people down to 80% of their speed. Searchlights do
not take this away from hostiles, so a lit hostile walks as fast as in the dark.
Daylight and other lamps count as usual. Colonists and other pawns that are not
hostile still walk faster in the light.

### Suppression with Combat Extended

With CE, gunfire suppresses a hostile more easily while a searchlight makes it
stand out from the dark. The light alone suppresses nobody.

CE's suppressability of the hostile is multiplied by up to 1.5. The multiplier
grows with the contrast on the hostile's own cell, which is the ground glow with
searchlights minus the glow without them:

| Situation | Multiplier |
|---|---|
| Dark night, aim point of a beam with the default diameter | 1.5 |
| The same behind a stone chunk, which lets half of the light through | about 1.25 |
| Dusk with a sky glow of 0.3 | 1.2 |
| In full shadow, by day, or where another lamp is already as bright | 1.0 |

What counts is the light that reaches the hostile, not whether a searchlight
has it as its target. Several searchlights do not add up. Pawns that are not
hostile to the colony are not affected, and pawns that CE never suppresses, such
as fearless ones, stay immune. CE's info card for the pawn names the light in
the breakdown of its suppressability.

**Lit hostiles are easier to suppress** in Mod Settings turns this off, and the
slider below it sets the largest multiplier from 1.0 to 2.0. Both take effect at
once and show only with CE. The [issue #30 record](docs/verification/issue-30/README.md)
has measurements in the game: the same fire of one rifleman made a hostile
hunker down after 36 rounds without the light and after 18 with it.

Power use is 150 W for the turret and 250 W for the tower. These are three and
five times the researched vanilla floodlight's 50 W, respectively. The added
cost is for long-range tracking, and for the tower's additional detection
ability and light over walls.
See [the power comparison](docs/verification/power-balance.md).

Targets are detected up to 60 cells away. Light past the aim point can reach
farther.

The light weakens as the beam widens, in the drawing and in the light the game
and CE use. Both follow `1 / (1 + (beam width / 6)^2)`: at six cells across, half
remains. This is an artistic approximation, not a lux simulation. With the
default diameter, a pawn at the aim point gets a ground glow of 0.5. The beam
has the same width at the aim point at every distance, so targets near and far
are equally bright. A larger diameter in the settings lights more ground, but
less brightly.

## Build

On Windows, install the .NET 10 SDK, RimWorld 1.7 and Harmony. Keep this repository
outside the game's `Mods` folder, and run these from PowerShell in it:

```powershell
.\build.ps1
.\install.ps1
```

`build.ps1` writes `Assemblies/DirectedSearchlights.dll` and then runs `package.ps1`.
That script copies only the files players need to `dist/DirectedSearchlights` and checks
the copy with `Tests/VerifyPackage.ps1`. `install.ps1` links that folder into the game as
`Mods/Searchlight`. The link is needed once. So the game, the checks and the Workshop all
use the same files.

- After changing code, run `build.ps1`. After changing only Defs, languages, textures or
  shaders, `package.ps1` is enough. Close the game first.
- `.\install.ps1 -Remove` removes the link and leaves the files alone.
- The scripts look for RimWorld in your Steam libraries. For another copy, pass
  `-RimWorldPath` or set `RIMWORLD_DIR`.
- The build finds Harmony in the game's `Mods/Harmony` folder or in the Steam Workshop
  folder. Otherwise pass `-HarmonyPath` with the path of its `0Harmony.dll`.

Game and Harmony assemblies are not distributed with the mod.

### Release

1. Set the new version in `modVersion` in `About/About.xml` and run `build.ps1`. The DLL
   takes its version from there. Run the checks and commit the DLL.
2. Merge `develop` into `master`, and push a tag with the same version, such as `v0.1.0`,
   on `master`. GitHub then packages that commit and attaches the zip to a new release.
   Versions that start with 0 are marked as pre-releases. GitHub has no game files, so it
   uses the committed DLL.
3. Check out the tag, run `package.ps1` and upload the mod to the Workshop from the
   game's mod list.

The game sends the description in `About.xml` only with the first upload. Later changes
to the text have to be made on the Workshop page.

The first upload writes `About/PublishedFileId.txt` in `dist/DirectedSearchlights`. The
next `package.ps1` run copies it to `About` here. Commit it, so that later releases update
the same Workshop item.

## Contributing

Work starts from the `develop` branch, and pull requests go to `develop`. `master`
only receives merges from it. Clone the repository anywhere except the game's `Mods`
folder:

```powershell
git clone -b develop https://github.com/FennexFox/RW_Searchlight.git
```

Then [build and link the mod](#build) to play with your changes.

- Read [AGENTS.md](AGENTS.md) first. Its rules and its table of checks for each kind
  of change apply to people as well as to coding agents. The
  [source guide](Source/README.md) explains the code.
- After changing code in `Source`, run `build.ps1` and commit the rebuilt
  `Assemblies/DirectedSearchlights.dll` with it.
- Keep the English and Korean texts in `Languages` in step.
- In the pull request, say which checks you ran and with which game and mod versions.

Known problems and plans are in the
[issues](https://github.com/FennexFox/RW_Searchlight/issues).

## License and support

The mod is available under the [MIT License](LICENSE). You can support its
development on [Ko-fi](https://ko-fi.com/fennexfox).

## Credits and references

The operating modes and endpoint-light concept were inspired by Rikiki's
MiningCo. Projector. This mod uses its own Defs, code, and graphics:
[Rikiki's Ludeon forum thread](https://ludeon.com/forums/index.php?topic=14711.msg153946#msg153946),
[MiningCo. source](https://github.com/Rikiki123456789/Rimworld/tree/master/MiningCo.%20Projector),
and [Zaljerem's 1.6 port](https://steamcommunity.com/sharedfiles/filedetails/?id=3712705276).

These Combat Extended source files were consulted for target lighting and
shooting penalties:
[LightingTracker](https://github.com/CombatExtended-Continued/CombatExtended/blob/d847807b84ab7c140f89390c3032e3947b9ab386/Source/CombatExtended/CombatExtended/LightingTracker.cs)
and
[Verb_LaunchProjectileCE](https://github.com/CombatExtended-Continued/CombatExtended/blob/d847807b84ab7c140f89390c3032e3947b9ab386/Source/CombatExtended/CombatExtended/Verbs/Verb_LaunchProjectileCE.cs).

## Verification

The [pull request #55 record](docs/verification/pr-55/README.md) has the current
performance results. The [Combat Extended 17.8 record](docs/verification/ce-17.8/README.md)
has the latest checks with CE, and the
[issue #13 record](docs/verification/issue-13/README.md) covers the tower's
picture and the checks since then. The
[issue #26 record](docs/verification/issue-26/README.md) shows the mark over
detected hostiles. The [pawn lighting verification record](docs/verification/partial-shadows/README.md) includes night-time ground-light measurements and historical captures from RimWorld 1.6 and 1.7.

The [coordination verification record](docs/verification/coordination/README.md)
includes the shared-target night scene, migration checks and reproduction
commands. Earlier lighting and compatibility results are in the
[MVP verification record](docs/verification/mvp-1.6/README.md). The
[documentation index](docs/README.md) lists every plan and record.

These screenshots were captured at night in RimWorld 1.7.5041, with the default
four-cell beam diameter. In the first, a turret in Fixed mode aims 18 cells away.
The ground near the lamp stays dark, and the light continues past the aim point.

![A turret's beam passes above dark ground and lights the ground around its aim point](docs/verification/issue-13/fixed-beam.jpg)

In the second, a wall clips the upper edge of a beam aimed 60 cells away. The
lower part passes the corner.

![The beam's upper edge stops at a steel wall while the lower part continues past the corner](docs/verification/issue-13/partial-wall.jpg)

In the third, three turrets in Spread each light a different hostile. The ground
glow at each hostile is 0.5. The red marks show that they were just detected.

![Three turrets light three separate hostile pawns](docs/verification/issue-26/target-sharing.jpg)

The tower's beam starts at its raised lamp and passes over walls. The last
picture shows it at night, and the tower among pawns and walls by day.

![Tower beams over walls at night, and the tower among pawns and walls by day](docs/verification/issue-13/tower.jpg)
