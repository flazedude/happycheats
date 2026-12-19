#requires -Version 7.0
[CmdletBinding()]
param([string]$GameDirectory='F:\Games\steamapps\steamapps\common\Builder Simulator', [string]$IndependentGameId, [switch]$PayloadUnchanged)
$ErrorActionPreference='Stop'
$bsRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$bsPayload=Join-Path $bsRoot 'payload/builder-simulator'
$bsManifest=Get-Content -LiteralPath (Join-Path $bsPayload 'package.json') -Raw | ConvertFrom-Json
if ($bsManifest.game_id -cne 'builder-simulator' -or $bsManifest.version -cne '1.0.2' -or $bsManifest.build_id -cne '27087116' -or $bsManifest.steam_app_id -ne 1120320 -or $bsManifest.loader.architecture -cne 'win-x64') { throw 'Invalid Builder Simulator payload identity.' }
$bsVerified=Get-Content -LiteralPath (Join-Path $bsRoot 'tools/InspectBuilderSimulator/verified-build.json') -Raw | ConvertFrom-Json
if ($bsManifest.game_assembly_sha256 -ine $bsVerified.assembly_sha256 -or $bsManifest.build_id -cne $bsVerified.steam_build) { throw 'Builder Simulator package targets the wrong assembly.' }
foreach ($bsFile in $bsManifest.files) {
    if ((Get-FileHash -LiteralPath (Join-Path $bsPayload $bsFile.path)).Hash -ine $bsFile.sha256) { throw "Builder Simulator payload hash failed: $($bsFile.path)" }
}
if (Get-ChildItem -LiteralPath $bsPayload -Recurse -File | Where-Object Name -In @('Assembly-CSharp.dll','UnityEngine.dll','Mirror.dll','Newtonsoft.Json.dll')) { throw 'Game assemblies must never be distributed.' }
$bsAssembly=Join-Path $GameDirectory 'Builder Simulator_Data/Managed/Assembly-CSharp.dll'
if ($PayloadUnchanged -and $IndependentGameId -cne 'builder-simulator') {
    Write-Host 'Unchanged Builder Simulator payload: verifying its published package and fixtures; local installed-game compatibility remains a runtime check.'
} elseif ($IndependentGameId -and $IndependentGameId -cne 'builder-simulator') {
    Write-Host "Independent $IndependentGameId release: Builder Simulator payload/fixture checks retained; its unrelated installed-build inspection is out of scope."
} elseif (Test-Path -LiteralPath $bsAssembly) {
    & dotnet run --project (Join-Path $bsRoot 'tools/InspectBuilderSimulator') -c Release -- $bsAssembly
    if ($LASTEXITCODE -ne 0) { throw 'Installed Builder Simulator binding verification failed.' }
} else { Write-Host 'Builder Simulator is not installed on this PC; installed-build binding check skipped.' }
& dotnet build (Join-Path $bsRoot 'tools/AddBuilderSimulator') -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Builder Simulator signed-package setup helper did not compile.' }
Write-Host "Builder Simulator: $($bsManifest.files.Count) payload hashes and offline build checks passed. No game was launched."
