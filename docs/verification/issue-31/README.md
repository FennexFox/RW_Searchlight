# Results for issue #31

Checked on 2026-12-25 for [issue #31](https://github.com/FennexFox/RW_Searchlight/issues/31). The turret's build menu icon, placement preview and blueprint show the base with its head. Only Defs and textures changed. The finished turret, its light and its behavior are the same.

| Item | Value |
| --- | --- |
| DLL | Unchanged from issue #27: MVID `dba9bd3e-8855-42f8-88bd-aa3bc60cf8b9`, SHA-256 `2d7abaaa7f8b7df0345e98e037d6a199f662df99846b178e0f126ff4d8abeb7e` |
| Game | RimWorld 1.7.5041 with Core and Harmony |

## What was seen in the game

The Security menu, enlarged twice:

![The searchlight turret and tower in the Security build menu](build-menu.jpg)

From left to right, the placement preview, the blueprint and the finished building, each as a turret and a tower:

![Placement previews, blueprints and finished buildings of the turret and the tower](placement.jpg)

- The blueprint and the preview have the size and position of the finished turret. Their head points north, as on a newly built turret (heading 0).
- The previews were drawn with the call the game makes for the building under the cursor, at fixed cells. No mouse was used.
- The icon is drawn at the same scale as the tower's. Its margin is part of the picture, so `uiIconScale` was removed.

## The look

The user chose between a head pointing north, a head turned 45 degrees and a head turned around the middle of the base. The icon uses the second. The painted ground shadows of the base and the head were left out of both new pictures, because the game does not draw them on the finished turret either.

## Checks

- `package.ps1` passed. It now fails when the turret or the tower has no icon or blueprint picture of its own, or does not use the blueprint picture as the preview.
- `Run-Runtime.ps1 -Case vanilla` passed. The log has no errors about this mod's Defs or textures.
