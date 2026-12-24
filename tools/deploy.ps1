# Installs the last built APK over wireless debugging and marks that version as uploaded.
# First time: -PairAddress ip:port -PairingCode 123456 (from "Pair device with pairing code"),
# and -Address ip:port from the main Wireless debugging screen.
param([string]$PairAddress, [string]$PairingCode, [Parameter(Mandatory)][string]$Address)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
if (-not (Test-Path $adb)) { throw "adb not found at $adb" }

if ($PairAddress) {
    & $adb pair $PairAddress $PairingCode
    if ($LASTEXITCODE -ne 0) { throw 'Pairing failed' }
}
& $adb connect $Address
$state = Get-Content "$root\version.json" -Raw | ConvertFrom-Json
& $adb -s $Address install -r "$root\Builds\VrPlayer-$($state.version).apk"
if ($LASTEXITCODE -ne 0) { throw 'Install failed' }
"{ `"version`": `"$($state.version)`", `"uploaded`": true }" | Set-Content -Encoding ascii "$root\version.json"
& $adb -s $Address shell monkey -p com.vrviewer.advanced -c android.intent.category.LAUNCHER 1 | Out-Null
"Installed version $($state.version)"
