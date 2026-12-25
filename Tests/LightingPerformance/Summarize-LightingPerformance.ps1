[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ResultPath,
    [switch]$EnforceGate
)
$ErrorActionPreference = 'Stop'
# Added whole-tick time allowed for ten switched-on lamps over the same lamps switched off.
# A 60 TPS tick has 16.67 ms, so these are about 0.6% and 1.2% of it.
$medianLimitMs = 0.10
$p95LimitMs = 0.20
$resultLines = @(Get-Content -LiteralPath $ResultPath)
$rows = foreach ($line in $resultLines) {
    if ($line -notmatch ' sample; (.*)$') { continue }
    $data = @{}
    foreach ($field in $Matches[1].Split(';')) {
        $key,$value = $field.Trim().Split('=',2)
        $data[$key] = $value
    }
    [pscustomobject]@{
        Lamps = [int]$data.lamps
        Workload = $data.workload
        Mode = $data.mode
        Repeat = [int]$data.repeat
        PawnCount = if ($data.ContainsKey('pawnCount')) { [int]$data.pawnCount } else { 0 }
        ReceiverCount = if ($data.ContainsKey('receivers')) { [int]$data.receivers } else { 0 }
        BlockerCount = if ($data.ContainsKey('blockers')) { [int]$data.blockers } else { 0 }
        OpticsProfile = if ($data.ContainsKey('opticsProfile')) { $data.opticsProfile } else { 'disabled' }
        OpticsFields = $data
        Ticks = [int]$data.ticks
        Median = [double]::Parse($data.medianMs.Replace(',','.'), [cultureinfo]::InvariantCulture)
        P95 = [double]::Parse($data.p95Ms.Replace(',','.'), [cultureinfo]::InvariantCulture)
        PawnMoves = if ($data.ContainsKey('pawnCrossingMoves')) { [int]$data.pawnCrossingMoves } else { 0 }
        MovingPawns = if ($data.ContainsKey('movingPawns')) { [int]$data.movingPawns } else { 0 }
        ShadowRebuildsPerMove = if ($data.ContainsKey('shadowInvalidationRebuildsPerMove') -and $data.shadowInvalidationRebuildsPerMove -notin @('unsupported','unavailable')) {
            [double]::Parse($data.shadowInvalidationRebuildsPerMove.Replace(',','.'), [cultureinfo]::InvariantCulture)
        } else { $null }
        ShadowAffectedLampsPerMove = if ($data.ContainsKey('shadowAffectedLampsPerMove') -and $data.shadowAffectedLampsPerMove -notin @('unsupported','unavailable')) {
            [double]::Parse($data.shadowAffectedLampsPerMove.Replace(',','.'), [cultureinfo]::InvariantCulture)
        } else { $null }
        MeshPoseRebuildsPerMove = if ($data.ContainsKey('meshPoseRebuildsPerMove') -and $data.meshPoseRebuildsPerMove -notin @('unsupported','unavailable')) {
            [double]::Parse($data.meshPoseRebuildsPerMove.Replace(',','.'), [cultureinfo]::InvariantCulture)
        } else { $null }
    }
}
function Get-Median([double[]]$Samples) {
    $sorted = @($Samples | Sort-Object)
    $middle = [int][Math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2) { return $sorted[$middle] }
    return ($sorted[$middle - 1] + $sorted[$middle]) / 2
}
$pairs = foreach ($group in ($rows | Group-Object Lamps,Workload,PawnCount,Repeat)) {
    $off = @($group.Group | Where-Object Mode -eq 'LampsOff')
    $on = @($group.Group | Where-Object Mode -eq 'LampsOn')
    if ($off.Count -ne 1 -or $on.Count -ne 1 -or
        $off[0].Ticks -ne $on[0].Ticks -or $off[0].Median -le 0 -or $off[0].P95 -le 0) {
        throw "Incomplete or invalid measurement pair: $($group.Name)"
    }
    # Switched-off lamps against the same workload and repeat with no lamps. Both
    # conditions are the same scene at zero lamps, so both samples count.
    $noLamps = @($rows | Where-Object { $off[0].Lamps -gt 0 -and $_.Lamps -eq 0 -and $_.Workload -eq $off[0].Workload -and
        $_.PawnCount -eq $off[0].PawnCount -and $_.Repeat -eq $off[0].Repeat })
    [pscustomobject]@{
        Lamps = $off[0].Lamps
        Workload = $off[0].Workload
        PawnCount = $off[0].PawnCount
        ReceiverCount = $off[0].ReceiverCount
        BlockerCount = $off[0].BlockerCount
        Ticks = $off[0].Ticks
        MedianDeltaMs = $on[0].Median - $off[0].Median
        P95DeltaMs = $on[0].P95 - $off[0].P95
        MedianDelta = 100 * ($on[0].Median / $off[0].Median - 1)
        P95Delta = 100 * ($on[0].P95 / $off[0].P95 - 1)
        OffMedianDeltaMs = if ($noLamps.Count) { $off[0].Median - (Get-Median $noLamps.Median) } else { $null }
        OffP95DeltaMs = if ($noLamps.Count) { $off[0].P95 - (Get-Median $noLamps.P95) } else { $null }
    }
}
if (!$pairs) { throw "No paired tick samples in $ResultPath" }
$summary = foreach ($group in ($pairs | Group-Object Lamps,Workload,PawnCount)) {
    $medianMs = Get-Median $group.Group.MedianDeltaMs
    $p95Ms = Get-Median $group.Group.P95DeltaMs
    $offRows = @($group.Group | Where-Object { $null -ne $_.OffMedianDeltaMs })
    [pscustomobject]@{
        Lamps = $group.Group[0].Lamps
        Workload = $group.Group[0].Workload
        PawnCount = $group.Group[0].PawnCount
        ReceiverCount = $group.Group[0].ReceiverCount
        BlockerCount = $group.Group[0].BlockerCount
        Repeats = $group.Count
        MinimumTicks = ($group.Group.Ticks | Measure-Object -Minimum).Minimum
        MedianDeltaMs = [Math]::Round($medianMs,4)
        P95DeltaMs = [Math]::Round($p95Ms,4)
        WithinBudget = $medianMs -lt $medianLimitMs -and $p95Ms -lt $p95LimitMs
        MedianDeltaPercent = [Math]::Round((Get-Median $group.Group.MedianDelta),2)
        P95DeltaPercent = [Math]::Round((Get-Median $group.Group.P95Delta),2)
        OffVsNoLampsMedianMs = if ($offRows.Count) { [Math]::Round((Get-Median $offRows.OffMedianDeltaMs),4) } else { $null }
        OffVsNoLampsP95Ms = if ($offRows.Count) { [Math]::Round((Get-Median $offRows.OffP95DeltaMs),4) } else { $null }
    }
}
# Explicit columns: the default table stops at ten and rounds to two decimals.
$summaryColumns = @('Lamps','Workload','PawnCount','ReceiverCount','BlockerCount','Repeats',
    @{ Name = 'MinimumTicks'; Expression = { [int]$_.MinimumTicks } }
    @{ Name = 'MedianDeltaMs'; Expression = { $_.MedianDeltaMs }; FormatString = '0.0000' }
    @{ Name = 'P95DeltaMs'; Expression = { $_.P95DeltaMs }; FormatString = '0.0000' }
    'WithinBudget','MedianDeltaPercent','P95DeltaPercent'
    @{ Name = 'OffVsNoLampsMedianMs'; Expression = { $_.OffVsNoLampsMedianMs }; FormatString = '0.0000' }
    @{ Name = 'OffVsNoLampsP95Ms'; Expression = { $_.OffVsNoLampsP95Ms }; FormatString = '0.0000' })
$summary | Sort-Object Lamps,Workload | Format-Table -Property $summaryColumns -AutoSize |
    Out-String -Width 240 | Write-Output
# Lists every property, so no column is dropped, and keeps the precision the values were rounded to.
function Format-FullTable($Rows) {
    $columns = foreach ($name in $Rows[0].PSObject.Properties.Name) {
        @{ Name = $name; Expression = { [string]$_.$name }.GetNewClosure(); Alignment = 'Right' }
    }
    return $Rows | Format-Table -Property $columns -AutoSize | Out-String -Width 320
}
function Get-OpticsMedian($Rows, [string]$FieldName) {
    $values = @()
    foreach ($row in $Rows) {
        if (!$row.OpticsFields.ContainsKey($FieldName)) { continue }
        $raw = [string]$row.OpticsFields[$FieldName]
        if ($raw -match '^-?\d+(?:\.\d+)?$') {
            $values += [double]::Parse($raw.Replace(',','.'), [cultureinfo]::InvariantCulture)
        }
    }
    if ($values.Count -eq 0) { return 'unsupported' }
    return [Math]::Round((Get-Median ([double[]]$values)), 3)
}
function Get-OpticsStageMs($Rows, [string]$StageName) {
    $frequency = 0.0
    if ($Rows.Count -gt 0 -and $Rows[0].OpticsFields.ContainsKey('stopwatchFrequency')) {
        $frequency = [double]::Parse([string]$Rows[0].OpticsFields.stopwatchFrequency, [cultureinfo]::InvariantCulture)
    }
    if ($frequency -le 0) { return 'unsupported' }
    $ticks = Get-OpticsMedian $Rows ("opticsStage_{0}InclusiveTicks" -f $StageName)
    if ($ticks -eq 'unsupported') { return $ticks }
    return [Math]::Round(([double]$ticks * 1000.0 / $frequency), 5)
}
$opticsSummary = foreach ($group in ($rows | Where-Object OpticsProfile -eq 'enabled' | Group-Object Lamps,Workload,Mode,PawnCount)) {
    [pscustomobject]@{
        Lamps = $group.Group[0].Lamps
        Workload = $group.Group[0].Workload
        Mode = $group.Group[0].Mode
        PawnCount = $group.Group[0].PawnCount
        Receivers = $group.Group[0].ReceiverCount
        Blockers = $group.Group[0].BlockerCount
        ShadowCoverCandidates = Get-OpticsMedian $group.Group 'opticsCounter_ShadowCoverCandidates'
        ShadowIntersectionTests = Get-OpticsMedian $group.Group 'opticsCounter_ShadowIntersectionTests'
        PawnCandidates = Get-OpticsMedian $group.Group 'opticsCounter_PawnCandidates'
        ReceiverSampleTests = Get-OpticsMedian $group.Group 'opticsCounter_ReceiverSampleTests'
        RayCellTests = Get-OpticsMedian $group.Group 'opticsCounter_RayCellTests'
        MeshUploads = Get-OpticsMedian $group.Group 'opticsCounter_MeshUploads'
        ShadowCaptureMs = Get-OpticsStageMs $group.Group 'ShadowCapture'
        SampleLightMs = Get-OpticsStageMs $group.Group 'SampleLight'
        MeshUploadMs = Get-OpticsStageMs $group.Group 'MeshUpload'
    }
}
if ($opticsSummary) {
    Write-Output 'Optics profiler medians (all counters and all stage call/tick fields remain in each sample record):'
    Write-Output (Format-FullTable @($opticsSummary | Sort-Object Lamps,Workload,Mode))
}
$crossingSummary = foreach ($group in ($rows | Where-Object Workload -like 'Crossing*' | Group-Object Lamps,Workload,Mode)) {
    $rates = @($group.Group | Where-Object { $null -ne $_.ShadowRebuildsPerMove } | ForEach-Object { $_.ShadowRebuildsPerMove })
    $affectedRates = @($group.Group | Where-Object { $null -ne $_.ShadowAffectedLampsPerMove } | ForEach-Object { $_.ShadowAffectedLampsPerMove })
    $meshRates = @($group.Group | Where-Object { $null -ne $_.MeshPoseRebuildsPerMove } | ForEach-Object { $_.MeshPoseRebuildsPerMove })
    [pscustomobject]@{
        Lamps = $group.Group[0].Lamps
        Workload = $group.Group[0].Workload
        Mode = $group.Group[0].Mode
        Repeats = $group.Count
        MedianTickMs = [Math]::Round((Get-Median ([double[]]@($group.Group | ForEach-Object Median))),5)
        P95TickMs = [Math]::Round((Get-Median ([double[]]@($group.Group | ForEach-Object P95))),5)
        PawnMovesPerRun = [Math]::Round((Get-Median ([double[]]@($group.Group | ForEach-Object PawnMoves))),0)
        MovingPawnsPerRun = [Math]::Round((Get-Median ([double[]]@($group.Group | ForEach-Object MovingPawns))),0)
        RebuiltLampsPerMove = if ($rates.Count -eq 0) { 'unsupported' } else { [Math]::Round((Get-Median ([double[]]$rates)),5) }
        AffectedLampsPerMove = if ($affectedRates.Count -eq 0) { 'unsupported' } else { [Math]::Round((Get-Median ([double[]]$affectedRates)),5) }
        MeshPoseRebuildsPerMove = if ($meshRates.Count -eq 0) { 'unsupported' } else { [Math]::Round((Get-Median ([double[]]$meshRates)),5) }
    }
}
if ($crossingSummary) {
    Write-Output 'Pawn crossing timing and rebuild summary (medians across paired repeat samples):'
    Write-Output (Format-FullTable @($crossingSummary | Sort-Object Workload,Mode))
}
if ($EnforceGate) {
    $failureRecords = @($resultLines | Where-Object { $_ -match '(?:^|\s)FAIL;' })
    if ($failureRecords.Count -gt 0) {
        throw "Harness result contains FAIL; release gate cannot pass. See $ResultPath"
    }
    $nonEmptyLines = @($resultLines | Where-Object { ![string]::IsNullOrWhiteSpace($_) })
    if ($nonEmptyLines.Count -eq 0 -or $nonEmptyLines[-1] -notmatch '^\S+\s+PASS;') {
        throw "Harness result must end with terminal PASS; release gate cannot pass. See $ResultPath"
    }
    $valid = @($summary | Where-Object {
        $_.Lamps -eq 10 -and $_.Repeats -ge 3 -and $_.MinimumTicks -ge 3600 -and $_.WithinBudget
    })
    if (@('Static','Rotating','MovingTarget','ToggledDoor','TowerWalls' | Where-Object { $_ -notin $valid.Workload }).Count) {
        throw "Ten-lamp release gate failed or measurements are incomplete. See $ResultPath"
    }
}
