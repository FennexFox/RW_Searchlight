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
- Map-generated chunks and plants in the test area block beams. Clear them.

## Known intermittent failures

- GitHub issue 16: unlit target cell, paused runs and timeouts with unknown or partly known causes. Issue 15: ground behind a wall lit once.
- Check both before blaming a change. On a repeat, record the values those issues ask for.
