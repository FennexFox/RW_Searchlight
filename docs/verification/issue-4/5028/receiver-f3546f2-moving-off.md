# MovingTarget receiver enumeration experiment

RimWorld 1.7.5028 rev893, Harmony 3.0.4.0, Core, seed `SearchlightPerf`, 10 lamps, 600 warmup and 3,600 measured ticks. The experiment used the same isolated 5028 game mirror as the row traversal screen. Optics profiling was off. The fixture loaded runtime source `f3546f269fbbe7ac7f2fddecc83883b66f1d1075` with MVID `a2538b2e-2be0-4082-a7ae-2374e1c5f518` and passed all six paired windows and three map unloads.

The candidate collects pawn center candidates while capturing cover for a tracked beam. It checks candidates against live MapPawns membership and uses the existing ray and cell sampling routines. Direct samples and tracked-only changes without a fresh capture retain full map pawn enumeration.

| Repeat | Endpoint median / p95 ms | Precise median / p95 ms | Paired overhead median / p95 | Precise sample generation ms, unchanged → candidate |
| --- | ---: | ---: | ---: | ---: |
| 1 | 0.23160 / 0.46260 | 0.25140 / 0.47760 | +8.55% / +3.24% | 95.5720 → 62.5058 |
| 2 | 0.08590 / 0.27110 | 0.15850 / 0.34100 | +84.52% / +25.78% | 30.6194 → 26.8211 |
| 3 | 0.05790 / 0.20440 | 0.12220 / 0.27950 | +111.05% / +36.74% | 32.1459 → 24.6368 |

The median paired overheads were +84.52% and +25.78%, exceeding both MovingTarget limits. Although generation times fell across all three repeats, the precise whole-tick median changed from 0.25870 / 0.14740 / 0.12920 ms in the unchanged focused launch to 0.25140 / 0.15850 / 0.12220 ms here. This screen did not establish a reproducible whole-tick improvement. A scratch geometry check verified that all 726,321 reached centers in 13,200 poses passed the existing shadow-capture row and cover-cell bounds. The in-game per-cell differential was prepared separately and remained pending when this timing screen ended.

[Unchanged focused fixture](moving-off-fixture.txt) · [Receiver fixture](receiver-f3546f2-moving-off-fixture.txt) · [Controller output](receiver-f3546f2-moving-off-raw.txt) · [Command and identity](receiver-f3546f2-moving-off-meta.txt)
