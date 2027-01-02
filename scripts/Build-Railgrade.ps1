#requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$module = Get-Content -LiteralPath (Join-Path $root 'src/HappyCheats.Core/RailgradeModule.cs') -Raw
$builds = foreach ($prefix in 'Supported','Previous') {
    $hash = [regex]::Match($module, '\bconst\s+string\s+' + $prefix + 'ExecutableHash\s*=\s*"([a-fA-F0-9]{64})"\s*;').Groups[1].Value
    $build = [regex]::Match($module, '\bconst\s+string\s+' + $prefix + 'SteamBuild\s*=\s*"([1-9][0-9]*)"\s*;').Groups[1].Value
    if (!$build -or !$hash -or $hash -match '^0+$') { throw "Missing $prefix RAILGRADE Steam build or executable SHA-256 in RailgradeModule.cs." }
    [ordered]@{ steam_build = $build; executable_sha256 = $hash }
}

$archive = Join-Path $root 'artifacts/astroneer/UE4SS_v3.0.1-1133-gb4cefa18.zip'
$archiveHash = '89B7EED47C37D6FF6EAA144A41311A75098279A3454777F4EDD2446CEA1EA7A8'
$url = 'https://github.com/UE4SS-RE/RE-UE4SS/releases/download/experimental-latest/UE4SS_v3.0.1-1133-gb4cefa18.zip'
if (!(Test-Path -LiteralPath $archive)) {
    New-Item -ItemType Directory -Force -Path (Split-Path $archive) | Out-Null
    Invoke-WebRequest -Uri $url -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $archiveHash) { throw 'RAILGRADE UE4SS dependency checksum mismatch.' }
$extract = Join-Path $root 'artifacts/railgrade/ue4ss'
Expand-Archive -LiteralPath $archive -DestinationPath $extract -Force

$package = Join-Path $root 'payload/railgrade'
$binary = Join-Path $package 'Railgrade/Binaries/Win64'
$mod = Join-Path $binary 'ue4ss/Mods/HappyCheatsRailgrade'
$licenses = Join-Path $package 'licenses'
New-Item -ItemType Directory -Force -Path (Join-Path $mod 'Scripts'),(Join-Path $mod 'bridge'),$licenses | Out-Null
Copy-Item -LiteralPath (Join-Path $extract 'dwmapi.dll') -Destination $binary -Force
Copy-Item -LiteralPath (Join-Path $extract 'ue4ss/UE4SS.dll') -Destination (Join-Path $binary 'ue4ss') -Force
$settings = Get-Content -LiteralPath (Join-Path $extract 'ue4ss/UE4SS-settings.ini') -Raw
$settings = $settings -replace '(?m)^MajorVersion\s*=.*$', 'MajorVersion = 5' -replace '(?m)^MinorVersion\s*=.*$', 'MinorVersion = 8'
$settings = $settings -replace '(?m)^(Hook\w+)\s*=.*$', '$1 = 0'
$settings = $settings -replace '(?m)^(HookEngineTick|HookUObjectProcessEvent) = 0', '$1 = 1'
[IO.File]::WriteAllText((Join-Path $binary 'ue4ss/UE4SS-settings.ini'), $settings)
[IO.File]::WriteAllText((Join-Path $binary 'ue4ss/Mods/mods.txt'), "HappyCheatsRailgrade : 1`n")
foreach ($script in 'main','bindings','protocol') {
    Copy-Item -LiteralPath (Join-Path $root "modules/railgrade/Scripts/$script.lua") -Destination (Join-Path $mod 'Scripts') -Force
}
[IO.File]::WriteAllText((Join-Path $mod 'bridge/README.txt'), "HappyCheats RAILGRADE session status and single-use commands.`n")
Copy-Item -LiteralPath (Join-Path $extract 'ue4ss/LICENSE') -Destination (Join-Path $licenses 'UE4SS-MIT.txt') -Force
[ordered]@{
    dependency = 'UE4SS'; version = '3.0.1-1133-gb4cefa18'; license = 'MIT'
    archive_url = $url; archive_sha256 = $archiveHash; api_reference = 'https://docs.ue4ss.com/'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $licenses 'provenance.json') -Encoding utf8NoBOM

# Only the game runtime goes into the installer's manifest.
$runtime = @(
    'dwmapi.dll', 'ue4ss/UE4SS.dll', 'ue4ss/UE4SS-settings.ini', 'ue4ss/Mods/mods.txt',
    'ue4ss/Mods/HappyCheatsRailgrade/Scripts/main.lua', 'ue4ss/Mods/HappyCheatsRailgrade/Scripts/bindings.lua',
    'ue4ss/Mods/HappyCheatsRailgrade/Scripts/protocol.lua', 'ue4ss/Mods/HappyCheatsRailgrade/bridge/README.txt'
)
$files = foreach ($relative in $runtime) {
    $file = Join-Path $binary $relative
    [ordered]@{ path = "Railgrade/Binaries/Win64/$relative"; sha256 = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash }
}
[ordered]@{
    schema_version = 2; game_id = 'railgrade'; version = '1.0.0'; app_id = '1355090'
    supported_builds = $builds; files = $files
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $package 'package.json') -Encoding utf8NoBOM
Write-Host "Built RAILGRADE trainer for Steam builds $($builds.steam_build -join ', ') ($($files.Count) runtime files)."
