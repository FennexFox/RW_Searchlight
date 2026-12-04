# 1.7.5028 baseline: 169a161 runtime

Status: **planned; metadata committed before launch**.

## Identity

- Game: RimWorld 1.7.5028 rev893
- Runtime identity: requested unchanged 169a161 build
- Packaged DLL: `1.7/Assemblies/DirectedSearchlights.dll`
- DLL MVID: `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e`
- DLL SHA-256: `4CA90604076899C0D736A44EC634D96486E3F60C54F3AFC0FA2CBA77F5EBC2B3`
- Harness checkout: `a6ec47bb5f0f5ef5e133b10c736430eac7fa87bc`
- Harness source: current `Tests/LightingPerformance` checkout
- Optics profiler: disabled
- Seed: `SearchlightPerf`
- Fixture: 10 lamps; `Static,Rotating,MovingTarget,ToggledDoor`
- Windows: 600 warmup ticks, 3,600 measured ticks, 3 repeats
- Run directory: `docs/verification/issue-4/5028`

## Command

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\LightingPerformance\Run-LightingPerformance.ps1 -RimWorldPath $game -Full -Seed SearchlightPerf -WarmupTicks 600 -SampleTicks 3600 -Repeats 3 -Counts 10 -Workloads 'Static,Rotating,MovingTarget,ToggledDoor'
```

## Durable outputs

- Runner console and gate summary: `baseline-169a161-1.7-5028-raw.txt`
- Harness fixture rows: `baseline-169a161-1.7-5028-fixture.txt`
- Gate decision: `baseline-169a161-1.7-5028-gate.txt`

The raw file is the PowerShell runner's complete streamed output, including its temporary result path and final gate summary. The fixture file is copied from that result path after the process exits. No existing 1.7.5028 run directory or output was present.
