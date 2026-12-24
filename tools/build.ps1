# Builds Builds/VrPlayer-<version>.apk. The version goes up by 0.1 once the previous one was uploaded.
param([string]$UnityVersion = '6000.0.85f2', [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$unity = (Get-ChildItem "C:\Program Files\Unity\Hub\Editor\$UnityVersion\Editor\Unity.exe", "$env:LOCALAPPDATA\Unity\Editors\$UnityVersion\Editor\Unity.exe" -ErrorAction SilentlyContinue | Select-Object -First 1).FullName
if (-not $unity) { throw "Unity $UnityVersion not found" }

function Invoke-Unity([string[]]$Extra, [string]$Log) {
    $arguments = @('-batchmode', '-projectPath', "`"$root`"", '-buildTarget', 'Android', '-logFile', "`"$root\$Log`"") + $Extra
    # Not -Wait: that also waits for the adb server Unity leaves running.
    $process = Start-Process $unity -ArgumentList $arguments -PassThru -NoNewWindow
    $null = $process.Handle   # otherwise ExitCode is empty after WaitForExit
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Unity failed with exit code $($process.ExitCode); see $Log" }
}

if ($Test) {
    Invoke-Unity @('-runTests', '-testPlatform', 'EditMode', '-testResults', "`"$root\test-results.xml`"") 'test.log'
    return
}

$state = Get-Content "$root\version.json" -Raw | ConvertFrom-Json
$tenths = [int][math]::Round([double]::Parse($state.version, [cultureinfo]::InvariantCulture) * 10)
if ($state.uploaded) { $tenths++ }
$version = "{0}.{1}" -f [math]::Floor($tenths / 10), ($tenths % 10)

Invoke-Unity @('-quit', '-executeMethod', 'VrPlayer.EditorTools.BuildScript.BuildAndroid', '-appVersion', $version) 'build.log'
if (-not (Test-Path "$root\Builds\VrPlayer-$version.apk")) { throw "No APK produced; see build.log" }
"{ `"version`": `"$version`", `"uploaded`": false }" | Set-Content -Encoding ascii "$root\version.json"
"Built Builds\VrPlayer-$version.apk"
