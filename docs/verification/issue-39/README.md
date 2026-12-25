# Results for issue #39: walking speed

Measured on 2026-12-26 for the first part of [issue #39](https://github.com/FennexFox/RW_Searchlight/issues/39). Searchlights no longer make a hostile walk faster. The combat benefit without Combat Extended (CE) is not part of this.

| Item | Value |
| --- | --- |
| DLL | MVID `39376741-f002-4a56-8f18-e42f6c529e42`, SHA-256 `6f504ba1f35ad20575ae7908a4f18e8c62c7e7733ea22f5cd991eee17f358d58` |
| Game | RimWorld 1.7.5041, Harmony 3.0.5.0, Biotech and Odyssey |
| Combat Extended | 17.0 development build |

## Before

Ticks for the same pirate over 24 cells across the beam, from a temporary fixture with the DLL of commit `011ede5`:

| | Dark | Lit by a turret | Lit by a tower | Day |
| --- | ---: | ---: | ---: | ---: |
| Without CE | 441 | 438 | 441 | 363 |
| With CE | 441 | 363 | 363 to 369 | 363 |

## After

`Run-Optics.ps1 -Check Walk`, output in [walk-ce.txt](walk-ce.txt), and with `-WithoutCombatExtended` in [walk-vanilla.txt](walk-vanilla.txt). In the dark and in the light a hostile now takes the same time, within 2 ticks, for both buildings, across and along the beam. The speed the game shows is the same too. A torch and daylight still speed up a hostile, and the light still helps a colonist. Each run generates its own pawn, so compare times only within a run.

## Decisions

- Hostiles do not become slower than in the dark. With CE the light already makes them easier to hit and to suppress.
- The fix also applies without CE, where it changes the shown speed and hardly the real one.
- Only `MoveSpeed` changes. Work speeds use the same part of the game and are left alone.

## Other checks

With the same DLL, these passed: `Run-Optics.ps1 -Check Suppression`, and `Run-Lighting.ps1` without a switch and with `-Gameplay`, `-PawnShadows`, `-Heights` and `-PatchFailure`. The lighting performance run was not repeated.
