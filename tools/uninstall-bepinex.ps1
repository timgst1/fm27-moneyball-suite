# Entfernt BepInEx wieder aus dem FM27-Spielordner (Liste aus bepinex-installed-files.txt).
# Danach zusätzlich den Ordner BepInEx\ (Configs, Logs, Interop-Cache) löschen.
$ErrorActionPreference = "Stop"
$game = "C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27"
$list = Join-Path $PSScriptRoot "bepinex-installed-files.txt"

foreach ($rel in Get-Content $list) {
    $p = Join-Path $game $rel
    if (Test-Path $p) { Remove-Item $p -Force -Confirm:$false }
}
foreach ($d in "BepInEx", "dotnet") {
    $p = Join-Path $game $d
    if (Test-Path $p) { Remove-Item $p -Recurse -Force -Confirm:$false }
}
Write-Output "BepInEx entfernt."
