# Testing

Which check fits which change: table in `AGENTS.md`. Switches: `README.md` in each test folder.

## Running

- Build the DLL first; the runners load the built assembly.
- One build or harness at a time: they share outputs and the mod junction.
- Runners use isolated save-data profiles and print the path. Never point them at the player's profile.
- `Tests/Geometry` is the only suite that runs without the game.
- Coverage is per switch: `Run-Lighting.ps1` runs one fixture per call, and CE needs its own case.
- The performance gate is added ms per tick with lamps on against off, not a percentage. Limits: `Tests/LightingPerformance/README.md`. Treat small differences as run-to-run variation until repeated.
- `-OpticsProfile` swaps in a diagnostic DLL. If the run is killed, run `build.ps1` again before packaging.

## Test design

- Empty ground reads dark by design. Put a pawn at the cell under test.
- Exclude sky light and let the glow grid refresh before reading ground light.
- Finish Gun Turrets in a fixture, or give each light an operator. Otherwise Sweep and Automatic never turn or detect.
- Lay firm soil before placing buildings: the random map can have ground that refuses them.
- Remove hostiles the map or a raid left behind. A light can lock on one and stop turning.
- Map-generated chunks and plants in the test area block beams. Clear them.

## Known intermittent failures

- GitHub issue 16: unlit target cell, unexpected light, paused runs and timeouts with unknown or partly known causes. Ground lit behind a wall could still be a bug in the mod.
- `docs/verification/pr-55`: one failure each in `Run-Coordination.ps1` and `Run-Optics.ps1 -Check Suppression`, while several games ran at once.
- Check both before blaming a change. On a repeat, record the values the issue asks for.
