[CmdletBinding()]
param([string] $RimWorldPath, [string] $HarmonyPath)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'FindRimWorld.ps1')
$game = Find-RimWorld $RimWorldPath
$version = Get-Content -LiteralPath (Join-Path $game 'Version.txt') -TotalCount 1
$assembly = Join-Path $game 'Assembly-CSharp.dll'
if (-not (Test-Path -LiteralPath $assembly)) { throw "Game assembly missing: $assembly" }
Write-Host "Building against RimWorld $version"
$properties = @("-p:RimWorldDir=$game")
if ($HarmonyPath) { $properties += "-p:HarmonyAssemblyPath=$((Resolve-Path -LiteralPath $HarmonyPath).Path)" }
& dotnet build (Join-Path $PSScriptRoot 'Source/DirectedSearchlights.csproj') -c Release @properties --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
& (Join-Path $PSScriptRoot 'package.ps1')
