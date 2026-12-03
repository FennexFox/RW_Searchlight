[CmdletBinding()]
param(
    [string]$RimWorldPath = $env:RIMWORLD_DIR,
    [string]$HarmonyPath,
    [string]$ModPath,
    [ValidatePattern('^[A-Za-z0-9_-]{1,64}$')][string]$Seed = 'SearchlightPawnCrossings',
    [ValidateRange(1, 100)][int]$Count = 10,
    [ValidateRange(1, 100000)][int]$WarmupTicks = 600,
    [ValidateRange(10, 1000000)][int]$SampleTicks = 2400,
    [ValidateRange(60, 7200)][int]$TimeoutSeconds = 7200,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'

if (!$RimWorldPath) { $RimWorldPath = Join-Path $PSScriptRoot '../../../..' }
# The harness source always comes from this worktree; ModPath selects the package and DLL under test.
if (!$ModPath) { $ModPath = Join-Path $PSScriptRoot '../..' }
$game = (Resolve-Path -LiteralPath $RimWorldPath).Path
$mod = (Resolve-Path -LiteralPath $ModPath).Path
$version = Get-Content -LiteralPath (Join-Path $game 'Version.txt') -TotalCount 1
if ($version -notmatch '^(1\.[67])\.') { throw "Expected RimWorld 1.6 or 1.7, found $version" }
$gameVersion = $Matches[1]
$assembly = Join-Path $mod "$gameVersion/Assemblies/DirectedSearchlights.dll"
if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) { throw "Matching Searchlight assembly missing: $assembly" }
. (Join-Path $PSScriptRoot '../RunnerModStaging.ps1')
$expectedMvid = Get-AssemblyMvid $assembly
$workloads = @('CrossingStationary', 'CrossingRotating', 'CrossingTracking')
# Each isolated process starts at repeat 1, so the harness uses this fixed mode order on all five launches.
$fixedModeOrder = 'LegacyEndpoint, PreciseField'

if ($DryRun) {
    for ($run = 1; $run -le 5; $run++) {
        [pscustomobject]@{
            Run = $run
            GameVersion = $version
            Seed = $Seed
            Lamps = $Count
            WarmupTicks = $WarmupTicks
            SampleTicks = $SampleTicks
            RepeatsPerProcess = 1
            Workloads = $workloads -join ','
            ModeOrder = $fixedModeOrder
            ModPath = $mod
            AssemblyMvid = $expectedMvid
            LaunchesGame = $false
        }
    }
    return
}

$runner = Join-Path $PSScriptRoot 'Run-LightingPerformance.ps1'
$runResults = [Collections.Generic.List[object]]::new()
$failures = [Collections.Generic.List[string]]::new()
for ($run = 1; $run -le 5; $run++) {
    Write-Host "Run $run/5: seed=$Seed; lamps=$Count; warmup=$WarmupTicks; sample=$SampleTicks; workloads=$($workloads -join ','); mode order=$fixedModeOrder"
    $capture = Join-Path $env:TEMP ("SearchlightCrossings-$run-" + [guid]::NewGuid().ToString('N') + '.log')
    $arguments = @{
        RimWorldPath = $game
        ModPath = $mod
        Seed = $Seed
        WarmupTicks = $WarmupTicks
        SampleTicks = $SampleTicks
        Repeats = 1
        Counts = [string]$Count
        Workloads = $workloads -join ','
        TimeoutSeconds = $TimeoutSeconds
    }
    if ($HarmonyPath) { $arguments.HarmonyPath = $HarmonyPath }

    $invocationError = $null
    try {
        & $runner @arguments *>&1 | Tee-Object -FilePath $capture | Out-Host
    }
    catch {
        $invocationError = $_.Exception.Message
        Write-Host "Runner error: $invocationError"
    }

    $outputLines = if (Test-Path -LiteralPath $capture -PathType Leaf) { @(Get-Content -LiteralPath $capture) } else { @() }
    $profileMatches = @($outputLines | ForEach-Object {
        if ($_ -match '^Profile:\s*(.+)$') { $Matches[1].Trim() }
    } | Where-Object { $_ })
    $resultMatches = @($outputLines | ForEach-Object {
        if ($_ -match '^Result:\s*(.+)$') { $Matches[1].Trim() }
    } | Where-Object { $_ })
    $profile = if ($profileMatches.Count -eq 1) { $profileMatches[0] } else { $null }
    $expectedResultPath = if ($profile) { [IO.Path]::GetFullPath((Join-Path $profile 'lighting-performance.txt')) } else { $null }
    $reportedResultPath = if ($resultMatches.Count -eq 1) { [IO.Path]::GetFullPath($resultMatches[0]) } else { $null }
    $result = if ($reportedResultPath) { $reportedResultPath } else { $expectedResultPath }
    $pass = $false
    $reason = $invocationError

    if (!$profile) { $reason = 'The harness runner did not report exactly one isolated profile.' }
    elseif (!$reportedResultPath -or ![string]::Equals($reportedResultPath, $expectedResultPath, [StringComparison]::OrdinalIgnoreCase)) {
        $reason = 'The harness runner did not report the expected exact result path.'
    }
    elseif (!(Test-Path -LiteralPath $result -PathType Leaf)) { $reason = "The result file is missing: $result" }
    else {
        $resultLines = @(Get-Content -LiteralPath $result)
        $nonEmpty = @($resultLines | Where-Object { ![string]::IsNullOrWhiteSpace($_) })
        $sampleLines = @($resultLines | Where-Object { $_ -match '\ssample; ' })
        $header = @($resultLines | Where-Object { $_ -match '\sharness-created; ' })
        $baseline = @($resultLines | Where-Object { $_ -match '\sbaseline-save; ' })
        $validRows = 0
        foreach ($line in $sampleLines) {
            if ($line -notmatch '\ssample;\s*(.*)$') { continue }
            $fields = @{}
            foreach ($field in $Matches[1].Split(';')) {
                $pair = $field.Trim().Split('=', 2)
                if ($pair.Count -eq 2) { $fields[$pair[0]] = $pair[1] }
            }
            if ($fields.lamps -eq [string]$Count -and $fields.repeat -eq '1' -and
                $fields.ticks -eq [string]$SampleTicks -and $fields.mode -in @('LegacyEndpoint', 'PreciseField') -and
                $fields.workload -in $workloads -and [int]$fields.pawnCrossingMoves -gt 0 -and
                [int]$fields.movingPawns -eq $Count) { $validRows++ }
        }

        $headerMatches = $header.Count -eq 1 -and
            $header[0] -match ('assemblyMvid=' + [regex]::Escape($expectedMvid)) -and
            $header[0] -match ('warmupTicks=' + $WarmupTicks + '(?:;|$)') -and
            $header[0] -match ('sampleTicks=' + $SampleTicks + '(?:;|$)') -and
            $header[0] -match 'repeats=1(?:;|$)' -and
            $header[0] -match ('counts=' + $Count + '(?:;|$)') -and
            $header[0] -match ('workloads=' + [regex]::Escape($workloads -join ','))
        $seedMatches = $baseline.Count -eq 1 -and
            $baseline[0] -match ('worldSeed=' + [regex]::Escape($Seed) + '(?:;|$)')
        $terminalPass = $nonEmpty.Count -gt 0 -and $nonEmpty[-1] -match '^\S+\s+PASS;'
        $hasFailure = @($resultLines | Where-Object { $_ -match '(?:^|\s)FAIL;' }).Count -gt 0

        if ($invocationError) { $reason = $invocationError }
        elseif ($hasFailure) { $reason = 'The result contains a FAIL record.' }
        elseif (!$terminalPass) { $reason = 'The result does not end in terminal PASS.' }
        elseif (!$headerMatches) { $reason = 'The harness configuration or loaded assembly MVID did not match the requested run.' }
        elseif (!$seedMatches) { $reason = 'The generated world seed did not match the requested seed.' }
        elseif ($sampleLines.Count -ne 6 -or $validRows -ne 6) { $reason = "Expected six valid crossing samples; found $($sampleLines.Count) records and $validRows valid rows." }
        else { $pass = $true; $reason = 'PASS; all six crossing samples and assembly/configuration checks verified.' }
    }

    if ($pass) { Write-Host "Verified PASS: $reason" }
    else {
        Write-Host "FAILED: $reason"
        $failures.Add("Run ${run}: $reason")
    }
    Write-Host "Profile: $(if ($profile) { $profile } else { 'unavailable' })"
    Write-Host "Result: $(if ($result) { $result } else { 'unavailable' })"
    Write-Host "Runner log: $capture"

    $runResults.Add([pscustomobject]@{
        Run = $run
        Passed = $pass
        Seed = $Seed
        Lamps = $Count
        WarmupTicks = $WarmupTicks
        SampleTicks = $SampleTicks
        ModeOrder = $fixedModeOrder
        Profile = $profile
        Result = $result
        RunnerLog = $capture
        AssemblyMvid = $expectedMvid
        Status = $reason
    })
}

$runResults
if ($failures.Count -gt 0) { throw "One or more crossing runs failed verification: $($failures -join ' | ')" }
