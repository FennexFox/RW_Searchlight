# Results for issue #30

Measured on 2026-12-25 for [issue #30](https://github.com/FennexFox/RW_Searchlight/issues/30). With Combat Extended (CE), gunfire now suppresses a hostile more easily while a searchlight makes it stand out from the dark.

| Item | Value |
| --- | --- |
| DLL | MVID `2259f53f-416d-413f-b5f7-2885c046c335`, SHA-256 `e8c13ab7024fd70dd485c6204107c00bdcff8697ca4c25a2a7085d67e82c90e9` |
| Game | RimWorld 1.7.5041, Harmony 3.0.5.0, Biotech and Odyssey |
| Combat Extended | 17.0, a development build at commit `ecf1f16dc` |

This changes a decision in issue #7, that CE benefits only through `GroundGlowAt` with no CE patch.

## Read from the code first

- CE's `CompSuppressable.AddSuppression` adds `amount * Suppressability * 2`, so a higher value means more suppression. It reads the stat for every call without accepting a cached value. The game keeps a permanent value only for stats without parts and capacity factors, and this stat has both.
- `GroundGlowAt` takes the larger of the sky glow, on unroofed cells, and the lamp light, which is capped at 0.5 except for sun lamps. This is what the issue assumed.

## Decisions

- The glow without searchlights comes from the game's own `GroundGlowAt`, with this mod's patch switched off for that one call. The issue proposed to read the private `GlowGrid.accumulatedGlow` and repeat the color conversion. That copy could go out of date, and it needs a private field.
- The XML patch looks for CE's stat, not for the mod's name. The game's `PatchOperationFindMod` did not find CE when the mod list had its ID in mixed case, as the test runners write it.
- The option is on by default. The largest multiplier starts at 1.5 and can be set from 1.0 to 2.0, the range that was measured.
- Without CE, the settings window hides both, as it does with the setting for crouching pawns.

## Cases

`Run-Optics.ps1 -Check Suppression`, full output in [suppression.txt](suppression.txt):

| Case | Ground glow | Multiplier |
| --- | ---: | ---: |
| Night, lit, no light has the pawn as its target | 0.500 | 1.500 |
| The same with the setting at 1.0, 1.25 and 2.0, changed in the running game | 0.500 | 1.000, 1.250, 2.000 |
| Behind a stone chunk | 0.254 | 1.254 |
| Behind a wall | 0 | 1.000 |
| Two lights | 0.500 | 1.500 |
| Beside a torch | 0.500 | 1.000 |
| No power, then power restored | 0, 0.500 | 1.000, 1.500 |
| Low sun, sky glow 0.324 | 0.500 | 1.176 |
| Day | 0.935 | 1.000 |

Also checked: a lit colonist keeps the plain value, a fearless pawn stays at 0 and gets no suppression, a pawn off the map has the plain value, 600 ticks of light alone add no suppression, the breakdown names the light, the option turned off removes the effect and the line, and settings survive saving and loading. A saved 9 loads as 2.0, 0.2 as 1.0 and an invalid number as 1.5.

One read of the stat took 0.57 µs for a lit hostile and 0.15 µs with the option off.

## Rounds needed

`Run-Optics.ps1 -Check Gunfire`: 24 trials of 600 ticks for each row, with assault rifles, shooting skill 10, 25 cells, at night. The target has 50% mood, no armor and no traits, takes no damage and stays in place. Its threshold is 72.7. Full output in [gunfire.txt](gunfire.txt).

**The same gunfire.** Recorded rounds of real shooters were fired again in each condition. Values are medians.

| Condition | One rifle: rounds to suppress | One rifle: rounds to hunker down | One rifle: time hunkered | Three rifles: rounds to hunker down |
| --- | ---: | ---: | ---: | ---: |
| No light | 5 | 36 (20 of 24 trials got there) | 25% | 18 |
| Light, 1.0 | 5 | 36 (21 of 24) | 26% | 18 |
| Light, 1.25 | 5 | 24 | 50% | 18 |
| Light, 1.5 | 4 | 18 | 60% | 18 |
| Light, 2.0 | 4 | 12 | 74% | 15 |

**Real shooters**, who also aim in the light:

| Condition | One rifle: rounds to suppress | One rifle: rounds to hunker down | One rifle: time hunkered | Three rifles: rounds to hunker down |
| --- | ---: | ---: | ---: | ---: |
| No light | 5 | 36 (23 of 24) | 27% | 28.5 |
| Light, 1.0 | 5 | 39 | 20% | 28 |
| Light, 1.25 | 5 | 28.5 | 46% | 18 |
| Light, 1.5 | 4 | 18 | 62% | 18 |
| Light, 2.0 | 4 | 12 | 72% | 15 |

- The first suppression comes after four or five rounds in any case, because each round adds much against a low threshold. The light mainly shortens the way to hunkering down.
- Without the multiplier, the light made no clear difference to suppression.
- Three rifles pin the target down so quickly that the light adds little.
- The medians move in steps, because rifles fire in bursts.

1.5 halves the rounds that one rifle needs to make a hostile hunker down. 1.25 saves a third, and 2.0 saves two thirds.

## Settings window

With CE, in English and Korean. Without CE, only the first two settings show, in both languages. The tooltips were measured at 166 and 150 pixels tall, but not looked at.

![The settings window with Combat Extended in English and Korean](settings.jpg)

## Checks

These passed on this DLL: `build.ps1` without warnings, `package.ps1`, and

| Runner | Cases |
| --- | --- |
| `Run-Optics.ps1` | Default, `-Check Suppression`, `-Check Gunfire`, `-Check Settings` |
| `Run-Runtime.ps1` | `vanilla`, `ce`. Both now also check that the part is present only with CE, and that startup logged no errors about this mod |
| `Run-Lighting.ps1` | Default, `-Gameplay`, `-Lifecycle`, `-PatchFailure`, `-PawnShadows`, `-Heights`, and `-Case ce -Gameplay` |

`Run-Lighting.ps1 -Case ce -Gameplay` timed out once and passed when repeated. The game had opened the window that asks for the names of the faction and settlement (`Dialog_NamePlayerFactionAndSettlement`) at tick 1848200, after the test skipped 30 days, and stayed paused. This is one cause of the pauses in [issue #16](https://github.com/FennexFox/RW_Searchlight/issues/16).

Not run: the full lighting performance check, because the only change to lighting per tick is one flag test when a lit cell is read, and the remaining CE lighting cases. Not tested: hunkering in a real raid, where hostiles run for cover and get hurt.
