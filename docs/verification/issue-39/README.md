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

## After the review

A later change removes both patches if one of them cannot be installed, so that the speed and its explanation agree. That is the final DLL: MVID `35465ebc-4102-4950-9cd4-77af303390a7`, SHA-256 `e7205b9e431df606f9055ca00a19d5559bbeba8b1d8b001f273f6db9a2353908`.

- A temporary build that failed after the first patch left none behind and logged the error.
- With the final DLL, `Run-Optics.ps1 -Check Walk` passed with and without CE, and `Run-Lighting.ps1 -PatchFailure` passed. The other checks above were not repeated.
