# Results for issue #27

Measured on 2026-12-25 for [issue #27](https://github.com/FennexFox/RW_Searchlight/issues/27). Concentrate now gathers lights on one target. Before, it chose targets exactly as Independent does.

| Item | Value |
| --- | --- |
| DLL | MVID `2b8ee2a9-966f-4911-9630-e69083229e5b`, SHA-256 `3f14fe3beba1d9bebe937de8a0de0949711658869628f5fe3c87d660ae6d367e` |
| Game | RimWorld 1.7.5041 with Core and Harmony |

## Decisions

- A light that needs a target takes a visible one first, then the one with the most reservations, then the nearest, then the lowest pawn ID.
- A light with a valid lock also moves to a visible target with strictly more reservations than its own target has, itself included. It needs the same 120 ticks and two matching scans as Spread.
- There is no limit on how many lights gather.

## What was seen in the game

The full output is in [coordination.txt](coordination.txt).

| Case | Result |
| --- | --- |
| A nearer free pawn and a farther reserved one | Concentrate took the farther one, Independent the nearer one |
| A larger group appears during the hold | No move one tick before the 120 ticks end, a move when they end. An Independent lamp beside it stayed |
| A larger group appears after the hold | No move after one scan, a move after the second |
| The larger group is behind a wall | A tower stayed for 240 ticks and moved after the wall was removed |
| Two groups of two | No lock changed in 900 ticks |
| Five Spread lamps on one pawn, three Concentrate lamps alone, one free pawn | Seven lamps moved once each and one stayed. The last move came at tick 209 of 1,500 |
| The shared pawn dies, and the next one leaves the range | All lamps chose the same new pawn within one scan |
| A manual target beside a larger group | Kept for 240 ticks |

In the mixed case, the three Concentrate lamps ended on the crowded pawn with one Spread lamp, and the other four Spread lamps each held a pawn alone.

## Cost

Work in 120 ticks with three hostiles in view:

| Lamps | Policy | Candidate lists built | Candidates evaluated |
| --- | --- | --- | --- |
| 10 | Spread | 40 | 30 |
| 10 | Concentrate | 10 | 30 |
| 50 | Spread | 120 | 150 |
| 50 | Concentrate | 30 | 150 |

The Concentrate lamps did this work only in their first scan. Once at least half of all locked lights on the map share a light's target, that light compares two counts per scan and does nothing else.

The highest cost is for a light that cannot join a larger group, for example because of a wall. In each scan, once in 30 ticks, it can cause one candidate list and evaluates only the pawns with more lights on them. That was one evaluation per scan in the wall case. It is never more than an unlocked light does.

The added time per tick was not measured. The lighting performance check was not run, because its lamps keep the default Spread, whose choices did not change.

## Policy text

The tooltip of the target sharing button, in English and Korean, on a 1024 by 768 screen:

![The tooltip of the target sharing button in English and Korean](tooltip.jpg)

The first version of the text gave tooltips 270 and 254 interface pixels tall. It was shortened to 158 and 126. The line breaks work, and nothing is cut off at 1440 by 900, at 1024 by 768, or at 1024 by 768 with an interface scale of 1.5. The details left out are in the mod's README. The captures came from a temporary test mod that is not in the repository.

## Checks

These passed on this DLL:

- `build.ps1` without warnings, and `package.ps1`
- `Run-Coordination.ps1`, both phases, including saving and loading a Concentrate lamp
- `Run-Scenarios.ps1`

The first coordination run stopped in the new mixed case, because its pawns were placed so that two lamps started on the wrong one. The placement was corrected and the run repeated.

Combat Extended was not run, because beams and light did not change.
