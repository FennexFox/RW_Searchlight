# Performance baseline for issue #9

Measured on 2026-12-24, before the work on [issue #9](https://github.com/FennexFox/RW_Searchlight/issues/9) started. Compare the full run after issue #9 with this one.

| Item | Value |
| --- | --- |
| Commit | `5b57e25` on `tests/stabilize-precise-fixtures`. `Source` is unchanged from `develop` at `65d9be1` |
| Mod DLL | MVID `534c38f5-ed38-4501-a65e-c491d7742f21`, SHA-256 `5489048c25504794c8c3ea1fa19ca89c31188d50321f5b72f8b9ff52362081c2` |
| Game | RimWorld 1.7.5041 rev1065 |
| Harmony | Mod 3.0.5.0 |
| PC | Intel Core Ultra 7 258V, Windows 11 build 26300, on AC power with the display on |

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

The run loaded the expected DLL, completed 72 sample windows and three map unloads, and ended with `PASS;`. The runner exited 0: all four ten-lamp workloads stayed under the limits of 0.10 ms added median and 0.20 ms added p95. No other build or game check ran, and Windows recorded no sleep or power change during the run.

## Added time per tick

Values are medians of three paired differences, precise minus endpoint lighting, in milliseconds.

| Workload | 0 lamps, median / p95 | 10 lamps, median / p95 | 50 lamps, median / p95 |
| --- | ---: | ---: | ---: |
| Static | +0.0028 / +0.0119 | +0.0077 / −0.0233 | +0.0241 / +0.0313 |
| Rotating | +0.0039 / +0.0602 | +0.0093 / +0.0420 | −0.1349 / −0.6072 |
| MovingTarget | −0.0005 / −0.0045 | +0.0531 / +0.0875 | +0.2366 / +0.1230 |
| ToggledDoor | −0.0068 / −0.0305 | +0.0013 / −0.0379 | +0.0153 / +0.0040 |

## Ten lamps, each repeat

Median / p95 tick time in milliseconds.

| Workload | Mode | Repeat 1 | Repeat 2 | Repeat 3 |
| --- | --- | ---: | ---: | ---: |
| Static | Endpoint | 0.0829 / 0.3219 | 0.0925 / 0.4220 | 0.0912 / 0.4161 |
| Static | Precise | 0.0906 / 0.2986 | 0.0960 / 0.3812 | 0.1016 / 0.4331 |
| Rotating | Endpoint | 0.1770 / 0.5129 | 0.1691 / 0.4858 | 0.1689 / 0.4847 |
| Rotating | Precise | 0.1834 / 0.5498 | 0.1784 / 0.5551 | 0.1864 / 0.5267 |
| MovingTarget | Endpoint | 0.0832 / 0.3679 | 0.0815 / 0.3698 | 0.0796 / 0.3606 |
| MovingTarget | Precise | 0.1363 / 0.4666 | 0.1351 / 0.4561 | 0.1311 / 0.4481 |
| ToggledDoor | Endpoint | 0.1214 / 0.5147 | 0.1272 / 0.5038 | 0.1133 / 0.4273 |
| ToggledDoor | Precise | 0.1301 / 0.5392 | 0.1224 / 0.4543 | 0.1146 / 0.3894 |

## Reading the numbers

- **Fifty rotating lamps are not usable for comparison.** The endpoint median was 0.4368, 0.8186 and 0.6381 ms in the three repeats, while the precise median stayed between 0.4891 and 0.5032 ms. The negative difference comes from the slow endpoint repeats. Their cause is unknown.
- **Noise.** With zero lamps the p95 difference reached +0.0602 ms.
- **Compare differences, not absolute times.** Ticks were slower than in the [earlier run](../../issue-4/5041/README.md) of the same day in both modes. For ten lamps in MovingTarget the endpoint median was about 0.081 ms here and 0.061 ms there. The added median was +0.0531 ms here and +0.0390 ms there. The two runs used different DLLs, and the cause was not investigated.
- **Memory.** Retained managed memory after three map unloads was 4.59 MiB.

Repeat this baseline if `Source`, the game version or the Harmony version changes before issue #9 starts.

[Raw samples](full-raw.txt). The local temporary folder is replaced with `%TEMP%`.
