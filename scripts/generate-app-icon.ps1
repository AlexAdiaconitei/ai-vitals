<#
.SYNOPSIS
    Imports the approved AI Vitals logo kit without redrawing its geometry.
#>
param(
    [Parameter(Mandatory)]
    [string]$KitDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$kit = (Resolve-Path -LiteralPath $KitDirectory).Path
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$imports = [ordered]@{
    'masters/ai-vitals-symbol.svg' = 'src/AIVitals.App/Assets/AppIcon.svg'
    'png/ai-vitals-symbol-color-256.png' = 'src/AIVitals.App/Assets/AppIcon.png'
    'app-icon/AppIcon.ico' = 'src/AIVitals.App/Assets/AppIcon.ico'
    'svg/ai-vitals-symbol-on-dark.svg' = 'src/AIVitals.App/Assets/Brand/symbol-on-dark.svg'
    'svg/ai-vitals-small-color.svg' = 'src/AIVitals.App/Assets/Brand/symbol-small.svg'
    'svg/ai-vitals-small-on-dark.svg' = 'src/AIVitals.App/Assets/Brand/symbol-small-on-dark.svg'
    'svg/ai-vitals-signature-color.svg' = 'src/AIVitals.App/Assets/Brand/signature-color.svg'
    'svg/ai-vitals-signature-on-dark.svg' = 'src/AIVitals.App/Assets/Brand/signature-on-dark.svg'
    'svg/ai-vitals-signature-white.svg' = 'src/AIVitals.App/Assets/Brand/signature-white.svg'
    'svg/ai-vitals-signature-black.svg' = 'src/AIVitals.App/Assets/Brand/signature-black.svg'
    'svg/ai-vitals-horizontal-color.svg' = 'docs/branding/ai-vitals-horizontal-color.svg'
    'svg/ai-vitals-horizontal-on-dark.svg' = 'docs/branding/ai-vitals-horizontal-on-dark.svg'
    'licenses/IBM-Plex-OFL.txt' = 'docs/branding/IBM-Plex-OFL.txt'
}

foreach ($source in $imports.Keys) {
    if (-not (Test-Path -LiteralPath (Join-Path $kit $source) -PathType Leaf)) {
        throw "Logo kit is missing '$source'. No assets were imported."
    }
}
foreach ($entry in $imports.GetEnumerator()) {
    $destination = Join-Path $repositoryRoot $entry.Value
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $kit $entry.Key) -Destination $destination -Force
}
Write-Output "Imported $($imports.Count) approved logo assets."
