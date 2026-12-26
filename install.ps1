# Links dist/DirectedSearchlights into the game's Mods folder. Once is enough: later builds update the same folder.
[CmdletBinding()]
param([string]$RimWorldPath, [switch]$Remove)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Tests/RunnerModStaging.ps1')
$link = Join-Path (Find-RimWorld $RimWorldPath) 'Mods/Searchlight'
if ($Remove) {
    $item = Get-Item -LiteralPath $link -Force -ErrorAction SilentlyContinue
    if (!$item) { Write-Host "Nothing to remove at $link"; return }
    if ($item.LinkType -ne 'Junction') { throw "$link is not a link, so it was left alone." }
    # Deletes the link only. The folder it points to stays.
    [IO.Directory]::Delete($link, $false)
    Write-Host "Removed the link $link"
    return
}
$package = Get-VerifiedPackage
if (Add-PackageToGame (Find-RimWorld $RimWorldPath) $package 'Searchlight') { Write-Host "Linked $link to $package" }
else { Write-Host "The game already uses $package" }
