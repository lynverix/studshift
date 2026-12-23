# Builds dist\studshift: studshift.exe with BSPSource beside it. Needs no installed .NET or Java to run.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$target = Join-Path $root 'dist\studshift'
dotnet publish (Join-Path $root 'src\Studshift.Cli') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $target
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if (-not (Test-Path (Join-Path $target 'bspsrc'))) { Copy-Item (Join-Path $root '.tools\bspsrc') $target -Recurse }
Write-Host "Built $target\studshift.exe"
