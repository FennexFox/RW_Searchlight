. (Join-Path $PSScriptRoot '../FindRimWorld.ps1')

# The game loads dist/DirectedSearchlights, so that is what the runners test. An outdated copy is an error.
function Get-VerifiedPackage {
    $package = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../dist/DirectedSearchlights'))
    & (Join-Path $PSScriptRoot 'VerifyPackage.ps1') -PackagePath $package
    return $package
}

function Test-SamePath {
    param([string]$Left, [string]$Right)

    $leftPath = [IO.Path]::GetFullPath($Left).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $rightPath = [IO.Path]::GetFullPath($Right).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    return $leftPath.Equals($rightPath, [StringComparison]::OrdinalIgnoreCase)
}

function Read-SearchlightAssembly {
    param([string]$AssemblyPath)

    # Loading from bytes avoids locking a build output or reusing LoadFile's cached assembly
    # when the mod is rebuilt in the same PowerShell session.
    return [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $AssemblyPath).Path))
}

function Test-HasOpticsProfiler {
    param([string]$AssemblyPath)

    return $null -ne (Read-SearchlightAssembly $AssemblyPath).GetType('DirectedSearchlights.OpticsProfiler', $false)
}

# A check of a diagnostic build says nothing about the DLL that ships, so only profiled runs
# and comparisons with older checkouts may pass -AllowProfiler.
function Get-AssemblyMvid {
    param([string]$AssemblyPath, [switch]$AllowProfiler)

    if (!$AllowProfiler -and (Test-HasOpticsProfiler $AssemblyPath)) {
        throw "$AssemblyPath is a diagnostic build with the optics profiler. Wait for any profiled run to end, or run build.ps1."
    }
    return (Read-SearchlightAssembly $AssemblyPath).ManifestModule.ModuleVersionId.ToString('D')
}

# Performance runs can compare against checkouts that still use the older 1.7/ layout.
function Get-SearchlightAssemblyPath {
    param([string]$Checkout)

    foreach ($folder in 'Assemblies', '1.7/Assemblies') {
        $path = Join-Path $Checkout "$folder/DirectedSearchlights.dll"
        if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    }
    throw "Searchlight assembly missing in $Checkout"
}

function Test-ModPathIsFolder {
    param([IO.FileSystemInfo]$Mod, [string]$Folder)

    if (Test-SamePath $Mod.FullName $Folder) { return $true }
    if (($Mod.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) { return $false }
    foreach ($target in @($Mod.Target)) {
        if (!$target) { continue }
        if (![IO.Path]::IsPathRooted($target)) { $target = Join-Path $Mod.Parent.FullName $target }
        if (Test-SamePath $target $Folder) { return $true }
    }
    return $false
}

# Returns nothing when the game already has a link to the package.
function Add-PackageToGame {
    param(
        [string]$GameDir,
        [string]$Package,
        [string]$LinkName
    )

    $modsDir = (Resolve-Path -LiteralPath (Join-Path $GameDir 'Mods')).Path
    $packagePath = (Resolve-Path -LiteralPath $Package).Path
    $repository = Split-Path -Parent $PSScriptRoot
    $packageAbout = [xml](Get-Content -LiteralPath (Join-Path $packagePath 'About/About.xml') -Raw)
    $packageId = [string]$packageAbout.ModMetaData.packageId
    if (!$packageId) { throw "Package ID is missing: $packagePath" }

    $packageInstalled = $false
    $foreignCopies = [Collections.Generic.List[string]]::new()
    foreach ($candidate in Get-ChildItem -LiteralPath $modsDir -Directory -Force) {
        $aboutPath = Join-Path $candidate.FullName 'About/About.xml'
        if (!(Test-Path -LiteralPath $aboutPath -PathType Leaf)) { continue }
        try { $candidateAbout = [xml](Get-Content -LiteralPath $aboutPath -Raw) }
        catch { continue }
        if (![string]::Equals([string]$candidateAbout.ModMetaData.packageId, $packageId, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if (Test-ModPathIsFolder $candidate $packagePath) { $packageInstalled = $true }
        elseif (Test-ModPathIsFolder $candidate $repository) {
            throw "The game sees this whole repository as a mod at $($candidate.FullName). Move the repository out of the Mods folder and run install.ps1."
        }
        else { $foreignCopies.Add($candidate.FullName) }
    }
    if ($foreignCopies.Count -gt 0) {
        throw "Another installed mod uses package ID ${packageId}: $($foreignCopies -join ', '). If it is a link to another clone, delete only the link, for example with [IO.Directory]::Delete('$($foreignCopies[0])', `$false)."
    }
    if ($packageInstalled) { return $null }

    $link = Join-Path $modsDir $LinkName
    if (Test-Path -LiteralPath $link) { throw "Refusing to replace existing path: $link" }
    New-Item -ItemType Junction -Path $link -Target $packagePath | Out-Null
    return @{ Path = $link; Target = $packagePath }
}

function Remove-ModJunction {
    param($Junction)

    if ($null -eq $Junction) { return }
    $item = Get-Item -LiteralPath $Junction.Path -Force -ErrorAction SilentlyContinue
    if ($null -eq $item) { return }
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0 -or !(Test-ModPathIsFolder $item $Junction.Target)) {
        throw "Unexpected junction target; left intact: $($Junction.Path)"
    }
    [IO.Directory]::Delete($Junction.Path, $false)
}
