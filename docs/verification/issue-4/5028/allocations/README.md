# Rotating pawn crossing allocations on RimWorld 1.7.5028

The `169a161` trace attributed the precise-field allocation increase to the searchlight draw callback. Searchlight mesh drawing accounted for 10.16 MB in endpoint mode and 130.34 MB in precise mode. The three largest precise-field sites copied vertices, UVs, and triangle indices through the compatibility mesh API. Searchlight simulation accounted for 0.32 MB in endpoint mode and 0.11 MB in precise mode.

## Measurement

- RimWorld `1.7.5028 rev893`, bundled `10.0.15-waylithclr.dev`, Harmony `3.0.4.0`, and the isolated vanilla mod list. The baseline used packaged MVID `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e` from runtime source `169a161`.
- One process, seed `SearchlightPawnCrossings`, ten lamps and ten moving pawns, 600 warmup ticks and 2,400 measured ticks per mode. The fixture measured endpoint then precise and passed all checks, including 2,400 rotation transitions and 1,363 pawn crossings per mode. Optics profiling was disabled.
- A temporary copy of `Run-LightingPerformance.ps1` attached a diagnostics client after launch. Its copied harness emitted EventSource IDs 1 and 2 on the same thread at the first measured tick prefix and last tick postfix, adjacent to the existing allocation snapshots. It initialized the EventSource during warmup setup. The fixture, game state, and packaged DLL were identical to the regular runner.
- The collector used `Microsoft.Diagnostics.NETCore.Client 0.2.750501` and `Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2`, with a 256 MiB EventPipe buffer and rundown. Providers were `Microsoft-Windows-DotNETRuntime` at Verbose with GC, Loader, JIT and JIT IL-to-native mapping, and `Searchlight-LightingPerformance-Allocation` at Informational for the boundary events. The collector stopped after both fixture samples appeared in the result.
- The stack totals sum `AllocationAmount64` for sampled `GCAllocationTick` events in the boundary thread and interval. This weight estimates allocation at the sampled site because it includes bytes since the prior event. The fixture's validated `GC.GetAllocatedBytesForCurrentThread` delta gives the measured whole-thread total. Trace events on other threads are reported in the capture record. [GC runtime events](https://learn.microsoft.com/en-us/dotnet/fundamentals/diagnostics/runtime-garbage-collection-events)

The baseline command used the temporary runner snapshot in `C:/Temp/RW_Searchlight_issue4_alloc_5028/Snapshot/Tests/LightingPerformance` and the live Steam installation, with the actual mod checkout selected by `-ModPath`.

```powershell
pwsh -NoProfile -File $traceRunner -RimWorldPath $game -ModPath $mod -Seed SearchlightPawnCrossings -Counts 10 -Repeats 1 -WarmupTicks 600 -SampleTicks 2400 -Workloads CrossingRotating
```

## Baseline attribution

| Main-thread scope | Endpoint bytes | Precise bytes |
| --- | ---: | ---: |
| Searchlight mesh draw | 10,156,776 | 130,337,632 |
| Other rendering | 69,747,104 | 5,043,928 |
| Searchlight simulation | 319,800 | 109,328 |
| Other simulation | 4,918,192 | 8,324,744 |
| Other outside-tick activity | 1,077,112 | 640,456 |
| **Trace weight** | **86,218,984** | **144,456,088** |
| **Measured whole-thread delta** | **85,973,536** | **143,116,944** |

In the precise window, the largest individual searchlight stacks were `Mesh.SetUVs(List<Vector2>)` allocating `Vector4[]` (57,569,992 weighted bytes), `Mesh.SetTriangles(List<int>)` allocating `Int32[]` (35,473,336), and `Mesh.SetVertices(List<Vector3>)` allocating `Vector3[]` (31,307,736). All three passed through `BeamField.Draw → Building_Searchlight.DrawBeam → SearchlightMap.MapComponentDraw` in the leaf-to-root stack. The largest endpoint-mode rendering stacks came from `Verse.LayerSubMesh.FinalizeMesh` in vanilla section regeneration. Those game allocations differ substantially between the two windows, so the searchlight-draw stack weights provide the site-specific comparison.

The [baseline capture](baseline-capture.txt) records the DLL, game, and trace hashes, exact boundaries, collector exit and fixture rows. The [baseline stack summary](baseline-stacks.tsv) preserves every grouped main-thread stack, sampled type and byte weight. The summary normalizes per-process method-table addresses and classifies stacks by `DoSingleTick`, `BeamField.Draw` and game renderer frames. The parser reported zero lost events.

## Writable mesh buffer candidate

Source `68f4423d6d1fa508cdf2c13f395a7de8c2df6b94` replaces the three list-based setters with one public `MeshData` upload. The upload remains in the draw callback and uses the same position, expanded UV, triangle order, index width, and single submesh. It calculates mesh and submesh bounds from the emitted vertices and retains the existing dynamic mesh and material path. The build against `1.7.5028 rev893` succeeded with zero warnings or errors. The tested DLL had MVID `2a4ac36a-186d-427c-9542-ee7979f21963`.

The follow-up used the same instrumented harness snapshot, seed, starting tile, window duration in ticks, mode order and matching game files in the isolated 5028 mirror. The mirror's Workshop-shaped Harmony junction required passing `-HarmonyPath $game/Mods/Harmony/1.7/Assemblies/0Harmony.dll` explicitly. Both modes completed 2,400 rotation transitions and all ten pawns moved. Candidate crossing counts were 1,330 endpoint and 1,332 precise. The baseline counts were 1,363 in both windows. Both launches ended in fixture `PASS`, and the candidate trace reported zero lost events.

| Main-thread scope | Endpoint baseline → candidate bytes | Precise baseline → candidate bytes |
| --- | ---: | ---: |
| Searchlight mesh draw | 10,156,776 → 1,275,768 | 130,337,632 → 2,210,280 |
| Other rendering | 69,747,104 → 88,663,512 | 5,043,928 → 3,429,944 |
| Searchlight simulation | 319,800 → 215,264 | 109,328 → 213,400 |
| Other simulation | 4,918,192 → 4,833,520 | 8,324,744 → 9,861,552 |
| Other outside-tick activity | 1,077,112 → 1,533,520 | 640,456 → 1,522,488 |
| **Measured whole-thread delta** | **85,973,536 → 96,655,256** | **143,116,944 → 17,330,144** |

Searchlight mesh draw weights fell 87.4% in endpoint mode and 98.3% in precise mode. The three compatibility setter stacks disappeared from searchlight drawing. Precise main-thread allocation fell 87.9%, with Gen0 and Gen1 collections dropping from 11 and 4 to 1 and 0. Legacy whole-thread allocation rose alongside the vanilla renderer's activity. The remaining sampled searchlight draw sites include mesh layout metadata and growth of the existing visual geometry lists. See the [candidate capture](candidate-capture.txt) and [candidate stack summary](candidate-stacks.tsv).

## Unprofiled four-workload timing screen

The upload-only candidate completed 24 valid windows, three map unloads and fixture `PASS` on the same MVID. The targeted runner used `SearchlightPerf`, ten lamps, 600 warmup ticks and 3,600 measured ticks per mode across three paired repeats. The timing gate exited 1. ToggledDoor met both limits on this run.

| Workload | Baseline paired median / p95 overhead | Upload candidate paired median / p95 overhead | Candidate gate |
| --- | ---: | ---: | --- |
| Static | +14.99% / +23.32% | +14.48% / +10.18% | Missed median |
| Rotating | −10.36% / −17.84% | +13.04% / +17.85% | Missed median |
| MovingTarget | +100.41% / +56.99% | +87.36% / +38.98% | Missed both |
| ToggledDoor | +14.55% / +14.11% | +6.22% / −2.51% | Passed both |

Each percentage compares precise against endpoint within that run. Whole-tick timing covers `DoSingleTick`; the allocation trace attributes the reduced allocations to drawing between those ticks. See the [game fixture](candidate-four-workload-fixture.txt), [command and exit](candidate-four-workload-gate.txt), and [runner output](candidate-four-workload-raw.txt).
