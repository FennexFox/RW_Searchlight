# Results for issue #26

Measured on 2026-12-25 for [issue #26](https://github.com/FennexFox/RW_Searchlight/issues/26). A mark over the pawn's head replaces the yellow circle around a newly detected hostile. When it appears, how long it stays, the message, the sound and the alert setting did not change.

| Item | Value |
| --- | --- |
| DLL | MVID `258093e3-4406-48f2-aaba-aa21f9a01cb1`, SHA-256 `36466d4a94eb208904728a12537c68a7f8c23d7c57273d9ab5c21ddd101d447a` |
| Game | RimWorld 1.7.5041 with Core and Harmony |

## What was seen in the game

Each picture has the same pawns from left to right: standing, walking between cells, asleep, behind a wall and detected by a tower, a centipede, and an elephant from the front and from the side. The upper row is day, the lower row night.

![The mark over seven pawns on soil, by day and by night](ground.jpg)

![The mark over the same kinds of pawns on snow, by day and by night](snow.jpg)

At the farthest zoom, by day, by night, and both again on snow:

![The mark at the farthest zoom](zoomed-out.jpg)

- The mark is as bright at night as by day, and it does not cover the pawns' names.
- It follows a walking pawn between cells, and is lower over a pawn that sleeps on its side.
- It is 0.7 cells wide. When the view is zoomed out, it stays at least 22 interface pixels wide.
- A downed hostile has no mark, because lights do not detect downed pawns. This was so before.

## The look

The user compared a red, a dark and a light triangle in the game, then four versions of the dark one, and chose the one with the thick, bright border.

## Height over animals and mechanoids

The empty edge of the game's pictures differs too much for one fixed height. For 134 kinds in Core, Biotech and Odyssey, the top of the body was between an eighth and a half of the picture's height above its middle, depending on kind and direction. The mod therefore measures each picture once, when a mark first needs it. For the elephant and the centipede it found the same top as a separate measurement at full size, to within 2% of the picture's height.

## A capture without marks

One capture during the comparison showed no marks at all. The capture tool had asked for a closer zoom than the game allows. The camera's height follows the zoom, so the marks were nearer to the camera than it can draw.

With the camera held at sizes from 9.5 to 12, the marks were missing at 10.6 and below, and present at 11 and 12. The game limits players to 11 and above, so the code was not changed. With a camera mod that zooms in closer than that, the marks may not be visible.

The game was also started three times to capture the first 12 frames after a detection. In each run the marks were there from the second captured frame to the last. The first one is taken before the marks are drawn.

## Checks

These passed on this DLL:

- `build.ps1` without warnings, and `package.ps1`, which now also requires the mark's texture
- `Run-Coordination.ps1`, both phases: the number of marks, their 180 ticks, and none after loading a save
- `Run-Visual.ps1`, which also captured [three turrets sharing targets](target-sharing.jpg) with the new marks for the mod's README

The captures above came from a temporary test mod that is not in the repository. Combat Extended was not run, and neither were the lighting and performance checks, because the calculated light and the beam did not change. Children and other animals and mechanoids were not captured with the mark.
