# Lighting fixtures

`Run-Lighting.ps1` checks the light a beam gives and how it reaches the game. Build the DLL first. Each run uses a fresh save-data profile and prints its path.

Without a switch, it checks how published values are added to and removed from the game's light, next to a torch, in daylight and after loading. Each switch below runs a different fixture instead, so use one at a time.

| Switch | Checks |
| --- | --- |
| `-Gameplay` | Light on pawns from a working lamp, darkness on empty ground, daylight, saving and loading |
| `-PawnShadows` | Shadows from pawns and cover, wall clipping and overlapping lights |
| `-Heights` | Light just inside and outside the end of shadows for both buildings, the tower's light over walls, roofs, doors and rock, and the drawn beam at the same points. Also where a person is lit by a lamp aimed 30 cells away, and the shorter shadow of a pawn that lies down. Saves screenshots in the profile |
| `-Lifecycle` | Light on two maps at once, removing one of them, and loading the save |
| `-PatchFailure` | A failed `GlowGrid` patch: one logged error, a drawn beam and no light, then normal light once the patch works |

After a lighting change, run the default fixture and the first three. Run `-Lifecycle` or `-PatchFailure` when changing startup, loading or the patches.

`-Case ce` adds Combat Extended to the default, `-Gameplay`, `-PawnShadows` and `-Heights` fixtures. With `-Heights` it also checks that CE's lighting penalty rises inside a shadow and falls beyond it, and tests suppressed pawns and the setting for crouching ones. It needs a compatible version in the selected game. `-RimWorldPath` selects another installation.
