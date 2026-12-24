<#
.SYNOPSIS
    Builds Klip, its installer and its portable version into the artifacts folder.

.DESCRIPTION
    Needs only Windows 10/11 and an internet connection. A missing .NET SDK or Inno Setup
    is downloaded into .tools, without administrator rights. Visual Studio is not required.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\build.ps1
    Builds artifacts\Klip<version>-setup-x64.exe and artifacts\Klip<version>-portable-x64.zip

.EXAMPLE
    .\build.ps1 -Arch all
    The same for x64, x86 (32-bit) and ARM64.

.EXAMPLE
    .\build.ps1 -Run
    Builds, then starts Klip.

.EXAMPLE
    .\build.ps1 -Run -SkipInstaller
    Quick build and start while developing.

.EXAMPLE
    .\build.ps1 -Bump Minor
    1.0.0 -> 1.0.1 (small change). "-Bump Major" makes 1.0.1 -> 1.1.0 (big change).
    Starts a new section in CHANGELOG.md. Its newest version is the version of Klip.
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'x86', 'arm64', 'all')] [string] $Arch = 'x64',
    [ValidateSet('None', 'Major', 'Minor')] [string] $Bump = 'None',
    [string] $Version,  # Another version than the newest one in CHANGELOG.md.
    [switch] $Run,
    [switch] $Test,
    [switch] $SkipInstaller
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'  # The progress bar makes downloads very slow in Windows PowerShell.
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$InnoVersion = '6.7.3'
$Root = $PSScriptRoot
$Tools = Join-Path $Root '.tools'
$Artifacts = Join-Path $Root 'artifacts'
$Changelog = Join-Path $Root 'CHANGELOG.md'
$Project = Join-Path $Root 'src/Klip/Klip.csproj'

function Write-Step([string] $Text) { Write-Host "`n==> $Text" -ForegroundColor Yellow }

function Assert-ExitCode([string] $What) {
    if ($LASTEXITCODE -ne 0) { throw "$What failed with exit code $LASTEXITCODE." }
}

function Test-Sdk([string] $Exe) {
    $found = @(& $Exe --list-sdks | Where-Object { [int](($_ -split '\.')[0]) -ge 10 })
    return $found.Count -gt 0
}

function Get-Dotnet {
    $installed = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($installed -and (Test-Sdk $installed.Source)) { return $installed.Source }

    $folder = Join-Path $Tools 'dotnet'
    $exe = Join-Path $folder 'dotnet.exe'
    if (-not (Test-Path $exe) -or -not (Test-Sdk $exe)) {
        Write-Step 'Downloading the .NET 10 SDK (only once)'
        New-Item -ItemType Directory -Force $Tools | Out-Null
        $script = Join-Path $Tools 'dotnet-install.ps1'
        Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile $script -UseBasicParsing
        & powershell -NoProfile -ExecutionPolicy Bypass -File $script -Channel 10.0 -InstallDir $folder -NoPath | Out-Host
        Assert-ExitCode 'Installing the .NET SDK'
    }
    $env:DOTNET_ROOT = $folder
    return $exe
}

function Get-InnoCompiler {
    $folder = Join-Path $Tools "innosetup-$InnoVersion"
    $exe = Join-Path $folder 'tools/ISCC.exe'
    if (-not (Test-Path $exe)) {
        Write-Step "Downloading Inno Setup $InnoVersion (only once)"
        New-Item -ItemType Directory -Force $Tools | Out-Null
        $zip = Join-Path $Tools 'innosetup.zip'
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/tools.innosetup/$InnoVersion/tools.innosetup.$InnoVersion.nupkg" -OutFile $zip -UseBasicParsing
        Expand-Archive $zip -DestinationPath $folder -Force
        Remove-Item $zip
    }
    return $exe
}

# ---- Version ----

$newest = [regex]::Match([IO.File]::ReadAllText($Changelog), '(?m)^## (\d+\.\d+\.\d+)')
if (-not $Version) { $Version = $newest.Groups[1].Value }
if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)$') { throw "The newest section of CHANGELOG.md must start like '## 1.2.3'." }
if ($Bump -ne 'None') {
    $old = $version
    if ($Bump -eq 'Major') { $version = '{0}.{1}.0' -f $Matches[1], ([int]$Matches[2] + 1) }
    else { $version = '{0}.{1}.{2}' -f $Matches[1], $Matches[2], ([int]$Matches[3] + 1) }
    $text = [IO.File]::ReadAllText($Changelog)
    $line = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $section = "## $version ($(Get-Date -Format 'yyyy-MM-dd'))$line$line"
    [IO.File]::WriteAllText($Changelog, $text.Insert($newest.Index, $section))
    Write-Host "Version $old -> $version. Describe it in CHANGELOG.md."
}

# ---- Build ----

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$dotnet = Get-Dotnet

if ($Test) {
    Write-Step 'Running tests'
    & $dotnet test (Join-Path $Root 'tests/Klip.Tests/Klip.Tests.csproj') --nologo
    Assert-ExitCode 'Tests'
}

function Build-App([string] $Arch) {
    Write-Step "Building Klip $version ($Arch)"
    $publish = Join-Path $Artifacts "app-$Arch"

    # A running copy started from here would lock the files. With -Run, an installed copy has to go
    # too: Klip allows one instance, so the old one would show up instead of the new build.
    $running = @(Get-Process -Name Klip -ErrorAction SilentlyContinue |
        Where-Object { $Run -or ($_.Path -and $_.Path.StartsWith($publish, [StringComparison]::OrdinalIgnoreCase)) })
    if ($running.Count -gt 0) {
        $running | Stop-Process -Force
        $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
    }

    if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
    $platform = @{ x64 = 'x64'; x86 = 'x86'; arm64 = 'ARM64' }[$Arch]
    & $dotnet publish $Project -c Release -r "win-$Arch" "-p:Platform=$platform" "-p:Version=$version" -p:DebugType=none -o $publish --nologo | Out-Host
    Assert-ExitCode "Build ($Arch)"

    foreach ($file in 'Klip.exe', 'Klip.pri', 'Assets/Klip.ico', 'Microsoft.ui.xaml.dll') {
        if (-not (Test-Path (Join-Path $publish $file))) { throw "The build output is incomplete: $file is missing." }
    }
    return $publish
}

function Build-Installer([string] $Arch, [string] $Publish) {
    $iscc = Get-InnoCompiler
    Write-Step "Building the installer ($Arch)"
    & $iscc /Qp "/DAppVersion=$version" "/DArch=$Arch" "/DSourceDir=$Publish" "/DOutputDir=$Artifacts" (Join-Path $Root 'installer/Klip.iss') | Out-Host
    Assert-ExitCode "Inno Setup ($Arch)"
    return Get-Item (Join-Path $Artifacts "Klip$version-setup-$Arch.exe")
}

# The same files in a zip. The marker file makes Klip keep its data in its own folder.
function Build-Portable([string] $Arch, [string] $Publish) {
    Write-Step "Building the portable version ($Arch)"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stage = Join-Path $Artifacts "portable-$Arch"
    $zip = Join-Path $Artifacts "Klip$version-portable-$Arch.zip"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    if (Test-Path $zip) { Remove-Item $zip -Force }
    New-Item -ItemType Directory -Force $stage | Out-Null
    Copy-Item $Publish (Join-Path $stage 'Klip') -Recurse
    Set-Content (Join-Path $stage 'Klip/portable.txt') @(
        'Klip keeps your history and settings in the folder "Data" next to this file.'
        'Without this file, Klip uses %LOCALAPPDATA%\Klip, like the installed version.'
        'To update, extract the new version over this folder. "Data" stays.') -Encoding ASCII
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    Remove-Item $stage -Recurse -Force
    return Get-Item $zip
}

$ready = @()
$start = $null
foreach ($one in $(if ($Arch -eq 'all') { 'x64', 'x86', 'arm64' } else { $Arch })) {
    $publish = Build-App $one
    if (-not $start) { $start = Join-Path $publish 'Klip.exe' }
    if (-not $SkipInstaller) {
        $ready += Build-Installer $one $publish
        $ready += Build-Portable $one $publish
    }
}

if ($ready.Count -gt 0) {
    Write-Host "`nReady in $Artifacts" -ForegroundColor Green
    foreach ($file in $ready) { Write-Host ("  {0,-34} {1,6:N1} MB" -f $file.Name, ($file.Length / 1MB)) -ForegroundColor Green }
}

if ($Run) {
    Write-Step 'Starting Klip'
    Start-Process $start
}
