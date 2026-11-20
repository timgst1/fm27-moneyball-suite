# Baut das Plugin, startet FM27 neu, lädt den letzten Spielstand und öffnet optional einen Bildschirm.
# Achtung: beendet fm.exe hart – nur verwenden, wenn ungespeicherter Fortschritt egal ist.
param([string[]]$Then = @())

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot
Stop-Process -Name fm -Force -Confirm:$false -ErrorAction SilentlyContinue
Start-Sleep 3

$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
$build = & "C:\Program Files\dotnet\dotnet.exe" build "$root\plugin\MoneyballSuite" -c Release -v q --nologo 2>&1
if ($LASTEXITCODE -ne 0) { $build | Select-String "error"; throw "Build fehlgeschlagen" }

Start-Process "steam://rungameid/4530370"
$log = "C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27\BepInEx\config\MoneyballSuite\result.txt"
# warten bis das Plugin antwortet und der Startbildschirm da ist
$deadline = (Get-Date).AddSeconds(150)
do {
    Start-Sleep 5
    $r = & "$PSScriptRoot\fmcmd.ps1" "texts Zuletzt gespeichert"
} until (($r -match "Zuletzt gespeichert'") -or (Get-Date) -gt $deadline)

& "$PSScriptRoot\fmcmd.ps1" "click Schalke 04" | Out-Null
$deadline = (Get-Date).AddSeconds(120)
do {
    Start-Sleep 5
    $r = & "$PSScriptRoot\fmcmd.ps1" "texts Fortfahren"
} until (($r -match "'Fortfahren'") -or (Get-Date) -gt $deadline)
Start-Sleep 3

foreach ($c in $Then) { & "$PSScriptRoot\fmcmd.ps1" $c; Start-Sleep 4 }
"FM bereit."
