# Copies the files players need to dist/DirectedSearchlights. Run build.ps1 first.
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
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }
    Move-Item -LiteralPath $staging -Destination $package
}
finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
Write-Host "Packaged $package"
