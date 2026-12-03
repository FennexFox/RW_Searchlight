# Rendered frame fixture

The fixture runs with `-ds-optics-profile` on the eager Phase 0 assemblies and the candidate assemblies for RimWorld 1.6.4871 and 1.7.5026. Each run compiles the visual harness with zero warnings and zero errors.

The raw compact outputs are [eager-1.6.txt](eager-1.6.txt), [candidate-1.6.txt](candidate-1.6.txt), [eager-1.7.txt](eager-1.7.txt), and [candidate-1.7.txt](candidate-1.7.txt). Each file records the exact runner command, game version, profile, assembly MVID, correctness results, frame timings, and `PASS`.

Each timing window samples exactly 180 consecutive rendered frames after the camera and map state have settled. `medianMs` and `p95Ms` use Unity's `Time.unscaledDeltaTime`; profiler stage totals report actual elapsed CPU time. The fixture measures visible, offscreen, and noncurrent scenes at Normal and Superfast game speeds. The 1.6 run medians ranged roughly 890–1,670 FPS; 1.7 rendered around 240 FPS. These are observed game frame intervals, so comparisons should use each version's candidate/eager pair rather than comparing raw 1.6 and 1.7 milliseconds.

For the noncurrent case, the loaded fixture map remains in `Find.Maps` while `Current.Game.CurrentMap` is null. The runner verifies that the lamp's aim changes through ordinary game ticks and that no mesh draw or upload occurs. It does not call `MapComponentDraw` directly. Camera changes, aim settling, and map setup occur before each timing snapshot.

## Correctness results

- In both versions, precise ground glow at the receiver was `0.5000` without a blocker and `0.3247` behind a partial pawn shadow. Sampling it before the first visible draw and after that draw returned the same `0.3247` value.
- The candidate had zero offscreen and noncurrent visual builds, uploads, and draws in both speed windows on both versions. The eager baseline built 1 offscreen/noncurrent mesh per 180-frame Normal window on 1.6 and 3 per window on 1.7. At Superfast, the eager baseline built 3 offscreen and 5 noncurrent meshes on 1.6, and 18 in each scene on 1.7. It issued no uploads while offscreen or noncurrent.
- Visible reentry after pause and restart after power-off each built and uploaded exactly one fresh mesh. During a 30-frame powered-off hold there were no draws or uploads.
- All four runs passed with the expected assembly MVID. The eager run explicitly exempts only the zero-build assertions, preserving the same timing and gameplay-light checks.

## Commands

Candidate runs from the mod root:

```powershell
$game16 = Join-Path $env:TEMP 'RW_Searchlight_issue4_game16'
.\Tests\Visual\Run-Visual.ps1 -RenderedPerformance -RimWorldPath $game16
.\Tests\Visual\Run-Visual.ps1 -RenderedPerformance -RimWorldPath 'C:\Temp\RW_Searchlight_issue4_baselines\RimWorld-1.7.5026-isolated'
```

Eager baseline runs use the same runner from `$env:TEMP\RW_Searchlight_issue4_instrumentation\Tests\Visual` with `-RenderedPerformance -EagerBaseline`; the current `Tests/Visual` sources were copied there before running.
