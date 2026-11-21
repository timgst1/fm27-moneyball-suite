# Baut das Plugin, startet FM27 neu, lädt den letzten Spielstand und öffnet optional einen Bildschirm.
# Achtung: beendet fm.exe hart – nur verwenden, wenn ungespeicherter Fortschritt egal ist.
param([string[]]$Then = @(), [string]$Tile = "SV Ried")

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

Start-Sleep 15  # Kachel ist erst nach einigen Sekunden bedienbar
& "$PSScriptRoot\fmcmd.ps1" "click $Tile" | Out-Null
$deadline = (Get-Date).AddSeconds(150)
$lastClick = Get-Date
do {
    Start-Sleep 5
    $r = & "$PSScriptRoot\fmcmd.ps1" "texts Spielerdatenbank"
    # Startbildschirm noch da? (Klick kam zu früh) → erneut klicken
    if (-not ($r -match "'Spielerdatenbank'") -and ((Get-Date) - $lastClick).TotalSeconds -gt 40) {
        $s = & "$PSScriptRoot\fmcmd.ps1" "texts Zuletzt gespeichert"
        if ($s -match "Zuletzt gespeichert'") { & "$PSScriptRoot\fmcmd.ps1" "click $Tile" | Out-Null; $lastClick = Get-Date }
    }
} until (($r -match "'Spielerdatenbank'") -or (Get-Date) -gt $deadline)
Start-Sleep 3

foreach ($c in $Then) { & "$PSScriptRoot\fmcmd.ps1" $c; Start-Sleep 4 }
"FM bereit."
