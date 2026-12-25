# Ставит NeoRing.apk на телефон по отладке (USB или Wi-Fi) и сразу подключает его к этому компьютеру.
# Нужна разблокированная отладка на телефоне. Если телефонов несколько: install.ps1 -Phone <имя из "adb devices">
param([string]$Phone, [string]$Adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $Phone) {
    $all = @(& $Adb devices | Where-Object { $_ -match "`tdevice$" } | ForEach-Object { ($_ -split "`t")[0] })
    if ($all.Count -ne 1) { throw "Phones found: $($all.Count). Use -Phone <name>." }
    $Phone = $all[0]
}
& $Adb -s $Phone install -r "$root\NeoRing.apk"
if ($LASTEXITCODE) { throw 'Install failed' }
$p = Start-Process "$root\NeoRingLink.exe" -ArgumentList '--pair', "`"$Adb`"", "`"$Phone`"" -Wait -PassThru
if ($p.ExitCode) { throw "Pairing failed: $($p.ExitCode)" }
'OK: installed and paired'
