# Foreground task entry point. Compatible with the Windows-bundled PowerShell 5.1.
# Builds, signing and firewall changes deliberately stay in the interactive setup scripts.
[CmdletBinding()]
param([string]$HostRoot)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'LanMirrorSupervisor.Common.ps1')
. (Join-Path $PSScriptRoot 'LanHostAddress.Common.ps1')
$hcRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ($HostRoot) { $hcRoot = [IO.Path]::GetFullPath($HostRoot) }
$hcStateRoot = Join-Path $hcRoot 'artifacts\lan-updates'
$hcServerDirectory = Join-Path $hcRoot 'artifacts\lan-update-server'
$hcServerExe = Join-Path $hcServerDirectory 'HappyCheats.UpdateServer.exe'
$hcPidPath = Join-Path $hcStateRoot 'process.json'
$hcLock = $null
$hcMirror = $null
$hcNextMirror = [DateTime]::MinValue
try {
    $hcConfig = Get-Content -LiteralPath (Join-Path $hcStateRoot 'server.json') -Raw | ConvertFrom-Json
    if (!(Test-Path -LiteralPath $hcServerExe -PathType Leaf)) { throw 'The published LAN server is missing. Run Start-LanUpdateServer.ps1 before installing startup.' }
    $hcLock = [IO.File]::Open((Join-Path $hcStateRoot 'server-instance.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::Write, [IO.FileShare]::None)
    :supervisor while ($true) {
        try {
            # Wi-Fi and DHCP can become available after the boot trigger fires.
            $hcDeadline = [DateTime]::UtcNow.AddMinutes(3)
            while (!($hcListen = Get-HcLanListenAddress $hcConfig)) {
                if ([DateTime]::UtcNow -ge $hcDeadline) { throw "No unambiguous local LAN address is available for $($hcConfig.Address)." }
                Start-Sleep -Seconds 2
            }
            $hcServer = Get-HcLanServerProcess $hcPidPath $hcServerExe $hcConfig.Address $hcListen -Rebind
            if (!$hcServer) {
                $hcArguments = @('--address', $hcListen, '--port', ([int]$hcConfig.Port).ToString(), '--release-root', ('"' + $hcConfig.PublicDirectory + '"'))
                $hcServer = Start-Process -FilePath $hcServerExe -ArgumentList $hcArguments -WorkingDirectory $hcServerDirectory -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $hcStateRoot 'server.log') -RedirectStandardError (Join-Path $hcStateRoot 'server-error.log')
                @{ Id = $hcServer.Id; StartTicks = $hcServer.StartTime.ToUniversalTime().Ticks; ListenAddress = $hcListen } | ConvertTo-Json | Set-Content -LiteralPath $hcPidPath
            }
            $hcCheckAddress = [DateTime]::UtcNow.AddSeconds(15)
            while (!$hcServer.WaitForExit(1000)) {
                if ([DateTime]::UtcNow -ge $hcCheckAddress) {
                    $hcCheckAddress = [DateTime]::UtcNow.AddSeconds(15)
                    if ((Get-HcLanListenAddress $hcConfig) -ne $hcListen) {
                        # Only restart our own HTTP child. Leave the signed feed,
                        # publisher and any in-progress mirror download intact.
                        $hcServer.Kill()
                        if (!$hcServer.WaitForExit(10000)) { throw 'The prior LAN listener did not stop.' }
                        $hcServer.Dispose()
                        continue supervisor
                    }
                }
                if ($hcMirror -and $hcMirror.HasExited) {
                    $hcMirror.WaitForExit()
                    $hcExitCode = $hcMirror.ExitCode
                    if ($null -eq $hcExitCode) { $hcExitCode = 'unavailable (reattached process; inspect mirror logs)' }
                    ('{0:u} Mirror finished with exit code {1}.' -f [DateTime]::UtcNow,$hcExitCode) | Add-Content -LiteralPath (Join-Path $hcStateRoot 'mirror-supervisor.log')
                    Stop-HcLanMirrorProcess -Config $hcConfig -StateRoot $hcStateRoot
                    $hcMirror.Dispose(); $hcMirror = $null
                    $hcNextMirror = [DateTime]::UtcNow.AddSeconds((Get-HcLanMirrorIntervalSeconds $hcConfig))
                }
                if ($hcMirror -and [DateTime]::UtcNow -gt $hcMirror.StartTime.ToUniversalTime().AddMinutes(30)) {
                    Stop-HcLanMirrorProcess -Config $hcConfig -StateRoot $hcStateRoot
                    $hcMirror.Dispose(); $hcMirror = $null
                    ('{0:u} Mirror exceeded 30 minutes; the existing server remains available.' -f [DateTime]::UtcNow) | Add-Content -LiteralPath (Join-Path $hcStateRoot 'mirror-supervisor.log')
                    $hcNextMirror = [DateTime]::UtcNow.AddSeconds((Get-HcLanMirrorIntervalSeconds $hcConfig))
                }
                if ($hcConfig.MirrorEnabled -and !$hcMirror -and [DateTime]::UtcNow -ge $hcNextMirror) {
                    try {
                        $hcMirror = Start-HcLanMirrorProcess -Config $hcConfig -StateRoot $hcStateRoot -SyncScriptPath (Join-Path $PSScriptRoot 'Sync-LanUpdate.ps1')
                    } catch {
                        ('{0:u} Mirror could not start: {1}' -f [DateTime]::UtcNow,$_.Exception.Message) | Add-Content -LiteralPath (Join-Path $hcStateRoot 'mirror-supervisor.log')
                        $hcNextMirror = [DateTime]::UtcNow.AddSeconds((Get-HcLanMirrorIntervalSeconds $hcConfig))
                    }
                }
            }
            throw 'The LAN server process exited.'
        } catch {
            try { ('{0:u} {1} Retrying in 15 seconds.' -f [DateTime]::UtcNow, $_.Exception.Message) | Add-Content -LiteralPath (Join-Path $hcStateRoot 'startup-error.log') } catch { }
        }
        # Supervise directly: Task Scheduler does not consistently retry tasks started on demand.
        Start-Sleep -Seconds 15
    }
} catch {
    try { ('{0:u} {1}' -f [DateTime]::UtcNow, $_.Exception.Message) | Add-Content -LiteralPath (Join-Path $hcStateRoot 'startup-error.log') } catch { }
    exit 1
} finally {
    if ($hcMirror) { try { Stop-HcLanMirrorProcess -Config $hcConfig -StateRoot $hcStateRoot } catch { }; $hcMirror.Dispose() }
    if ($hcLock) { $hcLock.Dispose() }
}
