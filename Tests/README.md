# Test guide

[AGENTS.md](../AGENTS.md#choose-verification-by-change) lists the check for each kind of change. The guides in the test folders describe the switches. `Tests/Geometry` is the only suite that runs without the game. The others test the package in `dist/DirectedSearchlights` and stop when it is out of date, so run `build.ps1` or `package.ps1` first.

## Writing a check in the game

- Empty ground reads dark, because a beam lights only pawns. Put a pawn at the cell you measure.
- Leave out sky light, and let the glow grid refresh before you read the light on the ground.
- Finish the Gun Turrets research or give each light an operator. Otherwise lights in Sweep and Automatic never turn or detect.
- Lay firm soil before you place buildings. The random map can have ground that refuses them.
- Remove hostiles that the map or a raid left behind. A light can lock on one and stop turning.
- Clear chunks and plants from the test area, because they block beams.

## Known intermittent failures

Look here before you blame a change:

- [Issue #16](https://github.com/FennexFox/RW_Searchlight/issues/16) collects unlit target cells, unexpected light, paused runs and timeouts. Some causes are unknown, and light behind a wall could still be a bug in the mod. If one happens again, record the values the issue asks for.
- `Run-Coordination.ps1` and `Run-Optics.ps1 -Check Suppression` each failed once while several games ran at the same time. The [pull request #55 record](../docs/verification/pr-55/README.md) has the details.
