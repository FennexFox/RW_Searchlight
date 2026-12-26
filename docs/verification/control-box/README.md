# Results for the control box

Checked on 2026-12-26 for the optional picture in [issue #33](https://github.com/FennexFox/RW_Searchlight/issues/33). A small box on the operator's side, joined to the light by a cable, shows where the operator stands.

| Item | Value |
| --- | --- |
| DLL | MVID `5a0617b2-ea88-4de7-8008-8359c5b70548`, SHA-256 `e92c53b3c923c74123d4d44129d74e6c7968f4512f9c9526f750984547f0a8b1` |
| Game | RimWorld 1.7.5041 with Harmony. A Combat Extended 17.0 development build for the CE startup run |

## What was seen in the game

The columns face north, east, south and west.

Turrets and towers by day, without and with an operator. The operated lights follow a hostile to the north:

![Control boxes with and without operators](controls.jpg)

At night, and with walls on both sides:

![Control boxes at night and beside walls](conditions.jpg)

Placement previews, blueprints and a minified turret:

![Previews, blueprints and a minified turret](plans.jpg)

- The box stands at a corner of the light, so it can be seen in every direction, also while someone operates the light.
- The box reaches a little into the next cell. A wall there covers part of the box of a tower that faces south, or lies partly under the box in other directions.
- Beside a light that faces east or west, an operator with a wide body can cover part of the box.
- A minified turret and the icons in the build menu have no box.

## Choices

The user chose the corner over a place straight in front of the operator, where the box of a tower that faces south was hidden behind the mast. The user also asked for a cable that simply runs to the base, without a marked socket.

The box stays after Gun Turrets is researched, as the operator's cell does.

## Checks

All of these passed.

| Command | Result |
| --- | --- |
| `build.ps1`, `package.ps1` | No warnings. The package check now needs the control box pictures and the picture of the minified turret |
| `Run-Scenarios.ps1`, and with `-Placement` and `-Operator` | Passed |
| `Run-Visual.ps1` | Passed |
| `Run-Runtime.ps1 -Case vanilla` and `-Case ce` | Passed |

## Not checked

- Performance was not measured again. The box is part of the map mesh and adds no work per tick or per frame.
- The other harnesses were not run again with this DLL. It differs from the one in the [issue #36 result](../issue-36/README.md) only in drawing.
