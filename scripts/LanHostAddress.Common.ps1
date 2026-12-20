# The boot task uses Windows PowerShell 5.1. Keep the signed host identity in
# server.json separate from the local address Kestrel can bind right now.
function Get-HcLanListenAddress {
    param($Config, [string]$ComputerName = [Environment]::MachineName)
    $hcAddresses = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction Stop |
        Where-Object { $_.AddressState -eq 'Preferred' })
    if ($Config.Address -in $hcAddresses.IPAddress) { return $Config.Address }

    # Never move a custom server or bind an official feed on the other PC.
    $hcJack = $ComputerName -eq 'JACK-PC' -and $Config.Address -eq '192.168.2.76'
    $hcGpd = $ComputerName -in @('JackGPD','GPD-PC') -and $Config.Address -eq '192.168.2.59'
    if (!($hcJack -or $hcGpd) -or $Config.Port -ne 17845 -or
        $Config.BaseUrl -cne "http://$($Config.Address):17845/happycheats") { return }

    # Require a single usable home LAN address. VPNs, virtual switches and
    # adapters without a local default gateway must not become listeners.
    $hcPhysical = @(Get-NetAdapter -Physical -ErrorAction Stop | Where-Object Status -eq 'Up' |
        Select-Object -ExpandProperty ifIndex)
    $hcInterfaces = @(Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
        Where-Object { $_.InterfaceIndex -in $hcPhysical -and $_.NextHop -like '192.168.2.*' } |
        Select-Object -ExpandProperty InterfaceIndex)
    $hcCandidates = @($hcAddresses | Where-Object {
        $_.InterfaceIndex -in $hcInterfaces -and !$_.SkipAsSource -and $_.PrefixLength -eq 24 -and
        $_.IPAddress -like '192.168.2.*' -and $_.IPAddress -notin @('192.168.2.0','192.168.2.59','192.168.2.76','192.168.2.255')
    })
    if ($hcCandidates.Count -eq 1) { return $hcCandidates[0].IPAddress }
}

# A record from before DHCP support always refers to the configured address.
# Do not reattach or stop a process whose executable or creation time differs.
function Get-HcLanServerProcess {
    param([string]$RecordPath, [string]$ServerPath, [string]$ConfiguredAddress, [string]$ListenAddress, [switch]$Rebind)
    if (!(Test-Path -LiteralPath $RecordPath -PathType Leaf)) { return }
    $hcSaved = Get-Content -LiteralPath $RecordPath -Raw | ConvertFrom-Json
    $hcProcess = Get-Process -Id $hcSaved.Id -ErrorAction SilentlyContinue
    if (!$hcProcess -or $hcProcess.Path -ine $ServerPath -or $hcProcess.StartTime.ToUniversalTime().Ticks -ne $hcSaved.StartTicks) { return }
    $hcBound = if ($hcSaved.ListenAddress) { $hcSaved.ListenAddress } else { $ConfiguredAddress }
    if ($hcBound -eq $ListenAddress) { return $hcProcess }
    if ($Rebind) {
        $hcProcess.Kill()
        if (!$hcProcess.WaitForExit(10000)) { throw 'The prior LAN listener did not stop.' }
    }
    $hcProcess.Dispose()
}
