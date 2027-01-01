[CmdletBinding(DefaultParameterSetName='Installed')]
param(
    [Parameter(ParameterSetName='Installed',Position=0)]
    [string]$GameDirectory="G:\Games\SteamLib\steamapps\common\Livin' the Cream Ice Cream Simulator",
    [Parameter(ParameterSetName='Archived',Mandatory)]
    [switch]$VerifiedProfileOnly
)
$ErrorActionPreference='Stop'
$lcRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$lcNative=Join-Path $lcRoot 'modules/livin-cream/native'
# Reuse the repository's pinned, locally reviewed MinHook and JSON source, including licenses.
$lcVendor=Join-Path $lcRoot 'modules/crimson-desert/native/vendor'
$lcBuild=Join-Path $lcRoot 'artifacts/livin-cream-build'
$lcOutput=Join-Path $lcRoot 'payload/livin-cream/HappyCheatsLivinCream'
if($VerifiedProfileOnly){
    # Evidence, inspector and both native profiles are from 54d3945. Pin the full
    # adapter and hook registration too, including the reviewed polling changes.
    # A different game interface requires inspection against the installed game.
    $lcReviewed = [ordered]@{
        'tools/InspectLivinCream/verified-build.json' = '0A466F4F76AF5AE17AE85AD3EF5B3681B6B2C5F31BE9C53C6AD1EE796A1D507A'
        'tools/InspectLivinCream/Program.cs' = 'C4C727538A9906AB30A1F1AE12454692DB93FFDCAA11624BAB2B82DBC527EDA7'
        'modules/livin-cream/native/bindings.h' = '75D0DA0E30ACAADBF5E07C3AD66B99C1D73348ADDA0AF286E545B7B0CBA6A9D8'
        'modules/livin-cream/native/game_api.h' = '777717E20443CB957D74EFCB0CA15A2FB434616D6F0492F126388353B1004E09'
        'modules/livin-cream/native/trainer.cpp' = 'AE09A44D247EFAA3C6877773D86CA541403AB043BF6C4936B2E6DCE59AF535FF'
        'modules/livin-cream/native/runtime.h' = 'C9D38201508DE64C8641EE293E1447FCDC1E1D7B21646419B15FBA3C6EF746F5'
        'src/HappyCheats.Core/LivinCreamModule.cs' = '6FC8E370A5CD8D4853843FB926CBECC34B26EA64EAE1AC97983AC3BD1B90B7FD'
    }
    $lcUtf8 = [Text.UTF8Encoding]::new($false,$true)
    foreach($lcRelative in $lcReviewed.Keys){
        $lcPath = Join-Path $lcRoot $lcRelative
        if(!(Test-Path -LiteralPath $lcPath -PathType Leaf)){throw "Missing reviewed Livin Cream input: $lcRelative"}
        # Only Git line endings and the two independent trainer version literals may vary.
        $lcText = $lcUtf8.GetString([IO.File]::ReadAllBytes($lcPath)).Replace("`r`n","`n")
        if($lcRelative -in 'modules/livin-cream/native/runtime.h','src/HappyCheats.Core/LivinCreamModule.cs'){
            $lcText = $lcText -creplace '\b(TrainerVersion = |Version=)"[0-9]+\.[0-9]+\.[0-9]+";', '$1"package";'
        }
        $lcDigest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($lcUtf8.GetBytes($lcText)))
        if($lcDigest -cne $lcReviewed[$lcRelative]){
            throw "Changed reviewed Livin Cream input: $lcRelative. Reinspect the installed game before building with changed bindings."
        }
    }
    Write-Host 'Verified archived Livin Cream evidence for 27453098 and pinned native profiles for 27453098 and 26664226. Game binaries were not rechecked.'
}else{
    & dotnet run --project (Join-Path $lcRoot 'tools/InspectLivinCream') -c Release -- $GameDirectory
    if($LASTEXITCODE -ne 0){throw 'Livin Cream native binding verification failed.'}
}
New-Item -ItemType Directory -Force -Path $lcBuild,$lcOutput | Out-Null
$lcObjects=@()
foreach($lcSource in @('buffer.c','hook.c','trampoline.c','hde/hde64.c')) {
    $lcObject=Join-Path $lcBuild (([IO.Path]::GetFileNameWithoutExtension($lcSource))+'.o')
    & gcc -c -O2 -DNDEBUG -D_WIN64 -I (Join-Path $lcVendor 'minhook/include') (Join-Path $lcVendor ('minhook/src/'+$lcSource)) -o $lcObject
    if($LASTEXITCODE -ne 0){throw "Livin Cream hook compilation failed: $lcSource"}
    $lcObjects+=$lcObject
}
$lcDll=Join-Path $lcBuild 'HappyCheats.LivinCream.dll'
& g++ -std=c++20 -O2 -Wall -Wextra -DNDEBUG -DUNICODE -D_UNICODE -D_WIN64 -shared -static -static-libgcc -static-libstdc++ -I $lcVendor -I (Join-Path $lcVendor 'minhook/include') (Join-Path $lcNative 'trainer.cpp') @lcObjects -o $lcDll -lbcrypt '-Wl,--no-insert-timestamp'
if($LASTEXITCODE -ne 0){throw 'Livin Cream trainer compilation failed.'}
$lcHost=Join-Path $lcBuild 'unsupported-host.exe'
& g++ -std=c++20 -O2 -municode -static -static-libgcc -static-libstdc++ -I $lcVendor (Join-Path $lcNative 'host.cpp') -o $lcHost
if($LASTEXITCODE -ne 0){throw 'Livin Cream DLL smoke host compilation failed.'}
& $lcHost $lcDll
if($LASTEXITCODE -ne 0){throw 'Livin Cream packaged DLL startup smoke check failed.'}
Copy-Item -LiteralPath $lcDll -Destination $lcOutput -Force
@(
    'HappyCheats Livin Cream trainer 1.0.6. Original bindings; game code/assets are not redistributed.',
    'MinHook v1.3.4 with repository reviewed x64 allocation fixes: https://github.com/TsudaKageyu/minhook/tree/v1.3.4',
    (Get-Content (Join-Path $lcVendor 'minhook/LICENSE.txt') -Raw),
    'JSON for Modern C++ v3.12.0: https://github.com/nlohmann/json/tree/v3.12.0',
    (Get-Content (Join-Path $lcVendor 'nlohmann/LICENSE.MIT') -Raw)
) -join "`r`n" | Set-Content (Join-Path $lcOutput 'ThirdPartyNotices.txt') -Encoding utf8NoBOM
$lcPayload=Split-Path $lcOutput -Parent
$lcFiles=@('HappyCheatsLivinCream/HappyCheats.LivinCream.dll','HappyCheatsLivinCream/ThirdPartyNotices.txt') | ForEach-Object {
    @{path=$_;sha256=(Get-FileHash -LiteralPath (Join-Path $lcPayload $_) -Algorithm SHA256).Hash}
}
@{schemaVersion=1;game='livin-cream';version='1.0.6';steamBuild='27453098';files=@($lcFiles);sources=@(@('trainer.cpp','game_api.h','runtime.h','bindings.h') | ForEach-Object {@{path=$_;sha256=(Get-FileHash -LiteralPath (Join-Path $lcNative $_)).Hash}})} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $lcPayload 'package.json') -Encoding utf8NoBOM
Write-Host "Built Livin Cream payload: $lcOutput"

& (Join-Path $PSScriptRoot 'Test-LivinCream.ps1')
