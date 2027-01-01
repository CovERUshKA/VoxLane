[CmdletBinding()]
param(
    [string]$Exe = "$PSScriptRoot/artifacts/standalone/VoxLane.exe",
    [string]$OutFolder = "$PSScriptRoot/artifacts",
    [string]$Compiler = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
)

$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $Exe
$info = $source.VersionInfo
$version = '{0}.{1}.{2}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart
if ($source.Name -ne 'VoxLane.exe' -or $version -eq '0.0.0') { throw 'Expected a versioned VoxLane.exe' }
$folder = [IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFolder))
& $Compiler /Q "/DAppVersion=$version" "/DSourceExe=$($source.FullName)" "/O$($folder.FullName)" "$PSScriptRoot/installer/VoxLane.iss"
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)." }
$setup = Get-Item -LiteralPath (Join-Path $folder.FullName 'VoxLane-Setup.exe')
if ($setup.VersionInfo.FileVersionRaw -ne [version]"$version.0") { throw 'Installer version mismatch.' }
Write-Host "Built $($setup.FullName) ($version)"
