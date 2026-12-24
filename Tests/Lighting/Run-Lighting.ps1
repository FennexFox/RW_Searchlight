[CmdletBinding()]
param(
    [ValidateSet('vanilla','ce')][string]$Case = 'vanilla',
    [switch]$Gameplay,
    [switch]$Lifecycle,
    [switch]$PatchFailure,
    [switch]$PawnShadows,
    # With -Gameplay, load this save from an earlier version instead of making a new one.
    [string]$EarlierSave,
    [ValidateRange(1, 3600)][int]$TimeoutSeconds = 240,
    [string]$RimWorldPath = $env:RIMWORLD_DIR
)
$ErrorActionPreference = 'Stop'
if (@($Gameplay, $Lifecycle, $PatchFailure, $PawnShadows | Where-Object { $_ }).Count -gt 1) {
    throw 'Gameplay, lifecycle, patch failure and pawn shadow fixtures run separately.'
}
if ($EarlierSave -and !$Gameplay) { throw '-EarlierSave needs -Gameplay.' }
if (!$RimWorldPath) { $RimWorldPath = Join-Path $PSScriptRoot '../../../..' }
$game = (Resolve-Path -LiteralPath $RimWorldPath).Path
$mod = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
. (Join-Path $PSScriptRoot '../RunnerModStaging.ps1')

$version = Get-Content -LiteralPath (Join-Path $game 'Version.txt') -TotalCount 1
if ($version -notmatch '^1\.7\.') { throw "Expected RimWorld 1.7, found $version" }
$gameVersion = '1.7'
$exe = Join-Path $game 'RimWorld.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Game executable missing: $exe" }
$expectedMvid = Get-AssemblyMvid (Join-Path $mod 'Assemblies/DirectedSearchlights.dll')

$fixtureId = [guid]::NewGuid().ToString('N')
$variant = if ($PawnShadows) { "$Case-pawn-shadows" } elseif ($Lifecycle) { "$Case-lifecycle" } elseif ($PatchFailure) { "$Case-patch-failure" } elseif ($Gameplay) { "$Case-gameplay" } else { $Case }
$profile = Join-Path $env:TEMP "SearchlightLighting-$variant-$fixtureId"
$config = Join-Path $profile 'Config'
$harness = Join-Path $profile 'HarnessMod'
$assemblies = Join-Path $harness 'Assemblies'
$about = Join-Path $harness 'About'
$saves = Join-Path $profile 'Saves'
New-Item -ItemType Directory -Path $config,$about,$assemblies,$saves | Out-Null
# RimWorld only loads autostart.rws when developer mode is enabled.
'<Prefs><devMode>True</devMode><pauseOnLoad>False</pauseOnLoad><runInBackground>True</runInBackground><automaticPauseMode>Never</automaticPauseMode></Prefs>' |
    Set-Content -LiteralPath (Join-Path $config 'Prefs.xml') -Encoding utf8
$package = 'searchlight.lightingharness'
@"
<ModMetaData>
  <name>Searchlight Lighting Harness</name>
  <author>Searchlight Tests</author>
  <packageId>$package</packageId>
  <supportedVersions><li>$gameVersion</li></supportedVersions>
</ModMetaData>
"@ | Set-Content -LiteralPath (Join-Path $about 'About.xml') -Encoding utf8
$mods = @('brrainz.harmony', 'ludeon.rimworld')
if ($Case -eq 'ce') { $mods += 'CETeam.CombatExtended' }
$mods += @('DirectedSearchlights.Searchlight', $package)
$items = ($mods | ForEach-Object { "    <li>$_</li>" }) -join "`n"
@"
<ModsConfigData>
  <version>$gameVersion</version>
  <activeMods>
$items
  </activeMods>
</ModsConfigData>
"@ | Set-Content -LiteralPath (Join-Path $config 'ModsConfig.xml') -Encoding utf8

Write-Output "RimWorld $version lighting profile: $profile"
Write-Output "Mods: $($mods -join ', ')"
& dotnet build (Join-Path $PSScriptRoot 'LightingHarness.csproj') -c Release "-p:RimWorldDir=$game" `
    "-p:OutputPath=$assemblies/" "-p:BaseIntermediateOutputPath=$profile/obj/" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Lighting harness build failed. Build the matching mod package first.' }

function Invoke-LightingGame([string]$Phase) {
    $result = Join-Path $profile "$Phase-results.txt"
    $fixtureArgs = if ($PawnShadows) { 'ds-pawn-shadow' } elseif ($Lifecycle -or $PatchFailure) { 'ds-lifecycle' } else { 'ds-lighting' }
    $arguments = '-savedatafolder="' + $profile + '" -' + $fixtureArgs + '-output="' + $result + '" -' + $fixtureArgs + '-phase=' + $Phase
    if ($Phase -eq 'fresh') { $arguments += ' -quicktest' }
    if ($Case -eq 'ce') { $arguments += ' -ds-lighting-require-ce' }
    if ($Gameplay) { $arguments += ' -ds-lighting-gameplay' }
    if ($EarlierSave) { $arguments += ' -ds-lighting-earlier-version' }
    if ($PatchFailure -and $Phase -eq 'fresh') { $arguments += ' -ds-lifecycle-fail-patch' }
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $game -WindowStyle Hidden `
        -PassThru -RedirectStandardOutput (Join-Path $profile "$Phase-console.log") `
        -RedirectStandardError (Join-Path $profile "$Phase-console-error.log")
    try {
        $null = $process.Handle
        & (Join-Path $PSScriptRoot '../Enable-TestRendering.ps1') -GameProcess $process -Deadline $deadline
        $remaining = [int][Math]::Max(0, ($deadline - [DateTime]::UtcNow).TotalMilliseconds)
        $exited = $process.WaitForExit($remaining)
        $resultText = if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result -Raw } else { '' }
        if ($resultText) { Write-Output $resultText.TrimEnd() }
        if (!$exited) { throw "Lighting phase $Phase timed out. Profile: $profile" }
        if ($process.ExitCode -ne 0 -or $resultText -notmatch "(?m)^PASS $Phase\s*$" -or
            $resultText -notmatch ('assemblyMvid=' + [regex]::Escape($expectedMvid) + '(?:\s|;)')) {
            throw "Lighting phase $Phase failed or loaded a different mod DLL. Exit code $($process.ExitCode). Profile: $profile"
        }
    }
    finally {
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
}

$link = Join-Path $game "Mods/SearchlightLightingHarness-$fixtureId"
$checkoutJunction = $null
$harnessJunction = $null
try {
    $checkoutJunction = Add-SearchlightCheckoutToGame $game $mod "SearchlightLightingMod-$fixtureId"
    New-Item -ItemType Junction -Path $link -Target $harness | Out-Null
    $harnessJunction = @{ Path = $link; Target = $harness }
    $autostart = Join-Path $saves 'autostart.rws'
    if ($EarlierSave) {
        Copy-Item -LiteralPath $EarlierSave -Destination $autostart
        Invoke-LightingGame 'reload'
        return
    }
    Invoke-LightingGame 'fresh'
    if ($PawnShadows) { return }
    if ($Lifecycle) {
        # Earlier versions saved the lighting mode in this component. Endpoint mode was
        # the default and left it empty. The oldest saves do not have the component.
        foreach ($savedMode in 'none', 'endpoint', 'pawn') {
            $save = New-Object System.Xml.XmlDocument
            $save.PreserveWhitespace = $true
            $save.Load((Join-Path $saves 'searchlight-lighting-lifecycle.rws'))
            $components = $save.SelectNodes("//game/components/li[@Class='DirectedSearchlights.SearchlightLightingGame']")
            if ($components.Count -ne 1 -or $components.Item(0).HasChildNodes) { throw "Expected one empty lighting component in the isolated fixture. Profile: $profile" }
            $component = $components.Item(0)
            if ($savedMode -eq 'none') { [void]$component.ParentNode.RemoveChild($component) }
            elseif ($savedMode -eq 'pawn') {
                $value = $save.CreateElement('searchlightLightingMode')
                $value.InnerText = 'PreciseField'
                [void]$component.AppendChild($value)
            }
            $save.Save($autostart)
            Invoke-LightingGame "reload-$savedMode"
        }
        return
    }
    $saveName = if ($PatchFailure) { 'searchlight-lighting-lifecycle' } else { 'searchlight-lighting' }
    Copy-Item -LiteralPath (Join-Path $saves "$saveName.rws") -Destination $autostart
    Invoke-LightingGame 'reload'
}
finally {
    try { Remove-SearchlightCheckoutJunction $harnessJunction }
    finally { Remove-SearchlightCheckoutJunction $checkoutJunction }
}
