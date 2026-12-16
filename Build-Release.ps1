[CmdletBinding()]
param(
    [string]$Wix = 'wix',
    [switch]$SignUpdate
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'DK.EzLogoMaker.csproj'
$version = ([xml](Get-Content -Raw $project)).Project.PropertyGroup.Version
$publish = Join-Path $PSScriptRoot 'publish/win-x64'
$release = Join-Path $PSScriptRoot "publish/$version"
New-Item -Type Directory -Path $release -Force | Out-Null
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $publish
if ($LASTEXITCODE) { throw '앱 게시 실패' }

$name = 'DK-Ez-Logo-Maker-win-x64.msi'
$installer = Join-Path $release $name
# The managed PE contains the same Win32 icon group as the bundled EXE, without its runtime payload.
$iconSource = Join-Path $PSScriptRoot 'bin/Release/net10.0-windows/win-x64/DK Ez Logo Maker.dll'
& $Wix build (Join-Path $PSScriptRoot 'installer/Product.wxs') -arch x64 -d "AppVersion=$version" -d "PublishDir=$publish" -d "EditorIconSource=$iconSource" -intermediateFolder (Join-Path $PSScriptRoot 'obj/installer') -o $installer
if ($LASTEXITCODE) { throw 'MSI 빌드 실패' }
if ($SignUpdate) { & "$PSScriptRoot/Sign-Update.ps1" }
Write-Output $installer
