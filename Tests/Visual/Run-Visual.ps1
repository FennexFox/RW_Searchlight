param(
    [switch]$CombatExtended,
    [switch]$RenderedPerformance,
    [switch]$EagerBaseline,
    [switch]$Rotating,
    [int]$TimeoutSeconds = 180,
    [string]$RimWorldPath = (Join-Path $PSScriptRoot '..\..\..\..')
)
$ErrorActionPreference = 'Stop'
if ($EagerBaseline -and !$RenderedPerformance) { throw '-EagerBaseline requires -RenderedPerformance.' }
if ($Rotating -and !$RenderedPerformance) { throw '-Rotating requires -RenderedPerformance.' }
$game = (Resolve-Path -LiteralPath $RimWorldPath).Path
$mod = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path $PSScriptRoot '../RunnerModStaging.ps1')
. (Join-Path $PSScriptRoot '../DiagnosticBuild.ps1')
$exe = Join-Path $game 'RimWorld.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf) -or
    !(Test-Path -LiteralPath (Join-Path $game 'Assembly-CSharp.dll') -PathType Leaf)) {
    throw "The visual harness requires a RimWorld 1.7 installation: $game"
}
$gameVersion = '1.7'
$profileKind = if ($RenderedPerformance) {
    if ($EagerBaseline) { 'SearchlightVisual-rendered-baseline-' } else { 'SearchlightVisual-rendered-' }
} else { 'SearchlightVisual-' }
$profile = Join-Path $env:TEMP ($profileKind + [guid]::NewGuid().ToString('N'))
$config = Join-Path $profile 'Config'
$harness = Join-Path $profile 'HarnessMod'
$assemblyDir = Join-Path $harness 'Assemblies'
$about = Join-Path $harness 'About'
New-Item -ItemType Directory -Path $config,$about,$assemblyDir | Out-Null
'<Prefs><runInBackground>True</runInBackground><automaticPauseMode>Never</automaticPauseMode></Prefs>' | Set-Content -LiteralPath (Join-Path $config 'Prefs.xml') -Encoding utf8
@"
<ModMetaData>
  <name>Searchlight Visual Harness</name>
  <author>Searchlight Tests</author>
  <packageId>searchlight.visualharness</packageId>
  <supportedVersions><li>$gameVersion</li></supportedVersions>
</ModMetaData>
"@ | Set-Content -LiteralPath (Join-Path $about 'About.xml') -Encoding utf8
$mods = @('brrainz.harmony', 'ludeon.rimworld', 'DirectedSearchlights.Searchlight', 'searchlight.visualharness')
if ($CombatExtended) { $mods = @('brrainz.harmony','ludeon.rimworld','CETeam.CombatExtended','DirectedSearchlights.Searchlight','searchlight.visualharness') }
$items = ($mods | ForEach-Object { "    <li>$_</li>" }) -join "`n"
@"
<ModsConfigData>
  <version>$gameVersion</version>
  <activeMods>
$items
  </activeMods>
</ModsConfigData>
"@ | Set-Content -LiteralPath (Join-Path $config 'ModsConfig.xml') -Encoding utf8
dotnet build (Join-Path $PSScriptRoot 'VisualHarness.csproj') -c Release "-p:RimWorldDir=$game" "-p:OutputPath=$assemblyDir/" "-p:BaseIntermediateOutputPath=$profile/obj/" -v:q
if ($LASTEXITCODE -ne 0) { throw 'Visual harness build failed' }
$junction = Join-Path $game 'Mods/SearchlightVisualHarness'
if (Test-Path -LiteralPath $junction) { throw "Refusing to replace existing path: $junction" }
$createdHarnessJunction = $false
$checkoutJunction = $null
$process = $null
$shippedAssembly = $null
try {
    if ($RenderedPerformance) { $shippedAssembly = Install-DiagnosticAssembly $mod $game '' $profile }
    $expectedMvid = Get-AssemblyMvid (Join-Path $mod 'Assemblies/DirectedSearchlights.dll') -AllowProfiler:$RenderedPerformance
    $checkoutJunction = Add-SearchlightCheckoutToGame $game $mod 'SearchlightVisualMod'
    New-Item -ItemType Junction -Path $junction -Target $harness | Out-Null
    $createdHarnessJunction = $true
    Write-Output "Profile: $profile"
    $argLine = '-quicktest -savedatafolder="' + $profile + '" -ds-visual-output="' + $profile + '"'
    if ($CombatExtended) { $argLine += ' -ds-visual-ce' }
    if ($RenderedPerformance) {
        $argLine += ' -ds-visual-rendered -ds-optics-profile'
        if ($Rotating) { $argLine += ' -ds-visual-rotating' }
        if ($EagerBaseline) { $argLine += ' -ds-visual-eager-baseline' }
    }
    $process = Start-Process -FilePath $exe -ArgumentList $argLine -WorkingDirectory $game -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $profile 'console.log') -RedirectStandardError (Join-Path $profile 'console-error.log')
    # Keep the OS handle available for ExitCode after a fast game shutdown.
    $null = $process.Handle
    & (Join-Path $PSScriptRoot '../Enable-TestRendering.ps1') -GameProcess $process
    if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        $process.WaitForExit()
        throw "Visual harness timed out. Profile: $profile"
    }
    $result = Join-Path $profile 'visual-results.txt'
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result }
    $resultText = if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result -Raw } else { '' }
    if ($process.ExitCode -ne 0 -or $resultText -notmatch '(?m)^PASS\s*$' -or
        $resultText -notmatch ('assemblyMvid=' + [regex]::Escape($expectedMvid) + '(?:\s|;)')) {
        throw "Visual harness failed with exit code $($process.ExitCode). Profile: $profile"
    }
    if (!$RenderedPerformance) {
        foreach ($scene in '18-tiles','60-tiles','60-tiles-tip','partial-wall','full-wall','empty-lane','pawn-shadow') {
            foreach ($suffix in '', '-mask') {
                $capture = Get-Item -LiteralPath (Join-Path $profile "$scene$suffix.png")
                if ($capture.Length -le 0) { throw "Empty capture: $capture" }
            }
        }
        $capture = Get-Item -LiteralPath (Join-Path $profile 'coordination.png')
        if ($capture.Length -le 0) { throw "Empty capture: $capture" }
    }
}
finally {
    # Whatever fails here, the shipped DLL has to come back.
    try {
        if ($process -and -not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
        if ($createdHarnessJunction -and (Test-Path -LiteralPath $junction)) {
            $item = Get-Item -LiteralPath $junction -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0 -or $item.Target -ne $harness) {
                throw "Unexpected junction target. Left intact: $junction"
            }
            [IO.Directory]::Delete($junction, $false)
        }
        Remove-SearchlightCheckoutJunction $checkoutJunction
    }
    finally { Restore-ShippedAssembly $shippedAssembly }
}
