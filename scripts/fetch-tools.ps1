# Downloads pinned third-party tools into .tools/ and verifies their SHA-256.
param([switch]$IncludeVtfCmd)
$ErrorActionPreference = 'Stop'
$tools = Join-Path $PSScriptRoot '..\.tools'
New-Item -ItemType Directory -Force $tools | Out-Null

function Get-Tool($name, $url, $sha256) {
    $zip = Join-Path $tools "$name.zip"
    if (-not (Test-Path $zip)) { Invoke-WebRequest $url -OutFile $zip -UseBasicParsing }
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $sha256) {
        Remove-Item $zip
        throw "Checksum mismatch for $name"
    }
    Expand-Archive $zip -DestinationPath (Join-Path $tools $name) -Force
}

Get-Tool 'bspsrc' 'https://github.com/ata4/bspsrc/releases/download/v1.4.8/bspsrc-windows.zip' `
    '6297F7FA567ADBAF72738B0A707FF45916EDC920C66543098408E4B9D41EC4A9'

# Test oracle only; GPL, never distributed with Studshift.
if ($IncludeVtfCmd) {
    Get-Tool 'vtfedit' 'https://github.com/Sky-rym/VTFEdit-Reloaded/releases/download/2.1.10/VTFEdit_Reloaded_v2.1.10.zip' `
        '9B221A3F3E00502275F5EDA79305EC4BCB0032DC7905620CD02D4F74992BA4D7'
}
