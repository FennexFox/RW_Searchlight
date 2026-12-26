# CE optics

`Run-Optics.ps1` runs one check at a time: the night optics probe by default, or `-Check Suppression`, `-Check Gunfire`, `-Check Walk` or `-Check Settings`.

## Suppression

`-Check Suppression` compares Combat Extended's `Suppressability` with its value while the option is off, for a hostile that is lit, half shaded, behind a wall, lit by two lamps, beside a torch, at dusk and by day. It also covers a friendly and a fearless pawn, a pawn off the map, power loss, the option turned off, several multipliers, and saved values that are out of range. It lets Combat Extended add suppression and checks the amount, checks that the light alone adds none, and prints the time one read of the stat takes.

`-Check Gunfire` counts the rounds it takes to suppress a hostile, and to make it hunker down, without the light and at multipliers 1.0, 1.25, 1.5 and 2.0. It takes about a minute and a half. One and then three riflemen fire at a pirate 25 cells away at night.

- `same` fires recorded rounds of real shooters again, with the same paths and ricochets, so only the light and the multiplier differ.
- `live` lets the shooters fire in each condition, so the light also changes how they aim.

The pirate has no armor or traits, keeps a mood of 50%, takes no damage and stays in place. Magazines never run out. Other pawns and turrets are removed before each trial, because they can join the fight or keep Combat Extended from finding the target. The numbers compare settings and do not predict a real fight. The check passes when the measurement completes and sets no limits.

## Walking speed

`-Check Walk` times a hostile over 24 cells across and along the beam of each building, in the dark, tracked by the light, and by day. The time in the light may differ from the time in the dark by at most 2 ticks, because the start can shift the arrival. It also checks the speed the game shows, that a torch and daylight still speed up a hostile, and that the light still helps a colonist. Run it with `-WithoutCombatExtended` too.

## Settings window

`-Check Settings` saves a picture of the mod's settings window as `settings.png` in the profile, for a person to look at. `-Language Korean` and `-WithoutCombatExtended` select the other cases.

## Night optics probe

A beam gives gameplay light only at and around pawns, so a drafted colonist stands
at the aim cell of a fixed 15-cell beam. With the default 4-cell diameter that pawn is at
the center of the focus and gets raw light value 36 (ground glow 0.5).
Combat Extended also samples the parts of the pawn's 3x3 neighborhood that the
beam reaches. The probe also reads artificial ground glow at the empty cell seven
cells along the centerline, with the light on and again 60 ticks after power-off.

Run `Tests/Optics/Run-Optics.ps1` with a RimWorld installation that has a compatible version of Combat Extended and Searchlight. To use a separate installation where those mods are available, pass `-RimWorldDir $game`. The probe clears nearby roofs, light sources, plants and chunks, places exactly one powered fixed searchlight, sets local time to hour 1, and samples the pawn's cell plus cells one to three tiles beyond it along the axis and diagonal. It records RimWorld ground glow, CE `CombatGlowAtFor`, and CE `GetLightingShift` first with an unaided shooter and then with `CE_Apparel_AdvancedNightVision` equipped. The script prints the result and retains its temporary profile and logs. The sampled values serve as diagnostics.
