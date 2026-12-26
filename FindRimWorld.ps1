# Finds the game: the given folder, RIMWORLD_DIR, or RimWorld in a Steam library.
function Find-RimWorld {
    param([string]$Path)

    if (!$Path) { $Path = $env:RIMWORLD_DIR }
    if (!$Path) {
        $steam = (Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
        $list = if ($steam) { Join-Path $steam 'steamapps/libraryfolders.vdf' }
        if ($list -and (Test-Path -LiteralPath $list)) {
            $Path = [regex]::Matches((Get-Content -LiteralPath $list -Raw), '"path"\s+"([^"]+)"') |
                ForEach-Object { Join-Path $_.Groups[1].Value.Replace('\\', '\') 'steamapps/common/RimWorld' } |
                Where-Object { Test-Path -LiteralPath (Join-Path $_ 'RimWorld.exe') } | Select-Object -First 1
        }
    }
    if (!$Path) { throw 'RimWorld was not found. Pass its folder or set RIMWORLD_DIR.' }
    $game = (Resolve-Path -LiteralPath $Path).Path
    $versionFile = Join-Path $game 'Version.txt'
    if (!(Test-Path -LiteralPath $versionFile)) { throw "This is not a RimWorld folder: $game" }
    $version = Get-Content -LiteralPath $versionFile -TotalCount 1
    if ($version -notmatch '^1\.7\.') { throw "Expected RimWorld 1.7, found $version in $game" }
    return $game
}
