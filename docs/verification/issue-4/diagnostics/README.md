# Optics phase measurements

Ten lamps, seed `SearchlightPerf`, 180 warmup and 600 measured ticks per workload and mode. The diagnostic profiler was enabled in both builds. The values include instrumentation overhead. Some captures overlapped other validation work and serve for stage attribution only. Reported stage times are exclusive, summed across the sample, and may include drawing between ticks. Whole-tick mean covers simulation ticks.

| Game | Geometry | Workload | Mean tick (ms) | Shadow capture (ms) | CollectHits (ms) | Shadow mesh (ms) | CPU builds / uploads | Scanned / captured cells |
|---|---|---|---:|---:|---:|---:|---:|---:|
| 1.6 | eager | MovingTarget | 6.317 | 235.9 | 1372.6 | 1644.4 | 5990 / 760 | 2045914 / 163029 |
| 1.6 | eager | Rotating | 8.311 | 298.1 | 1920.4 | 1956.4 | 6010 / 1000 | 2472410 / 201040 |
| 1.6 | eager | Static | 0.764 | 19.7 | 128.4 | 126.1 | 401 / 399 | 132330 / 12995 |
| 1.6 | lazy | MovingTarget | 0.710 | 217.9 | 96.5 | 77.0 | 250 / 250 | 2059465 / 204937 |
| 1.6 | lazy | Rotating | 0.777 | 260.0 | 70.4 | 68.3 | 200 / 200 | 2472410 / 210808 |
| 1.6 | lazy | Static | 0.284 | 20.6 | 144.2 | 140.4 | 401 / 401 | 132330 / 14043 |
| 1.7 | eager | MovingTarget | 2.923 | 112.6 | 469.6 | 537.4 | 5972 / 370 | 2058981 / 100704 |
| 1.7 | eager | Rotating | 1.048 | 63.5 | 143.8 | 190.6 | 6010 / 300 | 2472410 / 122870 |
| 1.7 | eager | Static | 0.209 | 4.3 | 6.8 | 8.7 | 400 / 400 | 132000 / 6840 |
| 1.7 | lazy | MovingTarget | 0.742 | 104.5 | 37.9 | 35.5 | 460 / 460 | 2069805 / 85373 |
| 1.7 | lazy | Rotating | 0.596 | 107.0 | 43.3 | 51.6 | 390 / 390 | 2472410 / 116654 |
| 1.7 | lazy | Static | 0.275 | 9.9 | 31.2 | 34.2 | 402 / 402 | 132000 / 6320 |

Eager source `3db67e8`, lazy source `b280858`. Each raw record includes the loaded DLL MVID, versioned workload counters, byte metric and GC collections. Windows Stopwatch frequency was 10,000,000 Hz. The positive allocation control returned zero on RimWorld 1.6, so its reported heap changes are estimates.
