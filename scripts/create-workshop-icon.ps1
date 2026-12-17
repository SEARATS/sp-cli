#requires -Version 7.0
# The supplied VT100 photo is local artwork. Keep the source and generated images out of Git.
param(
    [Parameter(Mandatory)] [string]$Photo,
    [string]$CrimeanTom = (Join-Path $PSScriptRoot '../../crimean-tom')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$stage = Join-Path $root 'artifacts/icon'
$source = Join-Path $stage 'output/sources'
$hash = '8041ABABE6355FE2A3D5F4E722B0947516709ABBB9030DE8113D6F4CCF236A1A'
if ((Get-FileHash -LiteralPath $Photo).Hash -ne $hash) { throw 'Expected the supplied VT100 photo.' }
# Run the unmodified Crimean Tom generator with a private, one-item manifest.
New-Item -ItemType Directory -Force -Path "$stage/scripts","$stage/bridge",$source | Out-Null
Copy-Item -LiteralPath "$CrimeanTom/scripts/create-mod-icons.ps1" -Destination "$stage/scripts" -Force
Copy-Item -LiteralPath $Photo -Destination "$source/sp-cli.jpg" -Force
@{id='sp-cli'; title='SP-CLI'; modDirectory='bridge'; sha256=$hash} |
    ConvertTo-Json -AsArray | Set-Content -LiteralPath "$stage/scripts/mod-icons.sources.json"
& "$stage/scripts/create-mod-icons.ps1" -OutputDirectory "$stage/output"
Copy-Item -LiteralPath "$stage/bridge/thumbnail.jpg" -Destination "$root/src/SeaPower.GameBridge/thumbnail.jpg" -Force
