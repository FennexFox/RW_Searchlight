# Lighting fixtures

`Run-Lighting.ps1` checks the light a beam gives and how it reaches the game. Build the DLL first. Each run uses a fresh save-data profile and prints its path.

Without a switch, it checks how published values are added to and removed from the game's light, next to a torch, in daylight and after loading. Each switch below runs a different fixture instead, so use one at a time.

| Switch | Checks |
| --- | --- |
| `-Gameplay` | Light on pawns from a working lamp, darkness on empty ground, daylight, saving and loading |
| `-PawnShadows` | Shadows from pawns and cover, wall clipping and overlapping lights |
| `-Lifecycle` | Light from a new game and after loading saves with an old, empty or missing lighting component |
| `-PatchFailure` | A failed `GlowGrid` patch: one logged error, a drawn beam and no light, then normal light once the patch works |

After a lighting change, run the default fixture and the first two. Run `-Lifecycle` or `-PatchFailure` when changing startup, loading or the patches.

`-Case ce` adds Combat Extended to the default, `-Gameplay` and `-PawnShadows` fixtures. It needs a compatible version in the selected game. `-RimWorldPath` selects another installation.
