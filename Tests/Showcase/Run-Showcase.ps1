# Takes the pictures for the Workshop page. Each scene is one run of the game, and several run at once.
param(
    [ValidateSet('hero', 'bend-near', 'bend-far', 'bend-up', 'base-lights', 'raid', 'tracking', 'compare', 'shadows', 'operator', 'controls', 'suppression')]
    [string[]]$Scene = @('hero', 'raid', 'compare', 'shadows', 'operator', 'controls', 'suppression'),
    # Builds the scenes and stops before anything touches the game.
    [switch]$BuildOnly,
    [string]$OutputPath,
    # Games at the same time. Each needs about 3 GB of memory.
    [ValidateRange(1, 4)][int]$Parallel = 3,
    [int]$TimeoutSeconds = 150,
    [string]$RimWorldPath
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../RunnerModStaging.ps1')
$game = Find-RimWorld $RimWorldPath
$mod = Get-VerifiedPackage
$expectedMvid = Get-AssemblyMvid (Join-Path $mod 'Assemblies/DirectedSearchlights.dll')
if (!$OutputPath) { $OutputPath = Join-Path $PSScriptRoot '../../dist/showcase' }
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
$session = Join-Path $env:TEMP ('SearchlightShowcase-' + [guid]::NewGuid().ToString('N'))
$harness = Join-Path $session 'HarnessMod'
New-Item -ItemType Directory -Path (Join-Path $harness 'About'), (Join-Path $harness 'Assemblies') -Force | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'HarnessMod/About/About.xml') (Join-Path $harness 'About/About.xml')
dotnet build (Join-Path $PSScriptRoot 'Showcase.csproj') "-p:RimWorldDir=$game" "-p:OutputPath=$harness/Assemblies/" "-p:BaseIntermediateOutputPath=$session/obj/" -v:q
if ($LASTEXITCODE -ne 0) { throw 'Showcase build failed' }
if ($BuildOnly) { Write-Output "Built $harness. The game was not started."; return }

# Other projects use the same game and Mods folder, so never run beside them.
if (Get-Process -Name 'RimWorld*' -ErrorAction SilentlyContinue) { throw 'RimWorld is already running. Close it, or wait until the other run ends.' }
New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null
$link = Join-Path $game 'Mods/SearchlightShowcase'
if (Test-Path -LiteralPath $link) { throw "Refusing to replace existing path: $link" }
$harnessLink = $null
$packageLink = $null
$running = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
try {
    $packageLink = Add-PackageToGame $game $mod 'SearchlightShowcaseMod'
    New-Item -ItemType Junction -Path $link -Target $harness | Out-Null
    $harnessLink = @{ Path = $link; Target = $harness }
    $waiting = [Collections.Generic.Queue[string]]::new([string[]]$Scene)
    while ($waiting.Count -gt 0 -or $running.Count -gt 0) {
        while ($waiting.Count -gt 0 -and $running.Count -lt $Parallel) {
            $name = $waiting.Dequeue()
            $profile = Join-Path $session $name
            $config = Join-Path $profile 'Config'
            New-Item -ItemType Directory -Path $config -Force | Out-Null
            [IO.File]::WriteAllText((Join-Path $config 'Prefs.xml'), '<PrefsData><runInBackground>true</runInBackground><automaticPauseMode>Never</automaticPauseMode><adaptiveTrainingEnabled>false</adaptiveTrainingEnabled><langFolderName>English</langFolderName></PrefsData>')
            $mods = @('brrainz.harmony', 'ludeon.rimworld')
            if ($name -eq 'suppression') { $mods += 'CETeam.CombatExtended' }
            $mods += 'DirectedSearchlights.Searchlight', 'searchlight.showcase'
            $items = ($mods | ForEach-Object { "    <li>$_</li>" }) -join "`n"
            [IO.File]::WriteAllText((Join-Path $config 'ModsConfig.xml'), "<?xml version=`"1.0`" encoding=`"utf-8`"?>`n<ModsConfigData>`n  <version>1.7</version>`n  <activeMods>`n$items`n  </activeMods>`n</ModsConfigData>`n")
            $argLine = '-quicktest -savedatafolder="' + $profile + '" -ds-showcase-output="' + $profile + '" -ds-showcase-scene=' + $name
            $process = Start-Process -FilePath (Join-Path $game 'RimWorld.exe') -ArgumentList $argLine -WorkingDirectory $game -WindowStyle Hidden -PassThru `
                -RedirectStandardOutput (Join-Path $profile 'console.log') -RedirectStandardError (Join-Path $profile 'console-error.log')
            $null = $process.Handle
            $running.Add(@{ Name = $name; Profile = $profile; Process = $process; Deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds) })
            & (Join-Path $PSScriptRoot '../Enable-TestRendering.ps1') -GameProcess $process -Width 1918 -Height 1080
        }
        Start-Sleep -Milliseconds 250
        foreach ($run in $running.ToArray()) {
            $timedOut = $false
            if (!$run.Process.HasExited) {
                if ([DateTime]::UtcNow -lt $run.Deadline) { continue }
                $timedOut = $true
                $run.Process.Kill()
            }
            $run.Process.WaitForExit()
            [void]$running.Remove($run)
            $result = Join-Path $run.Profile 'showcase-results.txt'
            $text = if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result -Raw } else { '' }
            Write-Output "Scene: $($run.Name). Profile: $($run.Profile)$(if ($timedOut) { '. Timed out' })`n$text"
            # Pictures of a failed scene help to correct it.
            Get-ChildItem -LiteralPath $run.Profile -Filter '*.png' | Copy-Item -Destination $OutputPath -Force
            if ($timedOut -or $run.Process.ExitCode -ne 0 -or $text -notmatch '(?m)^PASS\s*$' -or $text -notmatch [regex]::Escape("assemblyMvid=$expectedMvid")) { $failed.Add($run.Name) }
        }
    }
    if ($failed.Count -gt 0) { throw "Failed scenes: $($failed -join ', '). Profiles: $session" }
    Write-Output "Pictures: $OutputPath"
}
finally {
    foreach ($run in $running) { if (!$run.Process.HasExited) { $run.Process.Kill(); $run.Process.WaitForExit() } }
    Remove-ModJunction $harnessLink
    Remove-ModJunction $packageLink
}
