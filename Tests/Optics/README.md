# CE night optics probe

A beam gives gameplay light only at and around pawns, so a drafted colonist stands
at the aim cell of a fixed 15-cell beam. With the default 4-cell diameter that pawn is at
the center of the focus and gets raw light value 36 (ground glow 0.5).
Combat Extended also samples the parts of the pawn's 3x3 neighborhood that the
beam reaches. The probe also reads artificial ground glow at the empty cell seven
cells along the centerline, with the light on and again 60 ticks after power-off.

Run `Tests/Optics/Run-Optics.ps1` with a RimWorld installation that has a compatible version of Combat Extended and Searchlight. To use a separate installation where those mods are available, pass `-RimWorldDir $game`. The probe clears nearby roofs, light sources, plants and chunks, places exactly one powered fixed searchlight, sets local time to hour 1, and samples the pawn's cell plus cells one to three tiles beyond it along the axis and diagonal. It records RimWorld ground glow, CE `CombatGlowAtFor`, and CE `GetLightingShift` first with an unaided shooter and then with `CE_Apparel_AdvancedNightVision` equipped. The script prints the result and retains its temporary profile and logs. The sampled values serve as diagnostics.
