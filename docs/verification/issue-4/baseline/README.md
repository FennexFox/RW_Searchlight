# Issue 4 performance baselines

This folder records the `909523c` and `de9a507` historical baselines for issue 4. Raw harness output is kept alongside this manifest. Values below summarize the per-launch whole-tick medians and p95s; all timings are milliseconds.

## Test environment

- Windows 11 Home, build `10.0.26300`; MSI MS-7D32; Intel Core i5-13600KF (14 cores / 20 logical processors); 31.9 GiB RAM.
- PowerShell `7.6.9`; .NET SDK `10.0.301`.
- The historical crossing runs used isolated game mirrors outside the Steam Mods tree, with only a Harmony junction preinstalled. The current live 1.7 installation later updated to `1.7.5028`; that version was not used for these historical runs.
- 1.6 mirror: `C:\Temp\RW_Searchlight_issue4_baselines\RimWorld-1.6.4871-depot-isolated`, `Version.txt` `1.6.4871 rev590`; `RimWorldWin64.exe` SHA-256 `4C30E2105B49F2D0130F5D861947FBE82B866042299DA48EF1C8CF6979A8564D`.
- 1.7 mirror: `C:\Temp\RW_Searchlight_issue4_baselines\RimWorld-1.7.5026-isolated`, `Version.txt` `1.7.5026 rev1164`; `RimWorld.exe` file version `1.7.5026.1164`, product `1.7.5026.1164+babfc1154295acca162aef9839844d5657de1466`, SHA-256 `1354EC1583EDA9C5AEC00E4EA747C8F0C1104C16E5792F12DB052C2DCC9FDA87`.
- Crossing harness profiles used Core, Harmony, Searchlight, and the lighting performance harness. Archived Full profiles show those same mods on 1.6; 1.7 Full profiles additionally had Biotech and Odyssey enabled. Harmony was `3.0.4.0` (library `3.0.0.0-rc.7`) on 1.7. No Combat Extended or Atmosphere Overhaul was active.
- The old package DLLs came from detached worktrees outside Steam Mods: `C:\Temp\RW_Searchlight_issue4_baselines\909523c` and `...\de9a507`. The game runners staged only the selected package in the isolated mirror and removed their temporary links after each run. The actual installations and user configuration were not staged.

## Historical package identity

| Source commit | Full commit | Game | DLL SHA-256 | DLL MVID |
| --- | --- | --- | --- | --- |
| `909523c` | `909523c41fbe65d8cbce60e07e30f31ded3172f6` | 1.6 | `406F0DE20C021E1025D2536E87DE1851BF2D0FA5D6C93B65F06BBB54141F709A` | `54b71254-be31-4899-85ba-2ac19750ff99` |
| `909523c` | `909523c41fbe65d8cbce60e07e30f31ded3172f6` | 1.7 | `3F7D9DECEC2FB6AA12F6206DD385E23AA884FB483BF5D7BBED7EB7A7D8648FBE` | `e486c633-f03e-4826-b32a-82169b8f5f04` |
| `de9a507` | `de9a507d033ea3d4c10f0c45cc3b3606e28e0ed7` | 1.6 | `E75525A593696E1463FDB7DE17D8AC8484F0393B5F97297E1B41E9663BCDA256` | `d5b7a1c0-4f6a-461e-a840-1116f383bfbe` |
| `de9a507` | `de9a507d033ea3d4c10f0c45cc3b3606e28e0ed7` | 1.7 | `ECB06F447980ACC9D3E6B6938D6E35EAC068EAD0D57515CDF8E1F5363A07E358` | `4472a310-f3f4-4449-b84c-86b47b53f9bd` |

## Harness provenance and protocol

The crossing runs use one hash-locked harness snapshot at `C:\Temp\RW_Searchlight_issue4_baselines\crossing-runner-snapshot`, copied from the working tree at HEAD `40a1784` (which had unrelated uncommitted edits). The wrapper launches five independent game processes and profiles; each profile runs 600 warmup and 2,400 measured ticks, ten pawns/lamps, and the workloads `CrossingStationary,CrossingRotating,CrossingTracking`. Each workload measures `LegacyEndpoint` then `PreciseField` on the same generated map in that process. Seed: `SearchlightPawnCrossings`. Thus repeats are independent process launches, while the mode pair is within one map. Each run unloads three temporary maps. The harness requires six valid samples, the requested DLL MVID, the seed, and a terminal `PASS;`; a `FAIL;` invalidates that process run.

Commands used (the harness snapshot is the current directory):

```powershell
Tests/LightingPerformance/Run-LightingPerformanceCrossings.ps1 `
  -RimWorldPath 'C:\Temp\RW_Searchlight_issue4_baselines\RimWorld-1.6.4871-depot-isolated' `
  -HarmonyPath 'C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2009463077\1.6\Assemblies\0Harmony.dll' `
  -ModPath 'C:\Temp\RW_Searchlight_issue4_baselines\909523c' `
  -Seed SearchlightPawnCrossings -WarmupTicks 600 -SampleTicks 2400 -Count 10
```

For `de9a507`, the `-ModPath` was the corresponding detached worktree. For 1.7, the game mirror and Harmony path used their `1.7` equivalents. The same wrapper snapshot was used for both 1.6 sources. Source hashes are:

| Harness source | SHA-256 |
| --- | --- |
| `Run-LightingPerformanceCrossings.ps1` | `3801A408048873EB8192D72CF4C482A4B54CFBBFDB352FEAF605AFF059B91752` |
| `Run-LightingPerformance.ps1` | `681E903FDABC199CEB6C6891ED923B3BFE94BFC66EF98CA792F1B52805625432` |
| `Summarize-LightingPerformance.ps1` | `6AA8544233C1BB13843B0B357FC95A220B1637BBCC7A197DF2E4C59C3D755547` |
| `LightingPerformanceHarness.csproj` | `AE110F6E317DC1E03EC5945D024AB61B98FA4941EE20709B3A916027CF491ED2` |
| `LightingPerformanceHarness.cs` | `EBA5B0AD7CC93B46EE0D54347C3A89DA53758FEB20CD2E0C019FF34E944B3899` |
| `HarnessMod/About/About.xml` | `81A13922E9174CA20D765ED6E3F3B68AF5FF25F1D42F9ED36F8965D9F0AC4603` |
| `Tests/RunnerModStaging.ps1` | `F6DD1EA9DFC26E3592B87000A12E34B81A2DE7059D0E31EBDD92D5BB212E9431` |
| `Tests/Enable-TestRendering.ps1` | `FA40FDE7EB9AEC67469BB1E65094FEA310E3F740DE029A9993482087DD793272` |

The archived 909523c `-Full` profiles use harness DLLs with SHA-256 `EBBCDCB2FC528B782B5A887BE44DF0DA27E53CEBB7109C683A782DD8BC4E4243` (1.6) and `0F767CA8A9711A3C9E852EFA6D8D0CEE66F55F2F295F71DDBEFB40DE66FC961A` (1.7). Their SourceLink metadata points to `25ca287f9b043dc9fed2d35fa9ab173821f855fd`, not the intended `909523c`; inspection of both compiled harness DLLs confirmed the door receiver block calls `TickManager.DeRegisterAllTickabilityFor(Thing)` and checks held-pawn state before and after the sample. This verifies the corrected hold behavior despite stale SourceLink metadata.

## Results

### 909523c `-Full`

The archived 1.6 and 1.7 runs both ended in terminal `PASS;`, with 72 samples each, at 600 warmup / 3,600 sample ticks / 3 repeats, counts 0, 10, and 50, for `Static,Rotating,MovingTarget,ToggledDoor`. The 1.6 profile runtime log reports RimWorld `1.6.4871 rev591` (the available depot mirror used for later crossings reports `rev590`). The 1.7 profile ran `1.7.5026 rev1164`.

The original Full profile `Player.log`, console logs, mod configurations, SourceLink records, and harness binaries are retained at `C:\Temp\RW_Searchlight_issue4_baselines\archived-profile-details`; only the compact raw timing results are checked into this folder.

The hash-locked summarizer reports the median of the three paired precise-versus-legacy percentage changes for the 10-lamp gate workloads:

| Game | Workload | Median overhead | p95 overhead | Within 10% / 20% budget |
| --- | --- | ---: | ---: | --- |
| 1.6 | Static | +240.58% | +147.74% | No |
| 1.6 | Rotating | +823.05% | +556.95% | No |
| 1.6 | MovingTarget | +1270.06% | +600.68% | No |
| 1.6 | ToggledDoor | +66.07% | +36.46% | No |
| 1.7 | Static | +33.15% | +6.11% | No |
| 1.7 | Rotating | +182.75% | +117.11% | No |
| 1.7 | MovingTarget | +227.26% | +134.61% | No |
| 1.7 | ToggledDoor | +0.87% | -10.39% | Yes |

- [1.6 raw output](full-909523c-1.6-raw.txt)
- [1.7 raw output](full-909523c-1.7-raw.txt)

### Independent crossing runs on 1.6

`909523c` passed all five launches (30/30 crossing samples). Median per-launch results across the five independent runs:

| Workload | Legacy median / p95 | Precise median / p95 | Paired overhead median / p95 |
| --- | ---: | ---: | ---: |
| CrossingStationary | 0.33 / 0.73 | 0.82 / 1.70 | +132.10% / +134.12% |
| CrossingRotating | 1.54 / 2.83 | 6.70 / 11.41 | +324.26% / +290.38% |
| CrossingTracking | 0.47 / 0.76 | 3.59 / 4.15 | +659.60% / +459.04% |

`de9a507` had six launches: the original five-launch wrapper and one replacement launch for the missing Tracking pair. Five launches ended in terminal `PASS;`; the original run 1 had one invalid Tracking sample. Valid-pair medians use five pairs per workload: Stationary and Rotating use original runs 1–5, while Tracking uses original runs 2–5 plus retry run 6. Run 1's Tracking precise fixture recorded one pawn's expected cell lock at tick 38,200 but observed tick 38,206 (`moves=1682`), then emitted `FAIL;`; its Tracking precise sample is omitted. The retry passed all six samples with the expected MVID. The allocation-counter control failed in all six 1.6 launches (`allocatedBytes=0`, expected minimum 524,288), so allocation fields are not usable. Whole-tick timing and workload movement counts remain present.

| Workload | Valid pairs | Legacy median / p95 | Precise median / p95 | Paired overhead median / p95 |
| --- | ---: | ---: | ---: | ---: |
| CrossingStationary | 5 | 0.33 / 0.69 | 0.35 / 0.74 | +1.97% / -0.06% |
| CrossingRotating | 5 | 1.45 / 2.63 | 2.35 / 3.94 | +63.28% / +49.40% |
| CrossingTracking | 5 | 0.43 / 0.67 | 0.63 / 0.88 | +40.72% / +32.73% |

- [909523c 1.6 raw output](crossings-909523c-1.6-independent-runs-raw.txt)
- [de9a507 1.6 raw output](crossings-de9a507-1.6-independent-runs-raw.txt)

Older `de9a507` code does not expose shadow invalidation counters; those raw fields are marked `unsupported`. The 1.6 crossing profiles also report the managed-heap allocation probe as failed for every launch; allocation values are intentionally excluded from the summary.

Run 4's `de9a507` Tracking precise sample has unusually high accumulated stage times (`generationMs` about 352, `aggregationMs` about 198, `deferredFlushMs` about 232) while whole-tick median/p95 are 0.806/1.146 ms. It remains in the raw record; the summary is based on whole-tick timing.

### Independent crossing runs on 1.7

Both historical DLLs passed all five independent launches (30/30 crossing samples each). The allocation-counter control passed in every 1.7 launch.

| Source | Workload | Valid pairs | Legacy median / p95 | Precise median / p95 | Paired overhead median / p95 |
| --- | --- | ---: | ---: | ---: | ---: |
| 909523c | CrossingStationary | 5 | 0.40 / 0.93 | 0.52 / 1.20 | +31.22% / +38.71% |
| 909523c | CrossingRotating | 5 | 0.39 / 0.65 | 0.96 / 1.47 | +147.67% / +122.84% |
| 909523c | CrossingTracking | 5 | 0.17 / 0.31 | 0.52 / 0.69 | +191.26% / +122.87% |
| de9a507 | CrossingStationary | 5 | 0.40 / 0.90 | 0.33 / 0.74 | -22.66% / -17.63% |
| de9a507 | CrossingRotating | 5 | 0.38 / 0.65 | 0.47 / 0.74 | +22.17% / +12.90% |
| de9a507 | CrossingTracking | 5 | 0.17 / 0.31 | 0.19 / 0.35 | +13.87% / +9.00% |

- [909523c 1.7 raw output](crossings-909523c-1.7-independent-runs-raw.txt)
- [de9a507 1.7 raw output](crossings-de9a507-1.7-independent-runs-raw.txt)

`de9a507` 1.7 does not expose shadow invalidation counters; those raw fields are marked `unsupported`.

### Preliminary 909523c 1.7 crossing smoke

An earlier 1.7 crossing run used five repeats in one game process/map, rather than the independent-launch wrapper, so it is only a preliminary same-process comparison and must not be combined numerically with independent-launch results:

| Workload | Legacy median / p95 | Precise median / p95 | Paired overhead median / p95 |
| --- | ---: | ---: | ---: |
| CrossingStationary | 0.16 / 0.46 | 0.22 / 0.58 | +37.93% / +25.15% |
| CrossingRotating | 0.36 / 0.92 | 0.98 / 1.64 | +171.27% / +81.95% |
| CrossingTracking | 0.18 / 0.33 | 0.58 / 0.81 | +219.01% / +137.44% |

The same map id and tile were used for all five repeats. The harness MVID matched 909523c 1.7, all 30 samples were present, and the run ended in `PASS;`.

- [Preliminary same-process raw output](crossings-909523c-1.7-preliminary-sameprocess-raw.txt)

The preliminary run remains separate from the independent-launch measurements above. Candidate, rendered, and historical profiling reused the isolated 1.7 mirror by handoff: historical batches started after the render agent released it, and the final rendered reruns started after the historical batches completed. No concurrent 1.7 game timings overlapped.

## Raw output integrity

| Raw file | SHA-256 |
| --- | --- |
| `full-909523c-1.6-raw.txt` | `A49692E7651DC1118C59235CD380692DBFE8AD0D710F5C316CB21D41C4795261` |
| `full-909523c-1.7-raw.txt` | `2445814A83315C5F19658A11A2F1C90840936E995350E1C2F749E126C4CBD24D` |
| `crossings-909523c-1.6-independent-runs-raw.txt` | `27E8267286604B5EE31E988C3D42D3058256D1C2F7DE23D338E46306DF977F6E` |
| `crossings-909523c-1.7-independent-runs-raw.txt` | `524CB9765CF5185F9FC1972463AE354EFF0A4C9B2ED346F44C3F4BC9A313EA48` |
| `crossings-de9a507-1.6-independent-runs-raw.txt` | `3A8C78061A623B57B65195660CF4E527B4198FCB3E278A1918A6E7C200DABCA2` |
| `crossings-de9a507-1.7-independent-runs-raw.txt` | `32BB7BFB72332FAB742A1E5121070D2760CDEC67FAF3C823013205F85EEE3638` |
| `crossings-909523c-1.7-preliminary-sameprocess-raw.txt` | `494FA12604BE295E5170B0717006C1A36051D2DF7AF387268BC3FA7B32B6659A` |
