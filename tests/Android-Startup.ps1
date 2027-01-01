# Start a release APK on an unlocked test emulator without clearing app data.
param(
    [Parameter(Mandatory)][ValidatePattern('^emulator-\d+$')][string]$Serial,
    [string]$Apk = "$PSScriptRoot/../VoxLane.apk",
    [string]$Adb = 'adb'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$package = 'io.voxlane.mic'
function Invoke-TestDevice {
    & $Adb -s $Serial @args
}

if ((Invoke-TestDevice shell getprop ro.kernel.qemu) -ne '1') {
    throw 'Select a running Android emulator.'
}
Invoke-TestDevice install -r (Resolve-Path -LiteralPath $Apk).Path
try {
    $start = Invoke-TestDevice shell am start -S -W -n "$package/.MainActivity"
    if (!($start -match '^Status: ok')) { throw ($start -join [Environment]::NewLine) }
    # ActivityManager can report a successful launch before the app crashes.
    $initial = Invoke-TestDevice shell pidof -s $package
    Start-Sleep -Seconds 3
    $ui = (Invoke-TestDevice exec-out uiautomator dump /dev/tty) -join ''
    if (!$initial -or (Invoke-TestDevice shell pidof -s $package) -ne $initial -or
            !$ui.Contains('package="io.voxlane.mic"') -or !$ui.Contains('text="VoxLane"')) {
        throw 'VoxLane did not stay open on its main screen.'
    }
    "VoxLane cold start passed on API $(Invoke-TestDevice shell getprop ro.build.version.sdk)."
} catch {
    Invoke-TestDevice logcat -d -b crash -t 100 |
        Select-String 'io\.voxlane\.mic|Caused by:|FATAL EXCEPTION|PhoneWindow'
    throw
}
