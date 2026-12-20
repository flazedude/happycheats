[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'LanHostAddress.Common.ps1')
foreach ($hcScript in @('Run-LanUpdateServer','Start-LanUpdateServer','Deploy-GPD-Components','Deploy-GPD-Cheats','Enable-GPD-Mirror','Collect-GPD-Cheats')) {
    $hcErrors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot "$hcScript.ps1"), [ref]$null, [ref]$hcErrors)
    if ($hcErrors) { throw "$hcScript parse failed: $hcErrors" }
}

# No live network, server, firewall, task, or host configuration changes.
function Get-NetIPAddress { [CmdletBinding()] param([string]$AddressFamily) $script:hcAddresses }
function Get-NetAdapter { [CmdletBinding()] param([switch]$Physical) if (!$Physical) { throw 'Expected physical adapters only.' }; $script:hcAdapters }
function Get-NetRoute { [CmdletBinding()] param([string]$DestinationPrefix) if ($DestinationPrefix -ne '0.0.0.0/0') { throw 'Expected default routes only.' }; $script:hcRoutes }
function New-HcAddressFixture([string]$Address, [int]$Index = 1) {
    [pscustomobject]@{IPAddress=$Address; InterfaceIndex=$Index; AddressState='Preferred'; PrefixLength=24; SkipAsSource=$false}
}
function Assert-HcAddress([bool]$Pass, [string]$Name) { if (!$Pass) { throw "LAN host address check failed: $Name" } }
$hcJackConfig = [pscustomobject]@{ Address='192.168.2.76'; Port=17845; BaseUrl='http://192.168.2.76:17845/happycheats' }
$hcGpdConfig = [pscustomobject]@{ Address='192.168.2.59'; Port=17845; BaseUrl='http://192.168.2.59:17845/happycheats' }
$hcAdapters = @([pscustomobject]@{ifIndex=1; Status='Up'}, [pscustomobject]@{ifIndex=2; Status='Disconnected'})
$hcRoutes = @(1,2,3 | ForEach-Object { [pscustomobject]@{InterfaceIndex=$_; NextHop='192.168.2.1'} })
$hcAddresses = @((New-HcAddressFixture '192.168.2.85'), (New-HcAddressFixture '192.168.2.87' 2), (New-HcAddressFixture '192.168.2.90' 3))
Assert-HcAddress ((Get-HcLanListenAddress $hcJackConfig 'JACK-PC') -eq '192.168.2.85') 'choose the sole active physical LAN address'
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcJackConfig 'JackGPD')) 'wrong host'
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcGpdConfig 'other')) 'unknown machine'
$hcAddresses += New-HcAddressFixture '192.168.2.88'
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcJackConfig 'JACK-PC')) 'ambiguous LAN'
$hcAddresses += New-HcAddressFixture $hcJackConfig.Address
Assert-HcAddress ((Get-HcLanListenAddress $hcJackConfig 'JACK-PC') -eq '192.168.2.76') 'original address restored'
$hcAddresses = @(New-HcAddressFixture '192.168.2.88')
foreach ($hcName in @('JackGPD','GPD-PC')) {
    Assert-HcAddress ((Get-HcLanListenAddress $hcGpdConfig $hcName) -eq '192.168.2.88') 'GPD DHCP lease'
}
$hcGpdConfig.BaseUrl = 'http://192.168.2.59:17845/custom'
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcGpdConfig 'GPD-PC')) 'custom server stays put'
$hcAddresses = @(New-HcAddressFixture '192.168.2.59')
Assert-HcAddress ((Get-HcLanListenAddress $hcGpdConfig 'GPD-PC') -eq '192.168.2.59') 'custom fixed binding'
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcJackConfig 'JACK-PC')) 'do not use the peer reserved address'
$hcAddresses = @(New-HcAddressFixture '10.8.0.1')
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcJackConfig 'JACK-PC')) 'other network'
$hcAddresses = @(New-HcAddressFixture '192.168.2.86')
$hcAddresses[0].AddressState = 'Tentative'
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcJackConfig 'JACK-PC')) 'DHCP still pending'
$hcAddresses[0].AddressState = 'Preferred'
Assert-HcAddress ((Get-HcLanListenAddress $hcJackConfig 'JACK-PC') -eq '192.168.2.86') 'new lease picked up'
$hcRoutes = @()
Assert-HcAddress ($null -eq (Get-HcLanListenAddress $hcJackConfig 'JACK-PC')) 'no gateway'
Assert-HcAddress ($hcJackConfig.Address -eq '192.168.2.76' -and $hcJackConfig.BaseUrl -eq 'http://192.168.2.76:17845/happycheats') 'signed identity preserved'

# Only a matching process record may authorize a rebind.
& {
    $hcMock = [pscustomobject]@{Path='server.exe'; StartTime=[DateTime]::UtcNow; Stopped=$false}
    $hcMock | Add-Member ScriptMethod Kill { $this.Stopped=$true }
    $hcMock | Add-Member ScriptMethod WaitForExit { $this.Stopped }
    $hcMock | Add-Member ScriptMethod Dispose {}
    $hcRecord = @{Id=42; StartTicks=$hcMock.StartTime.Ticks}
    function Test-Path { param($LiteralPath,$PathType) $true }
    function Get-Content { param($LiteralPath,[switch]$Raw) $hcRecord | ConvertTo-Json }
    function Get-Process { [CmdletBinding()] param($Id) if ($Id -eq 42) { $hcMock } }
    $hcArgs = @('process.json','server.exe','192.168.2.76')
    Assert-HcAddress ((Get-HcLanServerProcess @hcArgs '192.168.2.76') -eq $hcMock) 'legacy record reuse'
    $hcRecord.ListenAddress = '192.168.2.85'
    Assert-HcAddress ((Get-HcLanServerProcess @hcArgs '192.168.2.85' -Rebind) -eq $hcMock) 'dynamic record reuse'
    $hcRecord.StartTicks = 0
    Assert-HcAddress ($null -eq (Get-HcLanServerProcess @hcArgs '192.168.2.86' -Rebind) -and !$hcMock.Stopped) 'stale record preserved'
    $hcRecord.StartTicks = $hcMock.StartTime.Ticks
    Assert-HcAddress ($null -eq (Get-HcLanServerProcess @hcArgs '192.168.2.86') -and !$hcMock.Stopped) 'read-only check'
    Assert-HcAddress ($null -eq (Get-HcLanServerProcess @hcArgs '192.168.2.86' -Rebind) -and $hcMock.Stopped) 'restart only owned listener'
}
Write-Host 'PASS LAN address selection, DHCP changes, stable identities, legacy process records and owned listener restart.'
