# PowerShell 7, Visual Studio C++ x64 toolchain, Windows SDK, .NET 10 SDK.
param(
    [switch] $FrameworkDependent,
    [switch] $SkipNative
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (!$IsWindows) { throw 'Windows x64 is required.' }
Push-Location $PSScriptRoot
try {
    if (!$SkipNative) { & "$PSScriptRoot/native/build.cmd" }
    if (!(Test-Path native/MixDeckMic.dll)) { throw 'Build the MixDeckMic module first.' }
    if (!(Test-Path VoxLane.apk)) { throw 'Build Android first or supply a verified VoxLane.apk in the repository root.' }
        $mode = if ($FrameworkDependent) { 'framework' } else { 'standalone' }
        $self = if ($FrameworkDependent) { 'false' } else { 'true' }
    # Leave assemblies file-backed so idle receivers do not keep decompressed copies in private RAM.
    & dotnet publish "VoxLane/VoxLane.csproj" -c Release -r win-x64 --self-contained $self -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:UseSharedCompilation=false -p:DebugType=None -p:DebugSymbols=false -o "artifacts/$mode"
} finally { Pop-Location }
