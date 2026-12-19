# No SDK, publisher credentials, or private key required.
[CmdletBinding(DefaultParameterSetName='Lan')]
param(
    [Parameter(ParameterSetName='Lan')][string]$ConfigPath,
    [Parameter(ParameterSetName='Sharktech', Mandatory)][string]$SharktechRoot,
    [Parameter(ParameterSetName='Sharktech', Mandatory)][string]$PublicKeyPath,
    [switch]$LockHeld
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'CheatUpdates.Common.ps1')
$hcTarget=Resolve-HcMirrorTarget $PSScriptRoot $ConfigPath $SharktechRoot $PublicKeyPath
$hcState=$hcTarget.StateRoot
$hcConfig=$hcTarget.Config
$hcDiscovery=$null
$hcLock=$null; $hcHttp=[Net.Http.HttpClient]::new(); $hcHttp.Timeout=[TimeSpan]::FromSeconds(60)
try {
    Assert-HcMirrorSafePath $hcState
    New-Item -ItemType Directory -Force -Path $hcState | Out-Null
    if (!$LockHeld) { Assert-HcMirrorSafePath (Join-Path $hcState 'publish.lock'); $hcLock=[IO.File]::Open((Join-Path $hcState 'publish.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::Write,[IO.FileShare]::None) }
    $hcCache=Join-Path $hcState 'cheat-cache'; Assert-HcMirrorSafePath $hcCache
    New-Item -ItemType Directory -Force -Path $hcCache | Out-Null
    $hcDiscovery=Join-Path $hcCache ('cheats-'+[Guid]::NewGuid().ToString('N')+'.json')
    Receive-HcCheatFile $hcHttp 'https://raw.githubusercontent.com/flazedude/happycheats/cheat-feed/cheats.json' $hcDiscovery 524288
    Install-HcCheatMirror $hcDiscovery $hcConfig $hcCache
} finally {
    $hcHttp.Dispose(); if ($hcLock) { $hcLock.Dispose() }
    if ($hcDiscovery -and (Test-Path -LiteralPath $hcDiscovery)) { Remove-Item -LiteralPath $hcDiscovery -Force }
}
