#requires -Version 7.0
[CmdletBinding()]
param([string]$GameDirectory, [string]$Configuration='Release')
$ErrorActionPreference='Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$GameDirectory) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $vdf = Get-Content -LiteralPath (Join-Path $steam 'steamapps/libraryfolders.vdf') -Raw
        foreach ($library in [regex]::Matches($vdf, '"path"\s*"([^"]+)"')) {
            $apps = Join-Path $library.Groups[1].Value.Replace('\\','\') 'steamapps'
            if (Test-Path -LiteralPath (Join-Path $apps 'appmanifest_4338180.acf')) {
                $GameDirectory = Join-Path $apps 'common/Dearbnb'
                break
            }
        }
    }
}
if (!$GameDirectory) { throw 'Install Dearbnb via Steam or supply -GameDirectory.' }
$game = [IO.Path]::GetFullPath($GameDirectory)
$assembly = Join-Path $game 'Dearbnb_Data/Managed/Gameshaft.dll'
$expected = 'dd383f362e7aab27921f1cdce1401fd277bb8bb3e1dd176471e0afc117e1e948'
if (!(Test-Path -LiteralPath (Join-Path $game 'Dearbnb.exe')) -or
    (Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ine $expected) {
    throw 'Unrecognized Dearbnb installation. Verify the Gameshaft bindings before changing the supported build.'
}

$loader = & (Join-Path $root 'tools/InspectProjectHospital/Prepare-BepInEx.ps1')
$module = Join-Path $root 'modules/dearbnb'
& dotnet build (Join-Path $module 'Dearbnb.Trainer.csproj') -c $Configuration --nologo -v minimal "-p:GameDirectory=$game"
if ($LASTEXITCODE -ne 0) { throw 'Dearbnb plugin build failed.' }

$output = Join-Path $root 'payload/dearbnb'
$licenses = Join-Path $output 'licenses'
New-Item -ItemType Directory -Force -Path $licenses | Out-Null
$cache = Join-Path $root '.tools/bepinex/5.4.23.5-x64'
Copy-Item -LiteralPath (Join-Path $cache 'LICENSE.txt') -Destination (Join-Path $licenses 'BepInEx-LICENSE.txt') -Force
$resources = Join-Path $root 'tools/InspectChineseParents/third-party-resources.json'
foreach ($resource in (Get-Content -LiteralPath $resources -Raw | ConvertFrom-Json)) {
    $destination = Join-Path $licenses $resource.file
    $cached = Join-Path $root ('payload/chinese-parents/licenses/' + $resource.file)
    if (Test-Path -LiteralPath $cached) { Copy-Item -LiteralPath $cached -Destination $destination -Force }
    elseif (!(Test-Path -LiteralPath $destination)) { Invoke-WebRequest -Uri $resource.url -OutFile $destination }
    if ((Get-FileHash -LiteralPath $destination).Hash -ine $resource.sha256) { throw "License resource mismatch $($resource.file)" }
}
Copy-Item -LiteralPath $resources,(Join-Path $module 'THIRD-PARTY-NOTICES.md') -Destination $licenses -Force

$paths = @('winhttp.dll','doorstop_config.ini','.doorstop_version')
$paths += Get-ChildItem -LiteralPath (Join-Path $loader 'BepInEx/core') -Filter '*.dll' -File | ForEach-Object { 'BepInEx/core/' + $_.Name }
$plugin = 'BepInEx/plugins/HappyCheats.Dearbnb/HappyCheats.Dearbnb.dll'
$paths += $plugin
$files = foreach ($path in $paths) {
    $source = if ($path -eq $plugin) { Join-Path $module "bin/$Configuration/netstandard2.1/HappyCheats.Dearbnb.dll" }
              else { Join-Path $loader $path }
    $destination = Join-Path $output $path
    New-Item -ItemType Directory -Force -Path (Split-Path $destination) | Out-Null
    Copy-Item -LiteralPath $source -Destination $destination -Force
    [ordered]@{ path = $path; sha256 = (Get-FileHash -LiteralPath $destination).Hash.ToLowerInvariant() }
}
[ordered]@{
    schema_version = 1; game_id = 'dearbnb'; steam_app_id = 4338180
    # A trainer package can update its artwork without changing the in-game plugin.
    version = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $output $plugin)).Version.ToString(3)
    build_id = '27476004'; game_assembly_sha256 = $expected
    loader = Get-Content -LiteralPath (Join-Path $cache 'provenance.json') -Raw | ConvertFrom-Json
    files = $files
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'package.json') -Encoding utf8
Write-Host "Built Dearbnb trainer for Steam 27476004 ($($files.Count) runtime files)."
