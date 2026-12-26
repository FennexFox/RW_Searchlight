# Copies the files players need to dist/DirectedSearchlights, which is the folder the game loads.
# build.ps1 runs this too. Run it alone after changing only Defs, languages, textures or shaders.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$package = Join-Path $PSScriptRoot 'dist/DirectedSearchlights'

# The game's uploader writes the Workshop ID into the folder it uploads.
$idFile = 'About/PublishedFileId.txt'
$packagedId = Join-Path $package $idFile
$checkoutId = Join-Path $PSScriptRoot $idFile
$publishedId = if (Test-Path -LiteralPath $packagedId) { (Get-Content -LiteralPath $packagedId -Raw).Trim() }
if ($publishedId) {
    if (!(Test-Path -LiteralPath $checkoutId)) {
        Copy-Item -LiteralPath $packagedId -Destination $checkoutId
        Write-Warning "Copied Workshop ID $publishedId to $idFile. Commit that file so later releases update the same item."
    }
    elseif ((Get-Content -LiteralPath $checkoutId -Raw).Trim() -ne $publishedId) {
        throw "The package and the checkout have different Workshop IDs in $idFile. Resolve this before packaging."
    }
}

# Replace the previous package only after the new copy passes verification.
$staging = "$package.new"
if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
New-Item -ItemType Directory -Path $staging -Force | Out-Null
try {
    foreach ($folder in 'About', 'Assemblies', 'Defs', 'Languages', 'Patches', 'Shaders', 'Textures') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $folder) -Destination $staging -Recurse
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination $staging
    & (Join-Path $PSScriptRoot 'Tests/VerifyPackage.ps1') -PackagePath $staging
    $old = "$package.old"
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
    if (Test-Path -LiteralPath $package) {
        # Renaming fails as a whole when a file is in use, so a running game never leaves half a package.
        try { [IO.Directory]::Move($package, $old) }
        catch { throw "Could not replace $package. Close the game and try again. $_" }
    }
    [IO.Directory]::Move($staging, $package)
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
}
finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
Write-Host "Packaged $package"
