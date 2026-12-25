using System;
using System.Collections.Generic;
using DirectedSearchlights;

static class Program
{
    static int failures;

    static void Check(bool condition, string name)
    {
        if (condition) return;
        Console.Error.WriteLine("FAIL: " + name);
        failures++;
    }

    static float Trace(float dx, float dz, float limit, HashSet<(int, int)> blocked,
        out int lastX, out int lastZ)
    {
        return BeamGrid.Trace(0, 0, dx, dz, limit,
            (x, z) => Math.Abs(x) < 100 && Math.Abs(z) < 100 && !blocked.Contains((x, z)),
            out lastX, out lastZ);
    }

    static bool TryGetSampleRay(BeamPose pose, int cellX, int cellZ, out float lane, out float depth,
        out float rayX, out float rayZ, out float rayLength, out float offsetX, out float offsetZ)
    {
        rayX = rayZ = rayLength = offsetX = offsetZ = 0f;
        float x = cellX - pose.OriginX, z = cellZ - pose.OriginZ;
        return pose.TryGetLane(x, z, out lane, out depth) &&
            pose.GetSampleRay(x, z, lane, out rayX, out rayZ, out rayLength, out offsetX, out offsetZ);
    }

    static HashSet<(int, int)> CoveredCells(BeamPose pose)
    {
        var cells = new HashSet<(int, int)>();
        int radius = (int)Math.Ceiling(pose.Range);
        for (int dx = -radius; dx <= radius; dx++)
        for (int dz = -radius; dz <= radius; dz++)
            if (pose.TryGetLane(dx, dz, out _, out _)) cells.Add((dx, dz));
        return cells;
    }

    static bool VisualBoundsContainRenderedLanes(BeamPose pose, int laneSteps)
    {
        pose.GetVisualBounds(out float minX, out float minZ, out float maxX, out float maxZ);
        int minCellX = (int)Math.Floor(minX) - 1;
        int minCellZ = (int)Math.Floor(minZ) - 1;
        int maxCellX = (int)Math.Ceiling(maxX) + 1;
        int maxCellZ = (int)Math.Ceiling(maxZ) + 1;
        float[] pathFractions = { 0f, 0.25f, 0.5f, 0.75f, 1f };
        for (int i = 0; i <= laneSteps; i++)
        {
            float lane = -1f + 2f * i / laneSteps;
            pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
            float limit = BeamGrid.VisualRayLimit(pose.BodyLength, pose.CapDepth, (lane + 1f) * 0.5f);
            for (int j = 0; j < pathFractions.Length; j++)
            {
                float depth = limit * pathFractions[j];
                float x = pose.OriginX + 0.5f + offsetX + rayX * depth;
                float z = pose.OriginZ + 0.5f + offsetZ + rayZ * depth;
                if (x < minX - 0.0001f || x > maxX + 0.0001f ||
                    z < minZ - 0.0001f || z > maxZ + 0.0001f ||
                    (int)Math.Floor(x) < minCellX || (int)Math.Floor(x) > maxCellX ||
                    (int)Math.Floor(z) < minCellZ || (int)Math.Floor(z) > maxCellZ)
                    return false;
            }
        }
        return true;
    }

    static bool MapEdgeClipsInsideVisualBounds(BeamPose pose, int mapWidth, int mapHeight)
    {
        pose.GetVisualBounds(out float minX, out float minZ, out float maxX, out float maxZ);
        pose.GetLaneRay(0f, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
        float magnitude = (float)Math.Sqrt(rayX * rayX + rayZ * rayZ);
        float limit = BeamGrid.VisualRayLimit(pose.BodyLength, pose.CapDepth, 0.5f);
        float traveled = BeamGrid.Trace(pose.OriginX, pose.OriginZ, rayX / magnitude, rayZ / magnitude,
            limit * magnitude, (x, z) => x >= 0 && x < mapWidth && z >= 0 && z < mapHeight,
            out _, out _, offsetX, offsetZ);
        if (traveled >= limit * magnitude - 0.0001f) return false;

        float hitX = pose.OriginX + 0.5f + offsetX + rayX / magnitude * traveled;
        float hitZ = pose.OriginZ + 0.5f + offsetZ + rayZ / magnitude * traveled;
        return hitX >= minX - 0.0001f && hitX <= maxX + 0.0001f &&
               hitZ >= minZ - 0.0001f && hitZ <= maxZ + 0.0001f;
    }

    // As tall as the lamp, so its shadow runs to the end of the beam.
    static BeamShadowGeometry.CoverCell TallCover(int x, int z, int thingId, float transmission)
        => new BeamShadowGeometry.CoverCell(x, z, thingId, transmission, float.PositiveInfinity);

    static List<BeamShadowGeometry.CoverCell> MakeShadowCells(BeamPose pose, Random random, int count)
    {
        var cells = new List<BeamShadowGeometry.CoverCell>(count + 12);
        int radius = (int)Math.Ceiling(pose.Range + 2f * pose.CapDepth + 2f);
        for (int i = 0; i < count; i++)
        {
            int x = random.Next(-radius, radius + 1);
            int z = random.Next(-radius, radius + 1);
            int thingId = 1000 + random.Next(0, Math.Max(1, count / 4));
            float transmission = new[] { 0.25f, 0.5f, 0.65f, 0.9f }[random.Next(4)];
            cells.Add(new BeamShadowGeometry.CoverCell(x, z, thingId, transmission,
                new[] { 1.2f, 4f / 3f, 2f, float.PositiveInfinity }[random.Next(4)]));
        }

        float[] targetedLanes = { -1f, -0.75f, -0.25f, 0f, 0.4f, 0.85f, 1f };
        for (int i = 0; i < targetedLanes.Length; i++)
        {
            float lane = targetedLanes[i];
            float depth = pose.BodyLength * (0.2f + 0.1f * i);
            pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
            int x = (int)Math.Floor(offsetX + rayX * depth + 0.5f);
            int z = (int)Math.Floor(offsetZ + rayZ * depth + 0.5f);
            cells.Add(TallCover(x, z, 10000 + i, 0.5f));
        }
        return cells;
    }

    static bool SameVisualHits(IReadOnlyList<BeamShadowGeometry.Hit> left,
        IReadOnlyList<BeamShadowGeometry.Hit> right)
    {
        if (left.Count != right.Count) return false;
        for (int i = 0; i < left.Count; i++)
            if (!left[i].Cell.Equals(right[i].Cell) || Math.Abs(left[i].Exit - right[i].Exit) > 0.00001f)
                return false;
        return true;
    }

    static bool RunShadowCandidateIndexTests()
    {
        var random = new Random(0x51AD0);
        var direct = new BeamShadowGeometry(true);
        var indexed = new BeamShadowGeometry(true);
        float[] fixedHeadings = { 0f, 0.01f, 22.5f, 45f, 89.99f, 90f, 135f, 179.99f,
            180f, 225f, 270f, 315f, 337.5f };
        float[] ranges = { 0.28f, 0.55f, 0.9f, 2f, 5f, 15f, 30f, 60f };
        float[] diameters = { 2f, 4f, 6f };
        long directIntersectionTests = 0;
        long indexedIntersectionTests = 0;
        long directFilterableTests = 0;
        long indexedFilterableTests = 0;
        long indexedFilterableBinEntries = 0;
        int indexedQueries = 0;
        int fallbackQueries = 0;
        int reducedQueries = 0;
        int transmissionMismatches = 0;
        int visualHitMismatches = 0;
        int byteMismatches = 0;

        for (int i = 0; i < 72; i++)
        {
            float heading = i < fixedHeadings.Length ? fixedHeadings[i] : (float)(random.NextDouble() * 360.0);
            float range = i < ranges.Length ? ranges[i] : (float)(random.NextDouble() * 59f + 1f);
            if (i % 4 == 1) range = ranges[(i / 4) % 3];
            float diameter = i < diameters.Length ? diameters[i] : diameters[random.Next(diameters.Length)];
            var pose = new BeamPose(i % 11, i % 13, heading, range, diameter);
            List<BeamShadowGeometry.CoverCell> cells = MakeShadowCells(pose, random, 360);
            long snapshotRevision = i + 1L;

            for (int query = 0; query < 8; query++)
            {
                float lane = query < 7 ? -1f + query / 3f : (float)(random.NextDouble() * 2.0 - 1.0);
                float depth = pose.BodyLength * (float)random.NextDouble();
                float directTransmission = direct.Transmission(pose, cells, lane, depth);
                float indexedTransmission = indexed.Transmission(pose, cells, lane, depth, null, snapshotRevision);
                if (directTransmission != indexedTransmission) transmissionMismatches++;
                for (int intensity = 0; intensity <= 255; intensity++)
                    if (BeamShadowGeometry.ApplyTransmission((byte)intensity, directTransmission) !=
                        BeamShadowGeometry.ApplyTransmission((byte)intensity, indexedTransmission)) byteMismatches++;
                directIntersectionTests += direct.LastIntersectionTests;
                indexedIntersectionTests += indexed.LastIntersectionTests;
                if (pose.Spread >= 0f)
                {
                    directFilterableTests += direct.LastIntersectionTests;
                    indexedFilterableTests += indexed.LastIntersectionTests;
                    indexedFilterableBinEntries += indexed.LastCoverCellsExamined;
                    indexedQueries++;
                    if (indexed.LastIntersectionTests < cells.Count) reducedQueries++;
                }
                else
                {
                    fallbackQueries++;
                    if (indexed.LastIntersectionTests != cells.Count) transmissionMismatches++;
                }

                float leftLane = Math.Max(-1f, lane - 0.18f);
                float rightLane = Math.Min(1f, lane + 0.22f);
                List<BeamShadowGeometry.Hit> directHits = new List<BeamShadowGeometry.Hit>(
                    direct.VisualHits(pose, cells, leftLane, rightLane));
                List<BeamShadowGeometry.Hit> indexedHits = new List<BeamShadowGeometry.Hit>(
                    indexed.VisualHits(pose, cells, leftLane, rightLane, snapshotRevision));
                if (!SameVisualHits(directHits, indexedHits)) visualHitMismatches++;
            }
        }

        Check(transmissionMismatches == 0 && visualHitMismatches == 0 && byteMismatches == 0,
            "seeded ray-box filtering preserves all hits (transmission mismatches=" + transmissionMismatches +
            ", visual mismatches=" + visualHitMismatches + ", byte mismatches=" + byteMismatches + ")");
        Check(reducedQueries == indexedQueries && fallbackQueries > 0 &&
              indexedFilterableTests < directFilterableTests / 2 &&
              indexedFilterableBinEntries < directFilterableTests,
            "seeded lane intervals reject most cover cells (reduced=" + reducedQueries + "/" + indexedQueries +
            ", exactTests=" + indexedFilterableTests + "/" + directFilterableTests +
            ", binEntries=" + indexedFilterableBinEntries + "; fallback tests=" +
            (indexedIntersectionTests - indexedFilterableTests) + "/" +
            (directIntersectionTests - directFilterableTests) + ")");
        Console.WriteLine("Shadow lane index comparison: exact GetExit tests " + indexedFilterableTests + "/" +
            directFilterableTests + "; bin entries " + indexedFilterableBinEntries + "; direct fallback queries " +
            fallbackQueries + "; queries " + indexedQueries + ".");

        var smallPose = new BeamPose(0, 0, 32f, 12f, 4f);
        List<BeamShadowGeometry.CoverCell> smallCells = MakeShadowCells(smallPose, random, 8);
        var smallDirect = new BeamShadowGeometry(true);
        var smallFiltered = new BeamShadowGeometry(true);
        float smallDirectTransmission = smallDirect.Transmission(smallPose, smallCells, 0.3f, 4f);
        float smallFilteredTransmission = smallFiltered.Transmission(smallPose, smallCells, 0.3f, 4f, null, 4L);
        Check(Math.Abs(smallDirectTransmission - smallFilteredTransmission) < 0.000001f &&
              smallFiltered.LastCoverCellsExamined == smallCells.Count &&
              smallFiltered.LastIntersectionTests == smallCells.Count,
            "small cover snapshots retain the direct scan path");

        var cachePose = new BeamPose(0, 0, 0f, 30f, 4f);
        var mutableCells = MakeShadowCells(cachePose, random, 64);
        var cacheDirect = new BeamShadowGeometry(true);
        var cacheIndexed = new BeamShadowGeometry(true);
        mutableCells[0] = TallCover(10, 8, 99991, 0.8f);
        float originalDirect = cacheDirect.Transmission(cachePose, mutableCells, 0f, 10f);
        float originalIndexed = cacheIndexed.Transmission(cachePose, mutableCells, 0f, 10f, null, 100L);
        mutableCells[0] = TallCover(0, 5, 99991, 0.2f);
        float mutatedDirect = cacheDirect.Transmission(cachePose, mutableCells, 0f, 10f);
        float mutatedIndexed = cacheIndexed.Transmission(cachePose, mutableCells, 0f, 10f, null, 101L);
        mutableCells[0] = TallCover(10, 8, 99991, 0.8f);
        float recycledBaseDirect = cacheDirect.Transmission(cachePose, mutableCells, 0f, 10f);
        float recycledBaseIndexed = cacheIndexed.Transmission(cachePose, mutableCells, 0f, 10f, null, 102L);
        var recycledCells = new List<BeamShadowGeometry.CoverCell>(mutableCells);
        recycledCells[0] = TallCover(0, 5, 99992, 0.7f);
        float recycledDirect = cacheDirect.Transmission(cachePose, recycledCells, 0f, 10f);
        float recycledIndexed = cacheIndexed.Transmission(cachePose, recycledCells, 0f, 10f, null, 102L);
        var rotatedPose = new BeamPose(0, 0, 73f, 30f, 4f);
        List<BeamShadowGeometry.CoverCell> poseCells = MakeShadowCells(cachePose, random, 64);
        rotatedPose.GetLaneRay(0.2f, out float rotatedOffsetX, out float rotatedOffsetZ,
            out float rotatedRayX, out float rotatedRayZ);
        int rotatedCellX = (int)Math.Floor(rotatedOffsetX + rotatedRayX * 12f + 0.5f);
        int rotatedCellZ = (int)Math.Floor(rotatedOffsetZ + rotatedRayZ * 12f + 0.5f);
        poseCells[0] = TallCover(rotatedCellX, rotatedCellZ, 99993, 0.3f);
        float poseOriginalDirect = cacheDirect.Transmission(cachePose, poseCells, 0.2f, 15f);
        float poseOriginalIndexed = cacheIndexed.Transmission(cachePose, poseCells, 0.2f, 15f, null, 200L);
        float rotatedDirect = cacheDirect.Transmission(rotatedPose, poseCells, 0.2f, 15f);
        float rotatedIndexed = cacheIndexed.Transmission(rotatedPose, poseCells, 0.2f, 15f, null, 200L);
        Check(Math.Abs(originalDirect - originalIndexed) < 0.000001f &&
              Math.Abs(mutatedDirect - mutatedIndexed) < 0.000001f &&
              originalDirect != mutatedDirect &&
              Math.Abs(recycledBaseDirect - recycledBaseIndexed) < 0.000001f &&
              Math.Abs(recycledDirect - recycledIndexed) < 0.000001f &&
              recycledBaseDirect != recycledDirect &&
              Math.Abs(poseOriginalDirect - poseOriginalIndexed) < 0.000001f &&
              Math.Abs(rotatedDirect - rotatedIndexed) < 0.000001f &&
              poseOriginalDirect != rotatedDirect &&
              cacheIndexed.LastIntersectionTests < poseCells.Count,
            "snapshot revision, list reference and independent pose changes select current candidate intervals");

        var allocationPose = new BeamPose(0, 0, 41f, 60f, 4f);
        List<BeamShadowGeometry.CoverCell> allocationCells = MakeShadowCells(allocationPose, random, 1024);
        var allocationGeometry = new BeamShadowGeometry();
        for (int i = 0; i < 8; i++)
            allocationGeometry.Transmission(allocationPose, allocationCells, (i - 4) * 0.2f, 30f, null, 300L);
        long allocationStart = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 128; i++)
            allocationGeometry.Transmission(allocationPose, allocationCells, ((i % 9) - 4) * 0.2f, 30f, null, 300L);
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
        Check(allocatedBytes == 0,
            "warmed lane-bin query loop allocates no managed bytes (allocated=" + allocatedBytes + ")");
        Console.WriteLine("Warmed indexed query allocation: " + allocatedBytes + " bytes across 128 transmissions.");

        return transmissionMismatches == 0 && visualHitMismatches == 0 && byteMismatches == 0 &&
            reducedQueries == indexedQueries && indexedFilterableTests < directFilterableTests / 2 &&
            indexedFilterableBinEntries < directFilterableTests;
    }

    static void RunShadowGeometryTests()
    {
        var geometry = new BeamShadowGeometry();
        var pose = new BeamPose(0, 0, 0f, 10f, 4f);
        var multiCellCover = new[]
        {
            TallCover(0, 2, 41, 0.5f),
            TallCover(0, 3, 41, 0.5f)
        };
        Check(geometry.Transmission(pose, multiCellCover, 0f, 2.8f) == 1f,
            "destination inside one multi-cell blocker keeps full transmission");
        Check(Math.Abs(geometry.Transmission(pose, multiCellCover, 0f, 3.5f) - 0.5f) < 0.0001f,
            "one multi-cell blocker attenuates once after its farthest occupied cell");

        var diagonalPose = new BeamPose(0, 0, 45f, 10f, 4f);
        var tangentCover = new[] { TallCover(0, 1, 52, 0f) };
        Check(geometry.Transmission(diagonalPose, tangentCover, 0f, 5f) == 1f,
            "a ray tangent to a cover-cell corner does not attenuate");

        Check(BeamShadowGeometry.PreferCover(0.7f, 4, 0.7f, 9) &&
              !BeamShadowGeometry.PreferCover(0.7f, 9, 0.7f, 4) &&
              !BeamShadowGeometry.PreferCover(0f, 1, 0f, 9),
            "same-cell strongest-cover ties use the lower thing ID and ignore zero cover");

        var mixedAlignedCover = new[]
        {
            TallCover(0, 2, 61, 0.6f),
            TallCover(0, 4, 72, 0.4f)
        };
        Check(Math.Abs(geometry.Transmission(pose, mixedAlignedCover, 0f, 5f) - 0.24f) < 0.0001f,
            "distinct aligned objects multiply their transmissions once each");
        Check(pose.TryGetLane(0f, 4.75f, out float receiverLane, out float receiverDepth) &&
              Math.Abs(geometry.Transmission(pose, mixedAlignedCover, receiverLane, receiverDepth) - 0.24f) < 0.0001f &&
              Math.Abs(geometry.Transmission(pose, mixedAlignedCover, receiverLane, receiverDepth, 72) - 0.6f) < 0.0001f,
            "a receiver beyond its occupied square keeps the upstream shadow and skips its own");

        var lowOpacityItem = new[] { TallCover(0, 2, 83, 0.9f) };
        Check(Math.Abs(geometry.Transmission(pose, lowOpacityItem, 0f, 3f) - 0.9f) < 0.0001f,
            "a low-opacity aligned item causes proportionate attenuation");

        var widePose = new BeamPose(0, 0, 0f, 60f, 6f);
        var lateralEdgeItem = new[] { TallCover(2, 41, 94, 0.25f) };
        Check(Math.Abs(geometry.Transmission(widePose, lateralEdgeItem, 1f, 60f) - 0.25f) < 0.0001f &&
              geometry.Transmission(widePose, lateralEdgeItem, 0f, 60f) == 1f,
            "an item at the beam's lateral edge affects only the edge lane");

        Check(BeamShadowGeometry.ApplyTransmission(255, 1f) == 255 &&
              BeamShadowGeometry.ApplyTransmission(255, 0.65f) == 23 &&
              BeamShadowGeometry.ApplyTransmission(255, 0.4225f) == 15,
            "saturated RGB is clipped before blocker transmission and rounded without byte overflow");

        Check(Math.Abs(BeamShadowGeometry.PawnOpacity(0f, 2f) - 0.7f) < 0.0001f &&
              Math.Abs(BeamShadowGeometry.PawnOpacity(0f, 0.5f) - 0.175f) < 0.0001f &&
              Math.Abs(BeamShadowGeometry.PawnOpacity(0f, 1f) - 0.35f) < 0.0001f &&
              BeamShadowGeometry.PawnOpacity(0f, 0f) == 0f &&
              BeamShadowGeometry.PawnOpacity(0f, -1f) == 0f &&
              Math.Abs(BeamShadowGeometry.PawnOpacity(0f, 4f) - 0.9f) < 0.0001f &&
              Math.Abs(BeamShadowGeometry.PawnOpacity(0.4f, 2f) - 0.4f) < 0.0001f,
            "pawn BodySize fallback clamps at zero, scales small values, caps at 0.9, and yields to explicit cover");
    }

    // Number of cell centers in shadow along a beam aimed 60 cells north, behind an object at `distance`.
    static int ShadowedCells(float lampHeight, float objectHeight, int distance)
    {
        var pose = new BeamPose(0, 0, 0f, 60f, 4f);
        var cover = new[] { new BeamShadowGeometry.CoverCell(0, distance, 1, 0.5f,
            BeamShadowGeometry.ShadowScale(lampHeight, objectHeight)) };
        var geometry = new BeamShadowGeometry();
        int shadowed = 0;
        for (int z = distance + 1; z <= 60; z++)
        {
            pose.TryGetLane(0f, z, out float lane, out float depth);
            bool dark = geometry.Transmission(pose, cover, lane, depth) < 1f;
            Check(!dark || shadowed == z - distance - 1, "a shadow is one unbroken run behind its object");
            if (dark) shadowed++;
        }
        return shadowed;
    }

    // The narrower search must visit every cell that the exact test would accept.
    static void RunCoverSearchTests()
    {
        var random = new Random(2203);
        int accepted = 0;
        for (int i = 0; i < 1500; i++)
        {
            var pose = new BeamPose(0, 0, (float)random.NextDouble() * 360f, 1f + 59f * (float)random.NextDouble(), 2f + 4f * (float)random.NextDouble());
            int reach = (int)(pose.Range + 2f * pose.CapDepth) + 3;
            for (int x = -reach; x <= reach; x++)
            for (int z = -reach; z <= reach; z++)
            {
                if (!pose.CouldCoverAffect(x, z)) continue;
                accepted++;
                int row = (pose.ScanXMajor ? x : z) * pose.ScanMajorSign, minor = pose.ScanXMajor ? z : x;
                if (row < 0) continue;
                Check(Math.Abs(minor - row * pose.ScanMinorComponent / pose.ScanMajorMagnitude) <= pose.CoverRowHalfSpan(row),
                    $"cover search at heading {pose.Heading}, range {pose.Range} visits cell ({x}, {z})");
            }
        }
        Check(accepted > 100000, "cover search tests accept many cells");
    }

    // The transmission drawn at a point of a strip, built the way BeamRenderer.AddBandedStrip builds it.
    static float DrawnTransmission(BeamShadowGeometry geometry, BeamPose pose, BeamShadowGeometry.CoverCell[] cells, float leftLane, float rightLane,
        float lane, float depth)
    {
        var hits = geometry.VisualHits(pose, cells, leftLane, rightLane);
        var marks = new List<(float middle, float left, float right)>();
        foreach (var hit in hits)
        {
            float l = BeamShadowGeometry.BoundaryExit(pose, hit.Cell, leftLane), r = BeamShadowGeometry.BoundaryExit(pose, hit.Cell, rightLane);
            marks.Add((hit.Exit, l, r));
            if (hit.End < pose.BodyLength)
                marks.Add((hit.End, BeamShadowGeometry.ShadowEnd(l, hit.Cell.ShadowScale), BeamShadowGeometry.ShadowEnd(r, hit.Cell.ShadowScale)));
        }
        marks.Sort((x, y) => x.middle.CompareTo(y.middle));

        pose.GetLaneRay(lane, out float sx, out float sz, out float rx, out float rz);
        pose.GetLaneRay(leftLane, out float lsx, out float lsz, out float lrx, out float lrz);
        pose.GetLaneRay(rightLane, out float rsx, out float rsz, out float rrx, out float rrz);
        float leftStart = 0f, rightStart = 0f, transmission = 1f;
        for (int i = 0; i < marks.Count; i++)
        {
            float next = i + 1 < marks.Count ? marks[i + 1].middle : marks[i].middle + 1f;
            if (next - marks[i].middle < 0.0001f) continue;
            leftStart = Math.Max(leftStart, marks[i].left);
            rightStart = Math.Max(rightStart, marks[i].right);
            float ax = lsx + lrx * leftStart, az = lsz + lrz * leftStart, bx = rsx + rrx * rightStart, bz = rsz + rrz * rightStart;
            if ((bx - ax) * (sz + rz * depth - az) - (bz - az) * (sx + rx * depth - ax) > 0f)
                transmission = BeamShadowGeometry.TransmissionAt(hits, 0.5f * (marks[i].middle + next));
        }
        return transmission;
    }

    // The ends of two shadows can cross inside a strip, which then draws a sliver with the wrong level.
    // Keep that rare enough not to be seen.
    static void RunCrossingShadowTests()
    {
        var geometry = new BeamShadowGeometry();
        var random = new Random(2311);
        BeamShadowGeometry.CoverCell Cover(int x, int z, int id, float transmission, float height)
            => new BeamShadowGeometry.CoverCell(x, z, id, transmission, BeamShadowGeometry.ShadowScale(2f, height));
        var lanes = new List<float>();
        int points = 0, wrong = 0;
        for (int scene = 0; scene < 3000; scene++)
        {
            BeamPose pose;
            BeamShadowGeometry.CoverCell[] cells;
            if (scene == 0)
            {
                pose = new BeamPose(0, 0, 61.95f, 60f, 6f);
                cells = new[] { Cover(10, 5, 1, 0.65f, 1f), Cover(15, 8, 2, 0.5f, 0.5f) };
            }
            else
            {
                pose = new BeamPose(0, 0, 360f * (float)random.NextDouble(), 60f, 2f + 4f * (float)random.NextDouble());
                cells = new BeamShadowGeometry.CoverCell[4];
                for (int i = 0; i < cells.Length; i++)
                {
                    float at = 6f + 24f * (float)random.NextDouble(), side = 2f * (float)random.NextDouble() - 1f;
                    cells[i] = Cover((int)Math.Round(at * pose.ForwardX + side * pose.RightX), (int)Math.Round(at * pose.ForwardZ + side * pose.RightZ),
                        i + 1, 0.3f + 0.4f * (float)random.NextDouble(), 0.3f + (float)random.NextDouble());
                }
            }
            lanes.Clear();
            for (int i = 0; i <= 24; i++) lanes.Add(i / 12f - 1f);
            BeamShadowGeometry.AddCornerLanes(pose, cells, lanes);
            lanes.Sort();
            for (int i = 1; i < lanes.Count; i++)
            {
                float width = lanes[i] - lanes[i - 1];
                if (width < 0.0005f) continue;
                for (int n = 0; n < 6; n++)
                {
                    float lane = lanes[i - 1] + width * (0.02f + 0.96f * (float)random.NextDouble());
                    float depth = 5f + (pose.BodyLength - 5f) * (float)random.NextDouble();
                    float sampled = geometry.Transmission(pose, cells, lane, depth);
                    // Skip points on an edge.
                    if (geometry.Transmission(pose, cells, lane, depth - 0.02f) != sampled ||
                        geometry.Transmission(pose, cells, lane, depth + 0.02f) != sampled) continue;
                    points++;
                    if (Math.Abs(DrawnTransmission(geometry, pose, cells, lanes[i - 1], lanes[i], lane, depth) - sampled) > 0.001f) wrong++;
                }
            }
        }
        Console.WriteLine($"Crossing shadow ends: {points} points, {wrong} drawn with the wrong level.");
        Check(points > 100000 && wrong <= points / 50000, "drawn cover shadows match the sampled light");
    }

    static void RunShadowLengthTests()
    {
        const float turret = 2f, tower = 6f;
        // The table in issue #11, with shadows cut off by the end of the 60-cell beam.
        Check(ShadowedCells(turret, 1f, 10) == 10 && ShadowedCells(turret, 1f, 30) == 30,
            "a one-cell object's shadow from the turret is as long as its distance");
        Check(ShadowedCells(tower, 1f, 10) == 2 && ShadowedCells(tower, 1f, 30) == 6 && ShadowedCells(tower, 1f, 58) == 2,
            "a one-cell object's shadow from the tower is a fifth of its distance and stops at the beam's end");
        Check(ShadowedCells(turret, 0.5f, 12) == 4 && ShadowedCells(tower, 0.5f, 33) == 3,
            "a half-cell object casts a third and an eleventh of its distance");
        Check(ShadowedCells(turret, 2f, 5) == 55 && ShadowedCells(turret, 2.5f, 5) == 55 && ShadowedCells(tower, 6f, 5) == 55,
            "an object as tall as the lamp or taller casts a shadow to the end of the beam");
        Check(ShadowedCells(tower, 2f, 4) == 2 && ShadowedCells(tower, 2f, 20) == 10,
            "a two-cell object shades half its distance from the tower");

        Check(BeamShadowGeometry.PawnHeight(1f) == 1f && BeamShadowGeometry.PawnHeight(4f) == 2f &&
              Math.Abs(BeamShadowGeometry.PawnHeight(0.2f) - 0.4472f) < 0.0001f && BeamShadowGeometry.PawnHeight(-1f) == 0f,
            "pawn height is the square root of body size");

        var pose = new BeamPose(0, 0, 0f, 60f, 4f);
        var geometry = new BeamShadowGeometry();
        float At(BeamShadowGeometry.CoverCell[] cover, int z, int? receiver = null)
        {
            pose.TryGetLane(0f, z, out float lane, out float depth);
            return geometry.Transmission(pose, cover, lane, depth, receiver);
        }
        bool Near(float actual, float expected) => Math.Abs(actual - expected) < 0.0001f;

        // From the turret: a chunk at 12 shades 13-16, a person at 14 shades 15-28.
        var overlapping = new[]
        {
            new BeamShadowGeometry.CoverCell(0, 12, 1, 0.5f, BeamShadowGeometry.ShadowScale(turret, 0.5f)),
            new BeamShadowGeometry.CoverCell(0, 14, 2, 0.65f, BeamShadowGeometry.ShadowScale(turret, 1f))
        };
        Check(Near(At(overlapping, 13), 0.5f) && Near(At(overlapping, 15), 0.325f) && Near(At(overlapping, 16), 0.325f) &&
              Near(At(overlapping, 17), 0.65f) && Near(At(overlapping, 28), 0.65f) && At(overlapping, 29) == 1f,
            "overlapping shadows of different heights multiply, and each ends at its own length");

        // The same two things in one cell: the chunk is stronger, the person taller.
        var shared = new[]
        {
            new BeamShadowGeometry.CoverCell(0, 12, 1, 0.5f, BeamShadowGeometry.ShadowScale(turret, 0.5f), true),
            new BeamShadowGeometry.CoverCell(0, 12, 2, 0.65f, BeamShadowGeometry.ShadowScale(turret, 1f), true)
        };
        Check(Near(At(shared, 16), 0.5f) && Near(At(shared, 17), 0.65f) && Near(At(shared, 24), 0.65f) && At(shared, 25) == 1f,
            "in one cell the strongest cover counts until its shadow ends, then the taller one");
        Check(Near(At(shared, 16, 1), 0.65f) && Near(At(shared, 16, 2), 0.5f) && At(shared, 17, 2) == 1f,
            "a receiver sharing the cell skips only its own shadow");

        var hit = geometry.VisualHits(pose, new[] { overlapping[1] }, -0.05f, 0.05f)[0];
        Check(Math.Abs(hit.End + BeamPose.LensForward - 2f * (hit.Exit + BeamPose.LensForward)) < 0.0001f &&
              Near(BeamShadowGeometry.TransmissionAt(new List<BeamShadowGeometry.Hit> { hit }, hit.End - 0.01f), 0.65f) &&
              BeamShadowGeometry.TransmissionAt(new List<BeamShadowGeometry.Hit> { hit }, hit.End + 0.01f) == 1f,
            "the drawn shadow uses the same end as the sampled light");
    }

    // Lit cell centers along a tower beam aimed 60 cells north, as a string: '#' dark, '.' lit.
    static string TowerGround(Func<int, BeamCell> cellAt, int length)
    {
        const float scale = 1.5f;
        var result = new System.Text.StringBuilder();
        for (int z = 1; z <= length; z++)
            result.Append(BeamGrid.TraceOver(0, 0, 0f, 1f, z - BeamPose.LensForward, (x, cz) => cellAt(cz), scale,
                BeamPose.LensForward * (scale - 1f), 0f, BeamPose.LensForward) ? '.' : '#');
        return result.ToString();
    }

    static string Ground(params (char state, int count)[] runs)
        => string.Concat(System.Linq.Enumerable.Select(runs, run => new string(run.state, run.count)));

    static void RunLightOverWallTests()
    {
        Check(BeamShadowGeometry.ShadowScale(6f, BeamShadowGeometry.WallHeight) == 1.5f &&
              float.IsPositiveInfinity(BeamShadowGeometry.ShadowScale(2f, BeamShadowGeometry.WallHeight)),
            "the tower lights over walls and the turret does not");
        // The wall's own cell is dark too. The strips behind it are 2 cells at 4 and 10 cells at 20.
        Check(TowerGround(z => z == 4 ? BeamCell.Wall : BeamCell.Open, 30) == Ground(('.', 3), ('#', 3), ('.', 24)) &&
              TowerGround(z => z == 20 ? BeamCell.Wall : BeamCell.Open, 60) == Ground(('.', 19), ('#', 11), ('.', 30)),
            "the tower's light resumes behind one wall after half the distance to it");
        Check(TowerGround(z => z == 4 || z == 12 ? BeamCell.Wall : BeamCell.Open, 30) ==
              Ground(('.', 3), ('#', 3), ('.', 5), ('#', 7), ('.', 12)), "the light resumes behind each of two walls");
        Check(TowerGround(z => z == 10 || z == 13 ? BeamCell.Wall : BeamCell.Open, 30) ==
              Ground(('.', 9), ('#', 11), ('.', 10)), "overlapping strips of two walls merge");
        Check(TowerGround(z => z == 10 || z == 24 ? BeamCell.Wall : z > 10 && z < 24 ? BeamCell.Roofed : BeamCell.Open, 50) ==
              Ground(('.', 9), ('#', 27), ('.', 14)), "a roofed room behind a wall stays dark");
        Check(TowerGround(z => z == 4 ? BeamCell.Wall : z >= 10 && z < 13 ? BeamCell.Roofed : BeamCell.Open, 20) ==
              Ground(('.', 3), ('#', 3), ('.', 3), ('#', 3), ('.', 8)), "a roof past a wall is dark only below the roof");
        Check(TowerGround(z => z < 9 ? BeamCell.Roofed : BeamCell.Open, 20) == Ground(('.', 20)),
            "a roof reached without crossing a wall is lit");
        Check(TowerGround(z => z == 4 ? BeamCell.Wall : z == 9 ? BeamCell.Solid : BeamCell.Open, 20) ==
              Ground(('.', 3), ('#', 3), ('.', 2), ('#', 12)), "rock ends the light");
        Check(!BeamGrid.TraceOver(0, 0, 0.70710678f, 0.70710678f, 1f, (x, z) => x == 1 && z == 0 ? BeamCell.Wall : BeamCell.Open, 1.5f) &&
              BeamGrid.TraceOver(0, 0, 0.70710678f, 0.70710678f, 1.5f, (x, z) => x == 1 && z == 0 ? BeamCell.Wall : BeamCell.Open, 1.5f) &&
              !BeamGrid.TraceOver(0, 0, 0.70710678f, 0.70710678f, 9f, (x, z) => x == 1 && z == 0 ? BeamCell.Solid : BeamCell.Open, 1.5f),
            "a ray through a corner touches the cells beside it");

        RunRandomLightOverWallTests();
        RunDiagonalWallTests();
    }

    // Whether the light reaches a point, straight from the rule: every cell crossed on the way is tested on its own.
    static bool LightReachesByRule(BeamPose pose, BeamCell[,] map, float lane, float depth, out bool nearEdge)
    {
        const float margin = 0.002f;
        pose.GetLaneRay(lane, out float startX, out float startZ, out float rateX, out float rateZ);
        float firstWall = float.PositiveInfinity, roofedFrom = float.PositiveInfinity;
        bool lit = true;
        nearEdge = false;
        for (int x = 0; x < map.GetLength(0); x++)
        for (int z = 0; z < map.GetLength(1); z++)
        {
            if (map[x, z] == BeamCell.Open) continue;
            float ax = (x - pose.OriginX - 0.5f - startX) / rateX, bx = (x - pose.OriginX + 0.5f - startX) / rateX;
            float az = (z - pose.OriginZ - 0.5f - startZ) / rateZ, bz = (z - pose.OriginZ + 0.5f - startZ) / rateZ;
            float entry = Math.Max(Math.Min(ax, bx), Math.Min(az, bz)), exit = Math.Min(Math.Max(ax, bx), Math.Max(az, bz));
            if (exit <= 0f || exit < entry - margin) continue;
            if (exit < entry + margin) { nearEdge = true; continue; }
            float end = map[x, z] == BeamCell.Solid ? float.PositiveInfinity
                : map[x, z] == BeamCell.Wall ? (exit + BeamPose.LensForward) * 1.5f - BeamPose.LensForward : exit;
            if (Math.Abs(depth - entry) < margin || Math.Abs(depth - end) < margin) nearEdge = true;
            if (map[x, z] == BeamCell.Wall) firstWall = Math.Min(firstWall, entry);
            if (depth <= entry || depth >= end) continue;
            if (map[x, z] == BeamCell.Roofed) roofedFrom = entry;
            else lit = false;
        }
        return lit && !(firstWall < roofedFrom && !float.IsPositiveInfinity(roofedFrom));
    }

    // Walls that touch only at their corners must leave no gap. At heading 45 the center lane
    // runs exactly through a shared corner of every odd line.
    static void RunDiagonalWallTests()
    {
        int rays = 0, darkPoints = 0;
        for (int line = 9; line <= 24; line++)
        for (int turn = -40; turn <= 40; turn++)
        {
            var pose = new BeamPose(0, 0, 45f + turn * 0.25f, 60f, 4f);
            for (int step = -20; step <= 20; step++)
            {
                pose.GetLaneRay(step / 20f, out float sx, out float sz, out float rx, out float rz);
                float scale = (float)Math.Sqrt(rx * rx + rz * rz);
                float reached = BeamGrid.Trace(0, 0, rx / scale, rz / scale, 60f, (x, z) => x + z != line, out _, out _, sx, sz);
                Check(sx + sz + reached * (rx + rz) / scale <= line + 0.001f, $"diagonal walls {line} stop the turret at heading {pose.Heading}, lane {step}");
                rays++;
                // Between the walls' shared corners and well short of the shadow's end the ground is dark.
                for (float share = 1.02f; share < 1.4f; share += 0.06f)
                {
                    float distance = (line * share - sx - sz) / (rx + rz) * scale;
                    Check(!BeamGrid.TraceOver(0, 0, rx / scale, rz / scale, distance, (x, z) => x + z == line ? BeamCell.Wall : BeamCell.Open, 1.5f, BeamPose.LensForward * scale * 0.5f, sx, sz),
                        $"diagonal walls {line} shade the tower's ground at heading {pose.Heading}, lane {step}, share {share}");
                    darkPoints++;
                }
            }
        }
        Check(rays > 50000 && darkPoints > rays * 6, $"diagonal walls were tested ({rays}, {darkPoints})");
        Console.WriteLine($"Diagonal walls: {rays} turret rays and {darkPoints} tower points, none leaks.");
    }

    static void RunRandomLightOverWallTests()
    {
        const int size = 90, center = 45;
        const float scale = 1.5f;
        var random = new Random(1105);
        var cells = new BeamCells();
        var lanes = new List<float>();
        var edges = new List<LightEdge>();
        int compared = 0, dark = 0, resumed = 0, drawn = 0, drawnMismatches = 0;
        for (int scene = 0; scene < 400; scene++)
        {
            var map = new BeamCell[size, size];
            for (int i = random.Next(4, 14); i > 0; i--)
            {
                // Walls, roofs and rooms of random size, and now and then rock.
                int x = center + random.Next(-28, 20), z = center + random.Next(-28, 20), w = random.Next(1, 9), h = random.Next(1, 9);
                BeamCell inside = random.Next(8) == 0 ? BeamCell.Solid : random.Next(3) == 0 ? BeamCell.Open : BeamCell.Roofed;
                for (int dx = 0; dx <= w; dx++)
                for (int dz = 0; dz <= h; dz++)
                    map[x + dx, z + dz] = dx == 0 || dz == 0 || dx == w || dz == h
                        ? inside == BeamCell.Solid ? inside : BeamCell.Wall : inside;
            }
            map[center, center] = BeamCell.Open;
            var pose = new BeamPose(center, center, (float)random.NextDouble() * 360f, 15f + 25f * (float)random.NextDouble(), 2f + 4f * (float)random.NextDouble());
            Func<int, int, BeamCell> at = (x, z) => x < 0 || z < 0 || x >= size || z >= size ? BeamCell.Solid : map[x, z];

            bool Sample(float lane, float depth, List<LightEdge> into)
            {
                pose.GetLaneRay(lane, out float offsetX, out float offsetZ, out float rayX, out float rayZ);
                float rayScale = (float)Math.Sqrt(rayX * rayX + rayZ * rayZ);
                return BeamGrid.TraceOver(center, center, rayX / rayScale, rayZ / rayScale, depth * rayScale, into == null ? at : cells.At,
                    scale, BeamPose.LensForward * rayScale * (scale - 1f), offsetX, offsetZ, into);
            }

            for (int i = 0; i < 40; i++)
            {
                float lane = 2f * (float)random.NextDouble() - 1f, depth = pose.BodyLength * (float)random.NextDouble();
                bool expected = LightReachesByRule(pose, map, lane, depth, out bool nearEdge);
                if (nearEdge) continue;
                Check(Sample(lane, depth, null) == expected, $"scene {scene}: lane {lane} depth {depth} follows the rule");
                compared++;
                if (!expected) dark++;
            }

            // The drawn strips, built the way BeamRenderer builds them.
            pose.GetVisualBounds(out float minX, out float minZ, out float maxX, out float maxZ);
            int left = (int)Math.Floor(minX) - 1, bottom = (int)Math.Floor(minZ) - 1;
            cells.Fill(left, bottom, (int)Math.Ceiling(maxX) + 2 - left, (int)Math.Ceiling(maxZ) + 2 - bottom, at);
            lanes.Clear();
            for (int i = -48; i <= 48; i++) lanes.Add(i / 48f);
            cells.AddCornerLanes(pose, lanes);
            lanes.Sort();
            for (int i = 1; i < lanes.Count; i++)
            {
                float leftLane = lanes[i - 1], rightLane = lanes[i];
                if (rightLane - leftLane < 0.0005f) continue;
                Sample(0.5f * (leftLane + rightLane), pose.BodyLength, edges);
                float share = 0.1f + 0.8f * (float)random.NextDouble(), lane = leftLane + share * (rightLane - leftLane);
                float depth = pose.BodyLength * (float)random.NextDouble();
                // On the strip, an edge is the straight line between its points on the two side lanes.
                pose.GetLaneRay(lane, out float sx, out float sz, out float rx, out float rz);
                float px = sx + rx * depth, pz = sz + rz * depth;
                bool lit = true, nearEdge = false;
                foreach (LightEdge edge in edges)
                {
                    float a = edge.DepthOn(pose, leftLane, scale), b = edge.DepthOn(pose, rightLane, scale);
                    if (float.IsInfinity(a) || float.IsInfinity(b) || a > 200f || b > 200f) { nearEdge = true; break; }
                    pose.GetLaneRay(leftLane, out float lsx, out float lsz, out float lrx, out float lrz);
                    pose.GetLaneRay(rightLane, out float rsx, out float rsz, out float rrx, out float rrz);
                    float ax = lsx + lrx * a, az = lsz + lrz * a, bx = rsx + rrx * b, bz = rsz + rrz * b;
                    float side = (bx - ax) * (pz - az) - (bz - az) * (px - ax);
                    float distance = side / (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                    if (Math.Abs(distance) < 0.01f) nearEdge = true;
                    if (distance > 0f) { lit = edge.Lit; if (lit) resumed++; }
                }
                bool sampled = LightReachesByRule(pose, map, lane, depth, out bool nearRule);
                if (nearEdge || nearRule) continue;
                drawn++;
                if (lit != sampled) drawnMismatches++;
            }
        }
        Console.WriteLine($"Light over walls: {compared} samples, {dark} dark; {drawn} drawn points, {resumed} past a resumed edge, {drawnMismatches} differ.");
        Check(compared > 10000 && dark > 2000 && resumed > 500, "random scenes cover lit, dark and resumed ground");
        // Where the end of one shadow crosses another wall's face inside a strip, that strip is off by less than its width.
        Check(drawnMismatches <= drawn / 500, "the drawn light over walls matches the sampled light");
    }

    static bool BlockerBoundsContainEverySampleRay(BeamPose pose, HashSet<(int, int)> candidates)
    {
        foreach ((int x, int z) in candidates)
        {
            if (!pose.TryGetLane(x, z, out float lane, out _)) continue;
            if (!pose.GetSampleRay(x, z, lane, out float rayX, out float rayZ,
                out float rayLength, out float offsetX, out float offsetZ)) return false;
            bool allTouchedCellsAreRelevant = true;
            BeamGrid.Trace(0, 0, rayX, rayZ, rayLength, (cellX, cellZ) =>
            {
                if ((cellX != 0 || cellZ != 0) && !pose.IsPotentialBlockerCell(cellX, cellZ))
                    allTouchedCellsAreRelevant = false;
                return true;
            }, out _, out _, offsetX, offsetZ);
            if (!allTouchedCellsAreRelevant) return false;
        }
        return true;
    }

    static void Main()
    {
        int x, z;
        var clear = new HashSet<(int, int)>();
        Check(Math.Abs(Trace(0f, 1f, 5f, clear, out x, out z) - 5f) < 0.001f && x == 0 && z == 5,
            "north range and last traversed cell");
        Check(Math.Abs(Trace(1f, 0f, 5f, clear, out x, out z) - 5f) < 0.001f && x == 5 && z == 0,
            "east range and last traversed cell");
        var wall = new HashSet<(int, int)> { (0, 2) };
        Check(Math.Abs(Trace(0f, 1f, 5f, wall, out x, out z) - 1.5f) < 0.001f && z == 1,
            "wall clips at near face");
        float diagonal = (float)(1.0 / Math.Sqrt(2));
        var cornerWall = new HashSet<(int, int)> { (1, 0) };
        Check(Math.Abs(Trace(diagonal, diagonal, 5f, cornerWall, out x, out z) - (float)Math.Sqrt(0.5)) < 0.001f,
            "supercover blocks corner grazing");
        Check(Math.Abs(Trace(diagonal, diagonal, 5f, clear, out x, out z) - 5f) < 0.001f && x == 4 && z == 4,
            "clear diagonal traverses corners");
        float clipped = BeamGrid.Trace(0, 0, 1f, 0f, 5f, (cx, cz) => cx < 1,
            out x, out z, 0.27f, -0.1f);
        Check(Math.Abs(clipped - 0.23f) < 0.0001f && x == 0, "off-center aperture ray stops at the wall face");
        const float aimRange = 60f;
        const float capDepth = 2f;
        float visualLimit = BeamGrid.VisualRayLimit(aimRange, capDepth, 0.5f);
        float quarterLimit = BeamGrid.VisualRayLimit(aimRange, capDepth, 0.25f);
        Check(visualLimit == 62f && quarterLimit > aimRange && quarterLimit < visualLimit &&
              quarterLimit == BeamGrid.VisualRayLimit(aimRange, capDepth, 0.75f) &&
              BeamGrid.VisualRayLimit(aimRange, capDepth, 0f) == aimRange &&
              BeamGrid.VisualRayLimit(aimRange, capDepth, 1f) == aimRange,
            "rounded cap extends furthest at center and tapers symmetrically to the sides");
        float midpointV = BeamGrid.GradientV(aimRange, visualLimit, 30f);
        float focusV = BeamGrid.GradientV(aimRange, visualLimit, aimRange);
        float capMidpointV = BeamGrid.GradientV(aimRange, visualLimit, 61f);
        float endV = BeamGrid.GradientV(aimRange, visualLimit, visualLimit);
        const float narrowDiameter = 2f;
        const float wideDiameter = 6f;
        float narrowMid = BeamGrid.GradientAlpha(0.5f, midpointV, narrowDiameter);
        float wideMid = BeamGrid.GradientAlpha(0.5f, midpointV, wideDiameter);
        float narrowFocus = BeamGrid.GradientAlpha(0.5f, focusV, narrowDiameter);
        float wideFocus = BeamGrid.GradientAlpha(0.5f, focusV, wideDiameter);
        Check(narrowMid > wideMid && narrowFocus > wideFocus && wideMid > wideFocus && wideFocus == 0.25f,
            "a wider beam fades while keeping a visible center at maximum range");
        float localWidthFocus = BeamGrid.GradientAlpha(0.5f, focusV, wideDiameter * 0.5f);
        Check(Math.Abs(wideMid / 0.75f - localWidthFocus / 0.5f) < 0.001f,
            "equal local diameters receive the same spread attenuation");
        float shortFocusV = BeamGrid.GradientV(30f, 33f, 30f);
        Check(BeamGrid.GradientAlpha(0.5f, shortFocusV, wideDiameter) == wideFocus,
            "equal aim diameters have the same focus brightness at different ranges");
        Check(BeamGrid.GradientAlpha(0.5f, 0f, wideDiameter) > 0f &&
              BeamGrid.GradientAlpha(0.5f, focusV * 0.2f, narrowDiameter) <= 0.9f,
            "the overlay is visible at the lens and does not increase its peak brightness");
        Check(BeamGrid.GradientAlpha(0f, midpointV, wideDiameter) == 0f &&
              BeamGrid.GradientAlpha(1f, midpointV, wideDiameter) == 0f &&
              BeamGrid.GradientAlpha(0.25f, midpointV, wideDiameter) < wideMid,
            "gradient fades lateral edges");
        Check(BeamGrid.GradientAlpha(0.5f, capMidpointV, wideDiameter) == wideFocus * 0.5f &&
              BeamGrid.GradientAlpha(0.5f, endV, wideDiameter) == 0f,
            "cap fades to transparent after the aim point");
        float[] ranges = { 5f, 10f, 30f, 60f };
        float[] angles = { 24f, 22.620f, 7.628f, 3.818f };
        for (int i = 0; i < ranges.Length; i++)
        {
            float angle = BeamGrid.HalfAngle(ranges[i], 4f) * 2f;
            Check(Math.Abs(angle - angles[i]) < 0.01f, "default zoom at " + ranges[i]);
        }
        float slope = (float)Math.Tan(BeamGrid.HalfAngle(60f, 4f) * Math.PI / 180f);
        Check(Math.Abs(2f * 30f * slope - 2f) < 0.001f, "wall receives the existing focus at 30 tiles");
        var door = new HashSet<(int, int)> { (0, 59) };
        Trace(0f, 1f, 60f, door, out x, out z);
        Check(z == 58, "closed door blocks center line");
        door.Clear();
        Trace(0f, 1f, 60f, door, out x, out z);
        Check(z == 60, "opening door restores range, including tile 60");
        var capWall = new HashSet<(int, int)> { (0, 61) };
        float clippedCap = Trace(0f, 1f, visualLimit, capWall, out x, out z);
        Check(clippedCap == 60.5f && z == 60 &&
              BeamGrid.GradientV(aimRange, visualLimit, clippedCap) > focusV &&
              BeamGrid.GradientV(aimRange, visualLimit, clippedCap) < endV,
            "wall just beyond aim clips the visual cap at its near face");
        Trace(0f, 1f, visualLimit, clear, out x, out z);
        Check(z == 62, "only the visual ray extends beyond tile 60");
        Check(BeamGrid.HalfAngle(30f, 2f) < BeamGrid.HalfAngle(30f, 6f),
            "diameter changes footprint");
        var clip30 = new HashSet<(int, int)> { (0, 30) };
        Check(Math.Abs(Trace(0f, 1f, 60f, clip30, out x, out z) - 29.5f) < 0.001f,
            "range 60 beam clips at wall 30");

        var pose = new BeamPose(0, 0, 0f, 60f, 4f);
        Check(TryGetSampleRay(pose, 0, 60, out float centerLane, out float centerDepth,
                  out float centerRayX, out float centerRayZ, out float centerRayLength,
                  out float centerOffsetX, out float centerOffsetZ) &&
              Math.Abs(centerLane) < 0.0001f && Math.Abs(centerDepth - pose.BodyLength) < 0.001f &&
              Math.Abs(centerRayLength - pose.BodyLength) < 0.001f && centerRayX == 0f && centerRayZ == 1f,
            "finite lens samples the central ray to the 60-cell focus");
        Check(!TryGetSampleRay(pose, 0, 61, out _, out _, out _, out _, out _, out _, out _) &&
              !TryGetSampleRay(pose, 1, 60, out _, out _, out _, out _, out _, out _, out _),
            "ground coverage stops at the radial aim range");
        Check(TryGetSampleRay(pose, 1, 30, out float midLane, out _, out _, out _, out _, out _, out _) &&
              Math.Abs(midLane) < 1f &&
              !TryGetSampleRay(pose, 2, 30, out _, out _, out _, out _, out _, out _, out _),
            "finite aperture contains the near edge and excludes cells outside its lane");
        Check(Math.Abs(pose.WidthAtDepth(pose.BodyLength) - 4f) < 0.001f,
            "default focus width remains four cells");

        var northBlocker = new HashSet<(int, int)> { (0, 2) };
        float lensWallDistance = BeamGrid.Trace(0, 0, centerRayX, centerRayZ, centerRayLength,
            (cx, cz) => !northBlocker.Contains((cx, cz)), out x, out z,
            centerOffsetX, centerOffsetZ);
        Check(Math.Abs(lensWallDistance - (1.5f - BeamPose.LensForward)) < 0.001f && z == 1,
            "cell-center illumination stops at a blocker face from the lens offset");
        northBlocker.Clear();
        float clearLensDistance = BeamGrid.Trace(0, 0, centerRayX, centerRayZ, centerRayLength,
            (cx, cz) => true, out x, out z, centerOffsetX, centerOffsetZ);
        Check(Math.Abs(clearLensDistance - centerRayLength) < 0.001f && z == 60,
            "an open door or clear lane transmits through the target center");

        var diagonalPose = new BeamPose(0, 0, 45f, 60f, 4f);
        Check(TryGetSampleRay(diagonalPose, 2, 2, out float diagonalLane, out _,
                  out float diagonalRayX, out float diagonalRayZ, out float diagonalRayLength,
                  out float diagonalOffsetX, out float diagonalOffsetZ) && Math.Abs(diagonalLane) < 0.0001f,
            "fractional heading uses the same central lane geometry");
        var grazingWall = new HashSet<(int, int)> { (1, 0) };
        float diagonalWallDistance = BeamGrid.Trace(0, 0, diagonalRayX, diagonalRayZ, diagonalRayLength,
            (cx, cz) => !grazingWall.Contains((cx, cz)), out x, out z,
            diagonalOffsetX, diagonalOffsetZ);
        Check(diagonalWallDistance < diagonalRayLength && z == 0,
            "supercover sampling blocks diagonal corner grazing from the finite lens");
        float mapEdgeDistance = BeamGrid.Trace(0, 0, -1f, 0f, 5f,
            (cx, cz) => cx >= 0 && cz >= 0, out x, out z, -BeamPose.LensForward, 0f);
        Check(Math.Abs(mapEdgeDistance - (0.5f - BeamPose.LensForward)) < 0.001f && x == 0,
            "lens-offset tracing clips at the map edge");

        var narrowPose = new BeamPose(0, 0, 0f, 60f, 2f);
        var widePose = new BeamPose(0, 0, 0f, 60f, 6f);
        byte focusCenter = BeamLightField.IntensityAt(pose, 0f, pose.BodyLength);
        byte narrowCenter = BeamLightField.IntensityAt(narrowPose, 0f, narrowPose.BodyLength);
        byte wideCenter = BeamLightField.IntensityAt(widePose, 0f, widePose.BodyLength);
        byte edge = BeamLightField.IntensityAt(pose, 1f, pose.BodyLength);
        Check(focusCenter == 36 && narrowCenter >= focusCenter && focusCenter >= wideCenter,
            "default focus is calibrated to raw RGB 36 and narrower beams are no darker");
        Check(edge > 0 && edge < focusCenter,
            "the physical beam edge retains nonzero light intensity");

        float[] blockerDiameters = { 2f, 4f, 6f };
        float[] blockerHeadings = { 0f, 22.5f, 45f, 67.5f, 90f, 135f, 225f, 315f };
        float[] blockerRanges = { 5f, 30f, 60f };
        for (int h = 0; h < blockerHeadings.Length; h++)
        for (int r = 0; r < blockerRanges.Length; r++)
        for (int d = 0; d < blockerDiameters.Length; d++)
        {
            var blockerPose = new BeamPose(0, 0, blockerHeadings[h], blockerRanges[r], blockerDiameters[d]);
            HashSet<(int, int)> candidates = CoveredCells(blockerPose);
            Check(BlockerBoundsContainEverySampleRay(blockerPose, candidates),
                "renderer clipping bound contains every sampled ray at heading " + blockerHeadings[h] +
                ", range " + blockerRanges[r] + ", diameter " + blockerDiameters[d]);
        }

        var convergentPose = new BeamPose(30, 30, 0f, 0.28f, 2f);
        convergentPose.GetLaneRay(0.5f, out float convergentOffsetX, out _,
            out float convergentRayX, out _);
        float convergentLimit = BeamGrid.VisualRayLimit(convergentPose.BodyLength, convergentPose.CapDepth, 0.75f);
        float convergentTipX = convergentPose.OriginX + 0.5f + convergentOffsetX + convergentRayX * convergentLimit;
        float oldSectorRadius = (convergentPose.Range + convergentPose.CapDepth) /
            (float)Math.Cos(convergentPose.HalfAngle * Math.PI / 180.0);
        float oldSectorHalfSpan = oldSectorRadius * (float)Math.Sin(convergentPose.HalfAngle * Math.PI / 180.0);
        Check(convergentPose.Spread < 0f && convergentTipX < convergentPose.OriginX + 0.5f - oldSectorHalfSpan &&
              VisualBoundsContainRenderedLanes(convergentPose, 200),
            "negative-spread rounded cap crosses beyond the old angular sector but stays in visual bounds");

        var westEdgePose = new BeamPose(0, 20, 270f, 60f, 4f);
        westEdgePose.GetVisualBounds(out float westMinX, out _, out _, out _);
        Check(westMinX < 0f && MapEdgeClipsInsideVisualBounds(westEdgePose, 80, 80),
            "visual bounds flag an outward beam and contain its map-edge clipping point");

        var visualRandom = new Random(0x5EA2C);
        for (int i = 0; i < 120; i++)
        {
            int originX = visualRandom.Next(0, 81);
            int originZ = visualRandom.Next(0, 81);
            float heading = (float)(visualRandom.NextDouble() * 360.0);
            float range = i % 4 == 0
                ? 0.275f + (float)visualRandom.NextDouble() * 0.65f
                : 1f + (float)visualRandom.NextDouble() * 59f;
            float diameter = 2f + (float)visualRandom.NextDouble() * 4f;
            var visualPose = new BeamPose(originX, originZ, heading, range, diameter);
            Check(VisualBoundsContainRenderedLanes(visualPose, 100),
                "seeded visual bounds contain sampled lane mesh for pose " + i);
        }

        RunShadowGeometryTests();
        RunCoverSearchTests();
        RunShadowLengthTests();
        RunCrossingShadowTests();
        RunLightOverWallTests();
        RunShadowCandidateIndexTests();

        if (failures != 0) Environment.Exit(1);
        Console.WriteLine("Geometry checks passed.");
    }
}
