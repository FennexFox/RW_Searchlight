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

The 1-, 10-, and 50-lamp scenarios check bounds on candidate snapshot builds and
candidate evaluations over 120 game ticks. Wall-clock time is diagnostic because
it also reflects the game's pacing, rendering, and other simulation work.

The moving-target case follows one walking pawn with ten lamps for 120 ticks
in open terrain. In a 1.6.4871 run, 1,191 mesh poses required 11 obstacle
scans. In a 1.7.5014 run, 1,191 poses required 5 scans. Both runs performed
zero visual strip ray traces. Blockers and map edges retain per-strip clipping.
At the end of the walk, each lamp must light the pawn's cell and aim at its
progress between cells.
