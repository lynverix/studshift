# Builds dist\studshift-<version>-win-x64.zip for a GitHub release: the exe, BSPSource and the licences, nothing else.
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$zip = Join-Path $root "dist\studshift-$Version-win-x64.zip"
if (Test-Path $zip) { throw "$zip already exists." }
# A new folder each time, so nothing left over from earlier builds gets in.
$stage = Join-Path ([IO.Path]::GetTempPath()) "studshift-release-$([guid]::NewGuid())\studshift"
& (Join-Path $PSScriptRoot 'publish.ps1') -Target $stage
$licences = New-Item -ItemType Directory (Join-Path $stage 'licenses')
Copy-Item (Join-Path $root 'licenses\*') $licences
Move-Item (Join-Path $stage 'better_profanity-LICENSE.txt') $licences
$dotnet = Split-Path (Get-Command dotnet).Source
Copy-Item (Join-Path $dotnet 'LICENSE.txt') (Join-Path $licences 'dotnet-LICENSE.txt')
Copy-Item (Join-Path $dotnet 'ThirdPartyNotices.txt') (Join-Path $licences 'dotnet-ThirdPartyNotices.txt')
Compress-Archive $stage $zip
Write-Host "Built $zip"
