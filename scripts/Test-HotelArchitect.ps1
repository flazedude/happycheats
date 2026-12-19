[CmdletBinding()]
param([string]$Python)
$ErrorActionPreference='Stop'
$hcRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$Python) {
    $hcBundled=Join-Path $env:USERPROFILE '.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe'
    $Python=if (Test-Path -LiteralPath $hcBundled) { $hcBundled } else { 'python' }
}
& $Python (Join-Path $hcRoot 'modules\hotel-architect\tests\run.py')
if ($LASTEXITCODE -ne 0) { throw 'HotelArchitect Lua test suite failed.' }
$hcPackage=Join-Path $hcRoot 'payload\hotel-architect'
$hcManifest=Get-Content -LiteralPath (Join-Path $hcPackage 'package.json') -Raw | ConvertFrom-Json
if ($hcManifest.schema_version -ne 1 -or $hcManifest.game_id -ne 'hotel-architect' -or $hcManifest.version -ne '0.1.1' -or $hcManifest.app_id -ne '1602000' -or $hcManifest.steam_build -ne '27441834' -or $hcManifest.game_executable_sha256 -ne 'CBD910A1222E4D6F4C430749C903F15B88037665B937B9E2F21BE121BCDA79A2' -or $hcManifest.files.Count -ne 8) { throw 'Unexpected HotelArchitect payload manifest.' }
if (@($hcManifest.files.path | Sort-Object -Unique).Count -ne 8) { throw 'Duplicate HotelArchitect payload path.' }
foreach($hcFile in $hcManifest.files) {
    $hcPath=[IO.Path]::GetFullPath((Join-Path $hcPackage $hcFile.path))
    if (!$hcPath.StartsWith($hcPackage+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'HotelArchitect payload path escapes its root.' }
    if ((Get-FileHash -LiteralPath $hcPath -Algorithm SHA256).Hash -ne $hcFile.sha256) { throw "HotelArchitect payload hash mismatch: $($hcFile.path)" }
}
$hcMod=Join-Path $hcPackage 'HotelArchitect\Binaries\Win64\ue4ss\Mods\HappyCheatsHotelArchitect'
foreach($hcScript in @('main','bindings','protocol')) {
    if ((Get-FileHash -LiteralPath (Join-Path $hcMod "Scripts\$hcScript.lua")).Hash -ne (Get-FileHash -LiteralPath (Join-Path $hcRoot "modules\hotel-architect\Scripts\$hcScript.lua")).Hash) { throw "Stale HotelArchitect payload: $hcScript" }
}
$hcSettings=Get-Content -LiteralPath (Join-Path $hcPackage 'HotelArchitect\Binaries\Win64\ue4ss\UE4SS-settings.ini') -Raw
if ($hcSettings -notmatch '(?m)^MajorVersion\s*=\s*5\s*$' -or $hcSettings -notmatch '(?m)^MinorVersion\s*=\s*8\s*$') { throw 'Unexpected HotelArchitect engine profile.' }
$hcLegacySettings=Join-Path $hcPackage 'profiles\5.7\UE4SS-settings.ini'
if ((Get-FileHash -LiteralPath $hcLegacySettings).Hash -ne $hcManifest.ue57_settings_sha256 -or
    (Get-Content -LiteralPath $hcLegacySettings -Raw) -cne $hcSettings.Replace('MinorVersion = 8','MinorVersion = 7')) {
    throw 'HotelArchitect 5.7 settings must match the 5.8 profile except for the engine version.'
}
$hcEnabled=@([regex]::Matches($hcSettings,'(?m)^(Hook\w+)\s*=\s*1\s*$') | ForEach-Object {$_.Groups[1].Value} | Sort-Object)
if (($hcEnabled -join ',') -ne 'HookEngineTick,HookUObjectProcessEvent') { throw 'Unexpected HotelArchitect hook profile.' }
Write-Host 'HotelArchitect payload/source hashes and engine profile verified (offline only).'
