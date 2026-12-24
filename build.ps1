[CmdletBinding()]
param([string] $RimWorldPath = $env:RIMWORLD_DIR, [string] $HarmonyPath)
$ErrorActionPreference = 'Stop'
if (-not $RimWorldPath) {
    $RimWorldPath = Join-Path $PSScriptRoot '../..'
}
$game = (Resolve-Path -LiteralPath $RimWorldPath).Path
$version = Get-Content -LiteralPath (Join-Path $game 'Version.txt') -TotalCount 1
if ($version -notmatch '^1\.7\.') { throw "Expected RimWorld 1.7, found $version" }
$assembly = Join-Path $game 'Assembly-CSharp.dll'
if (-not (Test-Path -LiteralPath $assembly)) { throw "Game assembly missing: $assembly" }
Write-Host "Building against RimWorld $version"
$properties = @("-p:RimWorldDir=$game")
if ($HarmonyPath) { $properties += "-p:HarmonyAssemblyPath=$((Resolve-Path -LiteralPath $HarmonyPath).Path)" }
& dotnet build (Join-Path $PSScriptRoot 'Source/DirectedSearchlights.csproj') -c Release @properties --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
