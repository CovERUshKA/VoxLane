# Windows PowerShell 5.1 or PowerShell 7 on Windows. The source EXE is never executed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('VoxLane','MixDeck')][string]$App,
    [Parameter(Mandatory)][string]$Exe,
    [Parameter(Mandatory)][string]$OutFile,
    [Parameter(Mandatory)][ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')][string]$Version
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $Exe
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
if ($source.Extension -ne '.exe' -or $source.Length -lt 1 -or $source.Length -gt [int]::MaxValue -or
    [IO.Path]::GetExtension($destination) -ne '.msi') { throw 'Expected an input .exe and output .msi.' }
$v = [Version]$Version
if ($v.Major -gt 255 -or $v.Minor -gt 255 -or $v.Build -gt 65535) { throw 'Version exceeds Windows Installer limits.' }
$Version = $v.ToString(3)
$App = if ($App -eq 'VoxLane') { 'VoxLane' } else { 'MixDeck' }
$family, $component, $base = if ($App -eq 'VoxLane') {
    '{FCA7C02C-0FB6-44E7-A2F1-4D8DF9778BD4}', '{0D167B92-3328-4F17-B669-3D0259A5A791}', '9B2660A7-BDCB-4D9D-8752-9DC1'
} else {
    '{81360031-AB39-4BDF-91AF-E134615A13A1}', '{7D4B1039-7E55-4EC0-BE9B-987D1A78F0C7}', '1A11D683-DBFE-4043-BD17-CF49'
}
# ProductCode is stable per version. UpgradeCode and ComponentId are stable across releases.
$product = '{' + $base + $v.Major.ToString('X2') + $v.Minor.ToString('X2') + $v.Build.ToString('X4') + '}'
[void][guid]::ParseExact($product,'B')
$parent = [IO.Path]::GetDirectoryName($destination)
[void][IO.Directory]::CreateDirectory($parent)
$temp = [IO.Path]::Combine($parent, '.msi-build-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$package = [IO.Path]::Combine($temp, 'build.msi')
$cab = [IO.Path]::Combine($temp, 'payload.cab')
$check = [IO.Path]::Combine($temp, 'verify.cab')
$expanded = [IO.Path]::Combine($temp, 'verified.exe')
$staged = [IO.Path]::Combine($temp, 'AppExe')

function Invoke-MsiMember($Object, [string]$Name, [object[]]$Values=@(), [string]$Mode='InvokeMethod') {
    $Object.GetType().InvokeMember($Name, $Mode, $null, $Object, $Values)
}
function Close-MsiObject($Object) {
    if ($null -ne $Object) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($Object) }
}
function Invoke-MsiSql([string]$Sql, $Record=$null, [switch]$Fetch) {
    $view = Invoke-MsiMember $db OpenView @($Sql)
    try {
        if ($null -eq $Record) { [void](Invoke-MsiMember $view Execute) }
        else { [void](Invoke-MsiMember $view Execute @($Record)) }
        if ($Fetch) { Invoke-MsiMember $view Fetch }
    } catch { throw "MSI SQL failure ($Sql) $($_.Exception.Message)" }
    finally { Close-MsiObject $view }
}
function Add-MsiRow([string]$Table, [object[]]$Values) {
    $record = Invoke-MsiMember $installer CreateRecord @($Values.Count)
    try {
        for ($i=0; $i -lt $Values.Count; ++$i) {
            $value = $Values[$i]
            if ($null -eq $value) { continue }
            if ($Table -eq '_Streams' -and $i -eq 1) {
                Invoke-MsiMember $record SetStream @(2, $value)
            } elseif ($value -is [int]) {
                Invoke-MsiMember $record IntegerData @(($i+1),$value) SetProperty
            } else {
                Invoke-MsiMember $record StringData @(($i+1),[string]$value) SetProperty
            }
        }
        $names = ($columns[$Table] | ForEach-Object { '`'+$_+'`' }) -join ','
        $marks = (@('?') * $Values.Count) -join ','
        Invoke-MsiSql ('INSERT INTO `'+$Table+'` ('+$names+') VALUES ('+$marks+')') $record
    } finally { Close-MsiObject $record }
}
function Assert-MsiValue([string]$Query,[string]$Expected) {
    $row = Invoke-MsiSql $Query -Fetch
    try {
        if ($null -eq $row -or (Invoke-MsiMember $row StringData @(1) GetProperty) -cne $Expected) {
            throw "Validation failed ($Query)"
        }
    } finally { Close-MsiObject $row }
}
$db = $summary = $installer = $null
try {
    [IO.File]::Copy($source.FullName,$staged)
    & "$env:SystemRoot\System32\makecab.exe" /D CompressionType=MSZIP $staged $cab | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'makecab failed' }
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $db = Invoke-MsiMember $installer OpenDatabase @($package,3)
    $columns = @{ _Streams=@('Name','Data') }
    # Column sizes and key order follow the Windows Installer standard schema.
    $schema = @(
        'Property|Property CHAR(72) NOT NULL,Value CHAR(0) NOT NULL LOCALIZABLE|Property',
        'Directory|Directory CHAR(72) NOT NULL,Directory_Parent CHAR(72),DefaultDir CHAR(255) NOT NULL LOCALIZABLE|Directory',
        'Component|Component CHAR(72) NOT NULL,ComponentId CHAR(38),Directory_ CHAR(72) NOT NULL,Attributes SHORT NOT NULL,Condition CHAR(255),KeyPath CHAR(72)|Component',
        'Feature|Feature CHAR(38) NOT NULL,Feature_Parent CHAR(38),Title CHAR(64) LOCALIZABLE,Description CHAR(255) LOCALIZABLE,Display SHORT,Level SHORT NOT NULL,Directory_ CHAR(72),Attributes SHORT NOT NULL|Feature',
        'FeatureComponents|Feature_ CHAR(38) NOT NULL,Component_ CHAR(72) NOT NULL|Feature_,Component_',
        'File|File CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) NOT NULL LOCALIZABLE,FileSize LONG NOT NULL,Version CHAR(72),Language CHAR(20),Attributes SHORT,Sequence SHORT NOT NULL|File',
        'Media|DiskId SHORT NOT NULL,LastSequence SHORT NOT NULL,DiskPrompt CHAR(64) LOCALIZABLE,Cabinet CHAR(255),VolumeLabel CHAR(32),Source CHAR(72)|DiskId',
        'Shortcut|Shortcut CHAR(72) NOT NULL,Directory_ CHAR(72) NOT NULL,Name CHAR(128) NOT NULL LOCALIZABLE,Component_ CHAR(72) NOT NULL,Target CHAR(72) NOT NULL,Arguments CHAR(255),Description CHAR(255) LOCALIZABLE,Hotkey SHORT,Icon_ CHAR(72),IconIndex SHORT,ShowCmd SHORT,WkDir CHAR(72),DisplayResourceDLL CHAR(255),DisplayResourceId SHORT,DescriptionResourceDLL CHAR(255),DescriptionResourceId SHORT|Shortcut',
        'Registry|Registry CHAR(72) NOT NULL,Root SHORT NOT NULL,Key CHAR(255) NOT NULL LOCALIZABLE,Name CHAR(255) LOCALIZABLE,Value CHAR(0) LOCALIZABLE,Component_ CHAR(72) NOT NULL|Registry',
        'RemoveFile|FileKey CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) LOCALIZABLE,DirProperty CHAR(72) NOT NULL,InstallMode SHORT NOT NULL|FileKey',
        'Upgrade|UpgradeCode CHAR(38) NOT NULL,VersionMin CHAR(20),VersionMax CHAR(20),Language CHAR(255),Attributes LONG NOT NULL,Remove CHAR(255),ActionProperty CHAR(72) NOT NULL|UpgradeCode,VersionMin,VersionMax,Language,Attributes',
        'LaunchCondition|Condition CHAR(255) NOT NULL,Description CHAR(255) NOT NULL LOCALIZABLE|Condition',
        'InstallExecuteSequence|Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT|Action',
        'InstallUISequence|Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT|Action'
    )
    foreach ($line in $schema) {
        $table,$definition,$key = $line.Split('|')
        $columns[$table] = @($definition.Split(',') | ForEach-Object { $_.Split(' ')[0] })
        $ddl = ($definition.Split(',') | ForEach-Object { $_ -replace '^(\w+) ','`$1` ' }) -join ','
        $pk = ($key.Split(',') | ForEach-Object { '`'+$_+'`' }) -join ','
        Invoke-MsiSql ('CREATE TABLE `'+$table+'` ('+$ddl+' PRIMARY KEY '+$pk+')')
    }
    $properties = [ordered]@{
        ProductCode=$product; UpgradeCode=$family; ProductName=$App; ProductVersion=$Version
        Manufacturer='CovERUshKA'; ProductLanguage='1033'; INSTALLLEVEL='1'; ARPNOMODIFY='1'
        SecureCustomProperties='PREVIOUSVERSION;NEWERVERSION'
        ARPURLINFOABOUT="https://github.com/CovERUshKA/$App"
    }
    foreach ($key in $properties.Keys) { Add-MsiRow Property @($key,$properties[$key]) }
    Add-MsiRow LaunchCondition @('Installed OR (VersionNT64 AND NOT ALLUSERS)','Run this per-user package on 64-bit Windows.')
    Add-MsiRow LaunchCondition @('Installed OR NOT NEWERVERSION',"A newer version of $App is already installed.")
    Add-MsiRow Upgrade @($family,$null,$Version,$null,0,$null,'PREVIOUSVERSION')
    Add-MsiRow Upgrade @($family,$Version,$null,$null,2,$null,'NEWERVERSION')
    Add-MsiRow Directory @('TARGETDIR',$null,'SourceDir')
    Add-MsiRow Directory @('LocalAppDataFolder','TARGETDIR','.')
    Add-MsiRow Directory @('AppPrograms','LocalAppDataFolder','Programs')
    Add-MsiRow Directory @('AppFolder','AppPrograms',$App)
    Add-MsiRow Directory @('ProgramMenuFolder','TARGETDIR','.')
    Add-MsiRow Feature @('Main',$null,$App,$null,1,1,'AppFolder',8)
    Add-MsiRow Component @('MainApp',$component,'AppFolder',260,$null,'UserInstallMarker')
    Add-MsiRow FeatureComponents @('Main','MainApp')
    # ICE38/43 require an HKCU component key path for a per-user shortcut.
    Add-MsiRow Registry @('UserInstallMarker',1,"Software\CovERUshKA\Installer\$App",'ProductCode','[ProductCode]','MainApp')
    $info = $source.VersionInfo
    $fileVersion = '{0}.{1}.{2}.{3}' -f $info.FileMajorPart,$info.FileMinorPart,$info.FileBuildPart,$info.FilePrivatePart
    Add-MsiRow File @('AppExe','MainApp',"$App.exe",[int]$source.Length,$fileVersion,'0',16384,1)
    Add-MsiRow Media @(1,1,$null,'#payload.cab',$null,$null)
    Add-MsiRow _Streams @('payload.cab',$cab)
    Add-MsiRow Shortcut @('StartMenu','ProgramMenuFolder',$App,'MainApp','[#AppExe]',$null,$App,$null,$null,$null,1,'AppFolder',$null,$null,$null,$null)
    Add-MsiRow RemoveFile @('EmptyAppFolder','MainApp',$null,'AppFolder',2)
    $actions = [ordered]@{
        FindRelatedProducts=25; LaunchConditions=100; ValidateProductID=700; CostInitialize=800
        FileCost=900; CostFinalize=1000; InstallValidate=1400; InstallInitialize=1500
        RemoveExistingProducts=1501; ProcessComponents=1600; UnpublishFeatures=1800
        RemoveRegistryValues=2600; RemoveShortcuts=3200; RemoveFiles=3500; RemoveFolders=3600
        CreateFolders=3700; InstallFiles=4000; CreateShortcuts=4500; WriteRegistryValues=5000
        RegisterUser=6000; RegisterProduct=6100; PublishFeatures=6300; PublishProduct=6400; InstallFinalize=6600
    }
    foreach ($action in $actions.Keys) {
        $seq = $actions[$action]
        Add-MsiRow InstallExecuteSequence @($action,$null,$seq)
        if ($seq -le 1000) { Add-MsiRow InstallUISequence @($action,$null,$seq) }
    }
    Add-MsiRow InstallUISequence @('ExecuteAction',$null,1300)
    $summary = Invoke-MsiMember $db SummaryInformation @(20) GetProperty
    $meta = @{1=1252;2='Installation Database';3=$App;4='CovERUshKA';5='Installer';7='x64;1033'
              9=[guid]::NewGuid().ToString('B').ToUpperInvariant();14=500;15=10;18='Windows Installer';19=2}
    foreach ($id in $meta.Keys) { Invoke-MsiMember $summary Property @([int]$id,$meta[$id]) SetProperty }
    Invoke-MsiMember $summary Persist
    Close-MsiObject $summary
    $summary = $null
    Invoke-MsiMember $db Commit
    Close-MsiObject $db
    $db = $null

    # Read-only validation. Never install, repair, launch or register the application.
    $db = Invoke-MsiMember $installer OpenDatabase @($package,0)
    Assert-MsiValue "SELECT ``Value`` FROM ``Property`` WHERE ``Property``='ProductCode'" $product
    Assert-MsiValue "SELECT ``Value`` FROM ``Property`` WHERE ``Property``='UpgradeCode'" $family
    Assert-MsiValue 'SELECT `FileName` FROM `File`' "$App.exe"
    Assert-MsiValue 'SELECT `Target` FROM `Shortcut`' '[#AppExe]'
    Assert-MsiValue 'SELECT `Cabinet` FROM `Media`' '#payload.cab'
    $row = Invoke-MsiSql "SELECT ``Data`` FROM ``_Streams`` WHERE ``Name``='payload.cab'" -Fetch
    $stream = [IO.File]::Create($check)
    try {
        $latin = [Text.Encoding]::GetEncoding(28591)
        while ($true) {
            $block = Invoke-MsiMember $row ReadStream @(1,262144,1)
            if ([string]::IsNullOrEmpty($block)) { break }
            $bytes = $latin.GetBytes($block)
            $stream.Write($bytes,0,$bytes.Length)
        }
    } finally { $stream.Dispose(); Close-MsiObject $row }
    Close-MsiObject $db
    $db = $null
    if ((Get-FileHash -LiteralPath $cab).Hash -ne (Get-FileHash -LiteralPath $check).Hash) { throw 'Embedded cabinet differs.' }
    & "$env:SystemRoot\System32\expand.exe" $check $expanded | Out-Null
    if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $source.FullName).Hash -ne (Get-FileHash -LiteralPath $expanded).Hash) {
        throw 'Extracted EXE differs.'
    }
    [IO.File]::Copy($package,$destination,$true)
    Write-Output "Validated $destination ($Version) $product"
} finally {
    Close-MsiObject $summary
    Close-MsiObject $db
    Close-MsiObject $installer
    foreach ($file in @($staged,$cab,$check,$expanded,$package)) {
        if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
    if ([IO.Directory]::Exists($temp)) { [IO.Directory]::Delete($temp,$false) }
}
