# Schickt Befehle an das MoneyballSuite-Plugin und gibt die Antworten aus.
# Beispiel: .\tools\fmcmd.ps1 "texts Spielstand" "click Spielstand laden"
param([Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$Commands)
$TimeoutSec = 15

$dir = "C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27\BepInEx\config\MoneyballSuite"
$cmd = Join-Path $dir "cmd.txt"
$res = Join-Path $dir "result.txt"
$enc = New-Object Text.UTF8Encoding($false)

foreach ($c in $Commands) {
    $before = if (Test-Path $res) { (Get-Item $res).Length } else { 0 }
    [IO.File]::WriteAllText($cmd, $c + "`n", $enc)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 300
        if ((Test-Path $res) -and (Get-Item $res).Length -gt $before -and -not (Test-Path $cmd)) { break }
    }
    Start-Sleep -Milliseconds 200
    $fs = [IO.File]::Open($res, 'Open', 'Read', 'ReadWrite')
    $fs.Seek($before, 'Begin') | Out-Null
    $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
    $sr.ReadToEnd()
    $sr.Close()
}
