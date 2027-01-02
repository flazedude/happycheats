#requires -Version 7.0
[CmdletBinding()]
param([string]$Python, [string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$Python) {
    $bundled = Join-Path $env:USERPROFILE '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'
    $Python = if (Test-Path -LiteralPath $bundled) { $bundled } else { 'python' }
}
& $Python (Join-Path $root 'modules/railgrade/tests/run.py')
if ($LASTEXITCODE -ne 0) { throw 'RAILGRADE Lua test suite failed.' }

$package = Join-Path $root 'payload/railgrade'
$manifest = Get-Content -LiteralPath (Join-Path $package 'package.json') -Raw | ConvertFrom-Json
$module = Get-Content -LiteralPath (Join-Path $root 'src/HappyCheats.Core/RailgradeModule.cs') -Raw
$builds = $manifest.supported_builds
if ($manifest.schema_version -ne 2 -or $manifest.game_id -cne 'railgrade' -or $manifest.version -cne '1.0.0' -or
    $manifest.app_id -isnot [string] -or $manifest.app_id -cne '1355090' -or
    $builds -isnot [array] -or $builds.Count -ne 2 -or $builds[0].steam_build -eq $builds[1].steam_build -or
    $builds[0].executable_sha256 -eq $builds[1].executable_sha256) {
    throw 'Invalid RAILGRADE manifest identity or Steam build list.'
}
foreach ($index in 0,1) {
    $prefix = @('Supported','Previous')[$index]
    $entry = $builds[$index]
    if ($entry.steam_build -isnot [string] -or $entry.steam_build -notmatch '^[1-9][0-9]*$' -or
        $entry.executable_sha256 -notmatch '^[0-9a-f]{64}$' -or $entry.executable_sha256 -match '^0+$' -or
        $module -notmatch ('\bconst\s+string\s+' + $prefix + 'SteamBuild\s*=\s*"' + $entry.steam_build + '"\s*;') -or
        $module -notmatch ('\bconst\s+string\s+' + $prefix + 'ExecutableHash\s*=\s*"' + $entry.executable_sha256 + '"\s*;')) {
        throw "The $prefix RAILGRADE Steam build differs from the module."
    }
}

$bin = 'Railgrade/Binaries/Win64'
if ($GameDirectory) {
    $exe = Get-Item -LiteralPath (Join-Path $GameDirectory "$bin/Railgrade-Win64-Shipping.exe")
    $hash = (Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash
    $profile = $builds | Where-Object executable_sha256 -EQ $hash
    if (!$profile -or $exe.VersionInfo.FileVersionRaw -ne [version]'5.8.3.0') {
        throw 'RAILGRADE executable or engine version needs inspection.'
    }
    Write-Host "Verified installed RAILGRADE executable for Steam build $($profile.steam_build) (UE 5.8.3)."
}
$mod = "$bin/ue4ss/Mods/HappyCheatsRailgrade"
$runtime = @(
    "$bin/dwmapi.dll", "$bin/ue4ss/UE4SS.dll", "$bin/ue4ss/UE4SS-settings.ini", "$bin/ue4ss/Mods/mods.txt",
    "$mod/Scripts/main.lua", "$mod/Scripts/bindings.lua", "$mod/Scripts/protocol.lua", "$mod/bridge/README.txt"
)
if ($manifest.files.Count -ne $runtime.Count -or (Compare-Object $runtime $manifest.files.path -CaseSensitive)) {
    throw 'RAILGRADE manifest must list each of the eight approved runtime files once.'
}
$expected = $runtime + @('package.json','licenses/UE4SS-MIT.txt','licenses/provenance.json')
$actual = @(Get-ChildItem -LiteralPath $package -Recurse -Force -File | ForEach-Object {
    [IO.Path]::GetRelativePath($package, $_.FullName).Replace('\','/')
})
if (Compare-Object $expected $actual -CaseSensitive) { throw 'Unexpected or missing RAILGRADE payload files.' }
foreach ($file in $manifest.files) {
    if ((Get-FileHash -LiteralPath (Join-Path $package $file.path) -Algorithm SHA256).Hash -ne $file.sha256) {
        throw "RAILGRADE payload checksum failed for $($file.path)."
    }
}
# Pin both installed DLLs to the verified UE4SS archive independently of the generated manifest.
$pinned = @{
    "$bin/dwmapi.dll" = 'E6DFAFA038D0D913B59BA33CBC8412CF73F8EB32BF053F19757A0AFF7C453481'
    "$bin/ue4ss/UE4SS.dll" = '03C9D35F6A55666839565358EDEA09F5F11C7929440FE5C809E457D6D527C71F'
    'licenses/UE4SS-MIT.txt' = '99E1D8F8B7CB68E8B2313380AE3B0C8115E39DFBC443FCF21FD67AB74CE1D57E'
}
foreach ($path in $pinned.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $package $path)).Hash -ne $pinned[$path]) { throw "Unexpected UE4SS file $path." }
}
foreach ($script in 'main','bindings','protocol') {
    $source = Join-Path $root "modules/railgrade/Scripts/$script.lua"
    if ((Get-FileHash -LiteralPath (Join-Path $package "$mod/Scripts/$script.lua")).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
        throw "Stale RAILGRADE payload script $script.lua."
    }
}
$mods = Get-Content -LiteralPath (Join-Path $package "$bin/ue4ss/Mods/mods.txt") -Raw
if ($mods.Trim() -cne 'HappyCheatsRailgrade : 1') { throw 'Unexpected RAILGRADE mod list.' }
$settings = Get-Content -LiteralPath (Join-Path $package "$bin/ue4ss/UE4SS-settings.ini") -Raw
if ($settings -notmatch '(?m)^MajorVersion\s*=\s*5\s*$' -or $settings -notmatch '(?m)^MinorVersion\s*=\s*8\s*$') {
    throw 'Unexpected RAILGRADE engine profile.'
}
$enabled = @([regex]::Matches($settings,'(?m)^(Hook\w+)\s*=\s*1\s*$') | ForEach-Object { $_.Groups[1].Value } | Sort-Object)
if (($enabled -join ',') -cne 'HookEngineTick,HookUObjectProcessEvent') { throw 'Unexpected RAILGRADE hook profile.' }
Write-Host 'Verified the RAILGRADE payload inventory, hashes, source scripts and UE4SS profile offline.'
