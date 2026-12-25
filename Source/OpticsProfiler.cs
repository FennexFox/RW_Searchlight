using System;
using System.Diagnostics;
using System.Threading;

namespace DirectedSearchlights
{
    internal enum OpticsProfileStage
    {
        Update,
        Rebuild,
        ShadowRefresh,
        ShadowCapture,
        ObstacleScan,
        BeamTrace,
        VisualBuild,
        CollectHits,
        PawnPolling,
        PawnInvalidation,
        SampleLight,
        Draw,
        MeshUpload,
        Outline,
        ShadeCover,
        ShadeCombine
    }

    internal enum OpticsProfileCounter
    {
        RebuildCalls,
        ShadowRefreshCalls,
        ShadowCaptureCalls,
        ShadowCellsScanned,
        ShadowCellsWithThings,
        CoverCellsCaptured,
        ObstacleCellsScanned,
        RayTraceCalls,
        RayCellTests,
        CollectHitsCalls,
        ShadowCoverCandidates,
        ShadowIntersectionTests,
        ShadowHits,
        DrawCalls,
        MeshBuilds,
        ShadeBuilds,
        MeshUploads,
        PawnPollCalls,
        PawnPollCandidates,
        PawnInvalidationCalls,
        PawnInvalidationCells,
        DistinctLampInvalidations,
        SampleLightCalls,
        PawnCandidates,
        ReceiverSampleTests
    }

    // Compiled only into diagnostic builds, and enabled there by a launch flag. Nested stage scopes retain
    // both inclusive and exclusive time so their totals are not double-counted.
    internal static class OpticsProfiler
    {
        private struct Frame
        {
            internal OpticsProfileStage Stage;
            internal long Start;
            internal long ChildTicks;
        }

        internal struct Scope : IDisposable
        {
            private readonly int frameDepth;

            internal Scope(int frameDepth) => this.frameDepth = frameDepth;

            public void Dispose()
            {
                if (frameDepth != 0) End(frameDepth);
            }
        }

        private static readonly string[] counterNames = Enum.GetNames(typeof(OpticsProfileCounter));
        private static readonly string[] stageNames = Enum.GetNames(typeof(OpticsProfileStage));
        private static readonly long[] counterValues = new long[counterNames.Length];
        private static readonly long[] stageCalls = new long[stageNames.Length];
        private static readonly long[] stageInclusiveTicks = new long[stageNames.Length];
        private static readonly long[] stageExclusiveTicks = new long[stageNames.Length];
        private static readonly bool enabled = HasProfileArgument();

        [ThreadStatic] private static Frame[] frames;
        [ThreadStatic] private static int depth;

        internal static bool Enabled => enabled;
        internal static string[] CounterNames => counterNames;
        internal static string[] StageNames => stageNames;

        internal static Scope Measure(OpticsProfileStage stage)
        {
            if (!enabled) return default;
            Frame[] currentFrames = frames;
            if (currentFrames == null) frames = currentFrames = new Frame[32];
            int index = depth++;
            currentFrames[index].Stage = stage;
            currentFrames[index].Start = Stopwatch.GetTimestamp();
            currentFrames[index].ChildTicks = 0;
            Interlocked.Increment(ref stageCalls[(int)stage]);
            return new Scope(index + 1);
        }

        internal static void Add(OpticsProfileCounter counter, long amount = 1)
        {
            if (enabled && amount != 0) Interlocked.Add(ref counterValues[(int)counter], amount);
        }

        // For counts inside a ray, where an interlocked add would cost more than the work it counts. Main thread only.
        internal static void AddUnshared(OpticsProfileCounter counter, long amount)
        {
            if (enabled) counterValues[(int)counter] += amount;
        }

        internal static long ReadCounter(string name)
            => enabled && TryIndex(name, counterNames, out int index) ? Interlocked.Read(ref counterValues[index]) : 0;

        internal static long ReadStageCalls(string name)
            => enabled && TryIndex(name, stageNames, out int index) ? Interlocked.Read(ref stageCalls[index]) : 0;

        internal static long ReadStageInclusiveTicks(string name)
            => enabled && TryIndex(name, stageNames, out int index) ? Interlocked.Read(ref stageInclusiveTicks[index]) : 0;

        internal static long ReadStageExclusiveTicks(string name)
            => enabled && TryIndex(name, stageNames, out int index) ? Interlocked.Read(ref stageExclusiveTicks[index]) : 0;

        internal static void Reset()
        {
            for (int i = 0; i < counterValues.Length; i++) Interlocked.Exchange(ref counterValues[i], 0);
            for (int i = 0; i < stageCalls.Length; i++) Interlocked.Exchange(ref stageCalls[i], 0);
            for (int i = 0; i < stageInclusiveTicks.Length; i++) Interlocked.Exchange(ref stageInclusiveTicks[i], 0);
            for (int i = 0; i < stageExclusiveTicks.Length; i++) Interlocked.Exchange(ref stageExclusiveTicks[i], 0);
        }

        private static bool TryIndex(string name, string[] names, out int index)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (!string.Equals(name, names[i], StringComparison.OrdinalIgnoreCase)) continue;
                index = i;
                return true;
            }
            index = -1;
            return false;
        }

        private static bool HasProfileArgument()
        {
            string expected = "-ds-optics-profile";
            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length; i++)
                if (string.Equals(arguments[i], expected, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arguments[i], "--ds-optics-profile", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private static void End(int frameDepth)
        {
            int index = frameDepth - 1;
            Frame[] currentFrames = frames;
            Frame frame = currentFrames[index];
            long elapsed = Stopwatch.GetTimestamp() - frame.Start;
            long exclusive = Math.Max(0, elapsed - frame.ChildTicks);
            depth = index;
            Interlocked.Add(ref stageInclusiveTicks[(int)frame.Stage], elapsed);
            Interlocked.Add(ref stageExclusiveTicks[(int)frame.Stage], exclusive);
            if (index > 0)
                currentFrames[index - 1].ChildTicks += elapsed;
        }
    }
}
