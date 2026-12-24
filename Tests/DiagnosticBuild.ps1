# The shipped DLL has no optics profiler. Profiled runs need one, and the game loads the checkout,
# so these functions put a diagnostic build in its place and restore the original afterwards.
# Dot-source RunnerModStaging.ps1 first.

function Test-HasOpticsProfiler {
    param([string]$AssemblyPath)

    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $AssemblyPath).Path)
    return $null -ne [Reflection.Assembly]::Load($bytes).GetType('DirectedSearchlights.OpticsProfiler', $false)
}

function Install-DiagnosticAssembly {
    param([string]$Checkout, [string]$GameDir, [string]$HarmonyAssembly, [string]$WorkDir)

    $installed = Get-SearchlightAssemblyPath $Checkout
    if (Test-HasOpticsProfiler $installed) {
        Write-Warning "$installed already contains the optics profiler and is used as it is."
        return $null
    }

    $output = Join-Path $WorkDir 'diagnostic'
    $backup = Join-Path $WorkDir 'shipped-DirectedSearchlights.dll'
    $properties = @("-p:RimWorldDir=$GameDir", '-p:OpticsProfiler=true', "-p:OutputPath=$output/",
        "-p:BaseIntermediateOutputPath=$WorkDir/diagnostic-obj/")
    if ($HarmonyAssembly) { $properties += "-p:HarmonyAssemblyPath=$HarmonyAssembly" }
    & dotnet build (Join-Path $Checkout 'Source/DirectedSearchlights.csproj') -c Release @properties --nologo -v:q | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostic build failed.' }
    $diagnostic = Join-Path $output 'DirectedSearchlights.dll'
    if (!(Test-HasOpticsProfiler $diagnostic)) { throw "The diagnostic build has no optics profiler: $diagnostic" }

    Copy-Item -LiteralPath $installed -Destination $backup
    $state = @{ Path = $installed; Backup = $backup }
    try { Copy-Item -LiteralPath $diagnostic -Destination $installed -Force }
    catch { Restore-ShippedAssembly $state; throw }
    Write-Host "Using a diagnostic build. The shipped DLL is kept at $backup until the run ends."
    return $state
}

function Restore-ShippedAssembly {
    param($State)

    if ($null -eq $State) { return }
    Copy-Item -LiteralPath $State.Backup -Destination $State.Path -Force
    if ((Get-FileHash -LiteralPath $State.Path).Hash -ne (Get-FileHash -LiteralPath $State.Backup).Hash) {
        throw "Could not restore the shipped DLL. Copy $($State.Backup) to $($State.Path)."
    }
}
