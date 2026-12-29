# Builds dist\studshift: studshift.exe with BSPSource beside it. Needs no installed .NET or Java to run.
param([string]$Target)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $Target) { $Target = Join-Path $root 'dist\studshift' }
dotnet publish (Join-Path $root 'src\Studshift.Cli') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $Target
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if (-not (Test-Path (Join-Path $Target 'bspsrc'))) { Copy-Item (Join-Path $root '.tools\bspsrc') $Target -Recurse }
Write-Host "Built $Target\studshift.exe"
