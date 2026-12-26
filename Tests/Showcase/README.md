# Workshop pictures

This builds night scenes in the game and saves pictures of them for the Workshop page. It checks that the lights work, not how a picture looks, so look at every picture before using it.

```powershell
.\Tests\Showcase\Run-Showcase.ps1 -BuildOnly
.\Tests\Showcase\Run-Showcase.ps1 -Scene raid, compare
```

`-BuildOnly` does not start the game or change its `Mods` folder. Without `-Scene`, every scene except `tracking`, `base-lights` and the `bend` scenes runs. Each scene is one run of the game with its own save-data profile, and up to three run at once. `-Parallel` changes that. The script does not start if RimWorld is already running. Pictures go to `dist/showcase`, or to `-OutputPath`, and replace older ones of the same name.

| Scene | Shows |
| --- | --- |
| `hero` | A tower lights raiders over a wall. The base for the preview picture |
| `bend-near`, `bend-far`, `bend-up` | Like `hero`, with raiders level with the tower's base or above it. The light in the air and on the ground point in different directions |
| `raid` | A tower and two turrets spread over five raiders |
| `tracking` | The same raid as 75 frames, for an animation of five seconds at 15 frames a second |
| `compare` | A turret and a tower behind the same wall |
| `base-lights` | Four towers: lit, on standby, lit and facing north, and switched off. The lights on the base are on in the first three |
| `shadows` | A chunk, barricades, a column and pawns in three beams |
| `operator` | A colonist operates a light at an early base |
| `controls` | The buttons of a light in Sweep, and the sweep editor. In English, with the game's interface |
| `suppression` | A lit hostile suppressed by gunfire. Needs Combat Extended |

The scenes are staged. Hostiles stand still in all but `raid`, `tracking` and `suppression`. In `suppression`, the suppressed hostile takes no damage, and the shooters do not run out of ammunition. The light and the suppression come from the mods.
