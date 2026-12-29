#requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
& dotnet run --project (Join-Path $root 'modules/dearbnb/tests') -c Release --no-launch-profile
if ($LASTEXITCODE -ne 0) { throw 'Dearbnb offline fixtures failed.' }
$payload = Join-Path $root 'payload/dearbnb'
$version = ([xml](Get-Content (Join-Path $root 'modules/dearbnb/Dearbnb.Trainer.csproj') -Raw)).Project.PropertyGroup.Version
$manifest = Get-Content (Join-Path $payload 'package.json') -Raw | ConvertFrom-Json
$plugin = 'BepInEx/plugins/HappyCheats.Dearbnb/HappyCheats.Dearbnb.dll'
if ($manifest.game_id -cne 'dearbnb' -or $manifest.steam_app_id -ne 4338180 -or $manifest.build_id -cne '27476004' -or
    $manifest.game_assembly_sha256 -ine 'dd383f362e7aab27921f1cdce1401fd277bb8bb3e1dd176471e0afc117e1e948' -or
    $manifest.version -cne $version -or $manifest.loader.architecture -cne 'win-x64' -or
    $manifest.files.Count -ne 16 -or $plugin -cnotin $manifest.files.path) { throw 'Dearbnb manifest mismatch.' }
foreach ($file in $manifest.files) {
    if ((Get-FileHash -LiteralPath (Join-Path $payload $file.path)).Hash -ine $file.sha256) { throw "Dearbnb checksum failed $($file.path)" }
}
$assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $payload $plugin))
if ($assembly.Name -cne 'HappyCheats.Dearbnb' -or $assembly.Version.ToString(3) -cne $version) { throw 'Unexpected Dearbnb plugin version.' }
$expected = @('package.json','licenses/THIRD-PARTY-NOTICES.md','licenses/BepInEx-LICENSE.txt','licenses/third-party-resources.json') + $manifest.files.path
foreach ($resource in (Get-Content (Join-Path $root 'tools/InspectChineseParents/third-party-resources.json') -Raw | ConvertFrom-Json)) {
    $path = 'licenses/' + $resource.file
    if ((Get-FileHash -LiteralPath (Join-Path $payload $path)).Hash -ine $resource.sha256) { throw "Dearbnb notice mismatch $path" }
    $expected += $path
}
$actual = Get-ChildItem -LiteralPath $payload -Recurse -File -Force | ForEach-Object { [IO.Path]::GetRelativePath($payload,$_.FullName).Replace('\','/') }
if (Compare-Object $expected $actual -CaseSensitive) { throw 'Unexpected or missing Dearbnb payload files.' }
Write-Host 'Dearbnb plugin and payload verified. Gameplay untested.'
