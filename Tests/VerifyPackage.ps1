[CmdletBinding()]
param(
    [ValidateSet('1.7')][string]$GameVersion = '1.7',
    [string]$PackagePath
)
$ErrorActionPreference = 'Stop'
if (!$PackagePath) { $PackagePath = Join-Path $PSScriptRoot '../dist/DirectedSearchlights' }
if (!(Test-Path -LiteralPath $PackagePath -PathType Container)) { throw "Package missing: $PackagePath. Run package.ps1 first." }
$root = (Resolve-Path -LiteralPath $PackagePath).Path
$checkout = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$folders = 'About', 'Assemblies', 'Defs', 'Languages', 'Patches', 'Shaders', 'Textures'

$unexpected = @(Get-ChildItem -LiteralPath $root -Force | Where-Object { if ($_.PSIsContainer) { $_.Name -notin $folders } else { $_.Name -ne 'LICENSE' } })
if ($unexpected) { throw "Unexpected items in the package: $($unexpected.Name -join ', ')" }
if (!(Test-Path -LiteralPath (Join-Path $root 'LICENSE') -PathType Leaf)) { throw 'The package has no LICENSE. Run package.ps1.' }
$allowedFiles = '^(About/(About\.xml|Preview\.png|PublishedFileId\.txt)|Assemblies/DirectedSearchlights\.dll|(Defs|Languages|Patches)/.+\.xml|Shaders/[^/]+\.glsl|Textures/.+\.png)$'
function Get-FileList([string]$Base) {
    foreach ($folder in $folders) {
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Base $folder) -Recurse -File -Force) {
            $relative = $file.FullName.Substring($Base.Length).TrimStart('\').Replace('\', '/')
            if ($relative -notmatch $allowedFiles) { throw "Unexpected file: $($file.FullName)" }
            "$relative $((Get-FileHash -LiteralPath $file.FullName).Hash)"
        }
    }
}
$difference = @(Compare-Object @(Get-FileList $checkout) @(Get-FileList $root))
if ($difference) { throw "The package is out of date. Run package.ps1. Differences: $($difference.InputObject -join '; ')" }

$assemblyDir = Join-Path $root 'Assemblies'
$libraries = @(Get-ChildItem -LiteralPath $assemblyDir -Filter '*.dll')
if ($libraries.Count -ne 1 -or $libraries[0].Name -ne 'DirectedSearchlights.dll') {
    throw 'Distribute only DirectedSearchlights.dll in the game assembly folder.'
}
$assembly = [Reflection.AssemblyName]::GetAssemblyName($libraries[0].FullName)
if ($assembly.Name -ne 'DirectedSearchlights') { throw 'Unexpected assembly identity.' }
. (Join-Path $PSScriptRoot 'RunnerModStaging.ps1')
if (Test-HasOpticsProfiler $libraries[0].FullName) { throw 'The package contains a diagnostic build. Run build.ps1 and package.ps1 again.' }

$defs = @{}
$shaders = @{}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'Defs') -Recurse -Filter '*.xml') {
    $xml = [xml](Get-Content -LiteralPath $file.FullName -Encoding utf8 -Raw)
    foreach ($def in $xml.SelectNodes('/Defs/ShaderDef[defName]')) {
        $shaders[$def.defName] = $def
        foreach ($kind in 'vertexShaderFileName', 'fragmentShaderFileName') {
            $shaderFile = $def.SelectSingleNode("shaderProgram/$kind")
            if (!$shaderFile) { throw "ShaderDef $($def.defName) has no $kind" }
            $path = Join-Path $root ('Shaders/' + $shaderFile.InnerText)
            if (-not (Test-Path -LiteralPath $path)) { throw "Missing shader for $($def.defName) at $path" }
        }
    }
    foreach ($def in $xml.SelectNodes('/Defs/ThingDef[defName]')) {
        $name = $def.defName
        if ($defs.ContainsKey($name)) { throw "Duplicate ThingDef $name" }
        $defs[$name] = $def
        foreach ($texture in $def.SelectNodes('graphicData/texPath | building/blueprintGraphicData/texPath | uiIconPath')) {
            # Graphic_Multi has a picture for each direction. The game would turn or mirror another one in place of a missing one.
            $class = $texture.ParentNode.SelectSingleNode('graphicClass')
            $suffixes = if ($class -and $class.InnerText -eq 'Graphic_Multi') { '_north', '_east', '_south', '_west' } else { '' }
            foreach ($suffix in $suffixes) {
                $path = Join-Path $root ('Textures/' + $texture.InnerText + $suffix + '.png')
                if (-not (Test-Path -LiteralPath $path)) { throw "Missing texture for $name at $path" }
            }
        }
    }
}
foreach ($name in 'DS_SearchlightTurret','DS_SearchlightTower') {
    if (-not $defs.ContainsKey($name)) { throw "Missing $name" }
}
# Without their own icon and blueprint picture, the build menu and the placement preview show no head.
foreach ($name in 'DS_SearchlightTurret','DS_SearchlightTower') {
    $def = $defs[$name]
    $body = $def.SelectSingleNode('graphicData/texPath').InnerText
    foreach ($node in 'uiIconPath', 'building/blueprintGraphicData/texPath') {
        $texture = $def.SelectSingleNode($node)
        if (!$texture -or $texture.InnerText -eq $body) { throw "$name needs its own picture in $node" }
    }
    $ghost = $def.SelectSingleNode('useBlueprintGraphicAsGhost')
    if (!$ghost -or $ghost.InnerText -ne 'true') { throw "$name must use its blueprint picture as the placement preview" }
}
# The turret draws its head itself.
foreach ($building in 'Turret', 'Tower') {
    foreach ($direction in 'north', 'east', 'south') {
        $path = Join-Path $root "Textures/Things/Building/Searchlight/Searchlight${building}Controls_$direction.png"
        if (-not (Test-Path -LiteralPath $path)) { throw "Missing control box texture at $path" }
    }
}
$minified = Join-Path $root 'Textures/Things/Building/Searchlight/SearchlightTurretMinified.png'
if (-not (Test-Path -LiteralPath $minified)) { throw "Missing minified turret texture at $minified" }
$turretHead = Join-Path $root 'Textures/Things/Building/Searchlight/SearchlightHead.png'
if (-not (Test-Path -LiteralPath $turretHead)) { throw "Missing turret texture at $turretHead" }
# The tower draws these itself.
foreach ($part in 'Upper', 'Head', 'Lens') {
    $path = Join-Path $root "Textures/Things/Building/Searchlight/SearchlightTower$part.png"
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing tower texture at $path" }
}
# The mark over detected pawns, looked up by name in the code.
$markTexture = Join-Path $root 'Textures/UI/Overlays/DirectedSearchlights/DetectionMark.png'
if (-not (Test-Path -LiteralPath $markTexture)) { throw "Missing detection mark texture at $markTexture" }
# The code looks these up by name and draws no beam, or no light on pawns, without them.
foreach ($name in 'DS_Beam', 'DS_PawnLight', 'DS_PawnMark') { if (-not $shaders.ContainsKey($name)) { throw "Missing $name" } }
# The patch names a class in the DLL. A name that does not match is an error in the game only with Combat Extended.
$patch = [xml](Get-Content -LiteralPath (Join-Path $root 'Patches/CombatExtended.xml') -Encoding utf8 -Raw)
$parts = @($patch.SelectNodes('/Patch/Operation[@Class="PatchOperationConditional"][contains(xpath, "Suppressability")]//value//li/@Class'))
if ($parts.Count -ne 2) { throw 'Patches/CombatExtended.xml must add the suppression part with and without existing parts, only where the stat exists.' }
$library = Read-SearchlightAssembly $libraries[0].FullName
foreach ($part in $parts) {
    try { $null = $library.GetType($part.Value, $true) }
    # The class exists, but its base class is in the game's assembly, which is not loaded here.
    catch [IO.FileNotFoundException] { }
    catch { throw "The DLL has no class $($part.Value), which the Combat Extended patch adds. $_" }
}
$about = [xml](Get-Content -LiteralPath (Join-Path $root 'About/About.xml') -Encoding utf8 -Raw)
if ($GameVersion -notin $about.ModMetaData.supportedVersions.li) { throw "Expected $GameVersion support in About.xml." }
if ('brrainz.harmony' -notin $about.ModMetaData.modDependencies.li.packageId -or
    'brrainz.harmony' -notin $about.ModMetaData.loadAfter.li) { throw 'About.xml must require and load after brrainz.harmony.' }
$modVersion = [string]$about.ModMetaData.modVersion
if ($modVersion -notmatch '^\d+\.\d+\.\d+$') { throw "modVersion in About.xml must look like 1.2.3, found '$modVersion'." }
if ($assembly.Version.ToString(3) -ne $modVersion) { throw "About.xml has version $modVersion, but the DLL has $($assembly.Version.ToString(3)). Run build.ps1." }
Write-Host "Verified $($assembly.Name) $modVersion, $($defs.Count) concrete ThingDefs with their textures and $($shaders.Count) ShaderDefs with their shaders."
