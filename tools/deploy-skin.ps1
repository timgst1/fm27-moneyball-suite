# Kopiert den Skin in den FM27-Skin-Ordner (Documents\Sports Interactive\Football Manager 27\skins).
param(
    [string]$SkinName = "MoneyballSuite"
)

$ErrorActionPreference = "Stop"
$source = Join-Path $PSScriptRoot "..\skin\$SkinName"
$docs = [Environment]::GetFolderPath('MyDocuments')
$fmUser = Join-Path $docs "Sports Interactive\Football Manager 27"

if (-not (Test-Path $fmUser)) {
    throw "FM27-Nutzerordner nicht gefunden: $fmUser (FM27 einmal starten)."
}

$target = Join-Path $fmUser "skins\$SkinName"
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $source "*") $target -Recurse -Force
Write-Output "Skin deployed -> $target"
