# Coordination scenario fixture

Build the package for the installed game before running the fixture. `build.ps1`
and the runner accept RimWorld 1.7.
For an alternate installation, use the same game directory for both commands.
The runner links this checkout into that game's Mods folder when it is not
already installed. It verifies that each phase loaded the assembly MVID from
this checkout. Build the matching package first so the checked assembly is
current.

```powershell
$game = 'C:\Games\RimWorld'
.\build.ps1 -RimWorldPath $game
.\Tests\Coordination\Run-Coordination.ps1 -RimWorldPath $game
```

The runner uses a fresh temporary save-data profile with Harmony, Core,
Directed Searchlights, and a harness mod. It prints the profile path and retains the game
logs, result files, and generated save there. It reloads the save in a separate
game process. `-TimeoutSeconds` applies to each process.

Illumination assertions read the lamp's published light at a pawn's cell and
`GroundGlowAt` with sky light excluded.

The fixture checks the chosen pawn IDs and per-pawn reservation counts. It covers
Spread, Independent, Concentrate, manual collisions, release and power changes,
Sweep arc and 60-cell restrictions, and a second map. It verifies the actual
in-game message and its selectable detection cells, counts emitted sounds, and
asserts the alert batch, marker, absence, and restored cooldown boundaries in
game ticks. A second pawn detected at the same cell while the first message is
live must receive its own marker and opt-in sound while sharing the message.
The fixture also checks that a current save restores the configured policies
and manual target without replaying a detection or restoring its marker.

`CoordinationConcentrate.cs` compares Concentrate with Independent in the same
place, and checks when a lamp with a valid lock joins a larger group: after 120
ticks, on the second matching scan, and only for a pawn its light reaches. Equal
groups must keep their locks for 900 ticks. Five Spread and three Concentrate
lamps must settle without any lamp moving twice. Lamps must choose again when
the shared pawn dies or leaves their range, while a manual target stays.

`CoordinationInactive.cs` checks that lights pass over sleeping hostiles in
all three policies, release a target that falls asleep, take it again when it
wakes, and keep one chosen by hand. No alert comes before the hostile wakes. One
comes then, also when the only light has it as a target chosen by hand. A dormant
mechanoid is checked with Independent only. In all three policies, lights must
choose a fleeing hostile as their target only while there is no other one, and
neither Spread nor Concentrate may move a light to it. These checks read the
targets, not the light on the pawns, and run only in the fresh phase, not after
reloading.

The 1-, 10-, and 50-lamp scenarios run with Spread and with Concentrate. They
check bounds on candidate snapshot builds and candidate evaluations over 120 game
ticks. Wall-clock time is diagnostic because it also reflects the game's pacing,
rendering, and other simulation work.

The moving-target case follows one walking pawn with ten lamps for 120 ticks
in open terrain. The beam must follow it without a single ray trace for the
drawing, because nothing stands in the way.
At the end of the walk, each lamp must light the pawn's cell and aim at its
progress between cells.
