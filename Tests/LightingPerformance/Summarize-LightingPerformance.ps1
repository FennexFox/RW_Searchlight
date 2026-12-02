[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ResultPath,
    [switch]$EnforceGate
)
$ErrorActionPreference = 'Stop'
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
$pairs = foreach ($group in ($rows | Group-Object Lamps,Workload,Repeat)) {
    $legacy = @($group.Group | Where-Object Mode -eq 'LegacyEndpoint')
    $precise = @($group.Group | Where-Object Mode -eq 'PreciseField')
    if ($legacy.Count -ne 1 -or $precise.Count -ne 1 -or
        $legacy[0].Ticks -ne $precise[0].Ticks -or $legacy[0].Median -le 0 -or $legacy[0].P95 -le 0) {
        throw "Incomplete or invalid measurement pair: $($group.Name)"
    }
    [pscustomobject]@{
        Lamps = $legacy[0].Lamps
        Workload = $legacy[0].Workload
        Ticks = $legacy[0].Ticks
        MedianDelta = 100 * ($precise[0].Median / $legacy[0].Median - 1)
        P95Delta = 100 * ($precise[0].P95 / $legacy[0].P95 - 1)
    }
}
if (!$pairs) { throw "No paired tick samples in $ResultPath" }
$summary = foreach ($group in ($pairs | Group-Object Lamps,Workload)) {
    $median = Get-Median $group.Group.MedianDelta
    $p95 = Get-Median $group.Group.P95Delta
    [pscustomobject]@{
        Lamps = $group.Group[0].Lamps
        Workload = $group.Group[0].Workload
        Repeats = $group.Count
        MinimumTicks = ($group.Group.Ticks | Measure-Object -Minimum).Minimum
        MedianDeltaPercent = [Math]::Round($median,2)
        P95DeltaPercent = [Math]::Round($p95,2)
        WithinBudget = $median -lt 10 -and $p95 -lt 20
    }
}
$summary | Sort-Object Lamps,Workload | Format-Table | Out-String | Write-Output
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
    $crossingSummary | Sort-Object Workload,Mode | Format-Table | Out-String | Write-Output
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
    if (@('Static','Rotating','MovingTarget','ToggledDoor' | Where-Object { $_ -notin $valid.Workload }).Count) {
        throw "Ten-lamp release gate failed or measurements are incomplete. See $ResultPath"
    }
}
