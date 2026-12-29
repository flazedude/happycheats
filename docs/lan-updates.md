# LAN updates and verified GitHub mirrors

## JACK-NAS download priority

From **0.3.78**, JACK-NAS is the primary download server for both client and trainer updates. HappyCheats checks all four sources in parallel and selects the newest verified client release or trainer catalog. It skips sources missing the selected package and tries matching downloads in this order.

| Priority | Host | Signed client feed |
| --- | --- | --- |
| 1 | JACK-NAS | `http://192.168.2.51:17845/happycheats/latest.json` |
| 2 | JACK-PC | `http://192.168.2.76:17845/happycheats/latest.json` |
| 3 | GPD-PC | `http://192.168.2.59:17845/happycheats/latest.json` |
| 4 | GitHub | `https://github.com/flazedude/happycheats/releases/latest/download/latest.json` |

**No client setup is needed.** The saved list stays at three feeds (JACK-PC, GPD-PC and GitHub). HappyCheats adds the NAS at runtime only for the official stable configuration with the matching bundled signing identity. Custom settings stay unchanged. Version 0.3.77 preferred the two PCs ahead of the NAS. Earlier clients can upgrade through **Updates → Restart & install** or the [standalone EXE](https://github.com/flazedude/happycheats/releases/latest/download/HappyCheats.exe).

JACK-NAS serves a read-only copy of GitHub's signed `latest.json`. The signed version-specific GitHub URL stays intact. After verification, the client can fetch the same `HappyCheats-<version>-win-x64.zip` from the NAS. The [trainer catalog](individual-cheat-updates.md#trust-and-feed-selection) is available at `http://192.168.2.51:17845/happycheats/cheats.json`. If the connection fails, the client can try the next source for that exact package. An invalid signature, conflicting release, wrong size or failed SHA-256 check stops the update.

See [NAS deployment](../deploy/nas/README.md) to configure the mirror. Keep publishing credentials, private keys and both PCs' host settings off the NAS.

## Automatic LAN discovery in 0.3.75

On the home network, HappyCheats looks up `JACK-PC.local` and `JackGPD.local` (also `GPD-PC.local`) for client and trainer requests. Version 0.3.77 also looks up `JACK-NAS.local`. The lookup runs again before downloading a package. Only one usable IPv4 result in `192.168.2.0/24` can replace a mirror's connection address. The client ignores addresses reserved for the other mirrors. It connects directly to port 17845 without a proxy or HTTP redirects for these mirrors. When lookup fails or the connection is refused, the original IP remains a fallback within the existing LAN timeout. GitHub still uses normal Internet settings.

Discovery changes only the connection address. Keep the signed feeds and saved configuration unchanged when a DHCP lease changes.

## Windows publishing PCs

**Serving updates** requires the updated supervisor scripts. On a host whose existing task runs from the updated checkout, restart it once using `Stop-LanUpdateServer.ps1` and `Start-LanUpdateServer.ps1` after any active publish or sync finishes. For a separately deployed GPD task, run the updated [Deploy-GPD-Cheats.cmd](../scripts/Deploy-GPD-Cheats.cmd) with its matching PowerShell script on GPD as described in [GPD deployment](individual-cheat-updates.md#deploy-the-updated-gpd-host). Keep the deployment directory used by the task.

If the configured address is missing, the supervisor on either known PC can bind one active physical adapter on the home subnet with a local default gateway. It checks again about every 15 seconds and restarts its own HTTP listener after a lease change. The active address appears as `ListenAddress` in `artifacts/lan-updates/process.json`. Check `http://<active-address>:17845/health` from another PC. Name resolution, Wi-Fi client isolation or firewall rules limited to an old address can prevent peer access. No firewall rule is widened during discovery. DHCP reservations remain useful for older clients.

The [Sharktech VPS mirror](sharktech.md) can refresh a separate HTTPS download directory from the same signed GitHub releases. It leaves both LAN configurations and the existing client feed list unchanged.

From **0.3.65**, compatible game-only fixes and new games use [independent cheat updates](individual-cheat-updates.md), preserving the client EXE/version. The full-client release instructions below apply to shared client changes. The user's 1 November 2026 preference supersedes the earlier full-bundle-per-cheat requirement. The existing mirror refresh also checks the separate signed cheat catalog; each host needs the updated server/helper to serve it.

Official clients from **0.3.54** through **0.3.76** use the two PC feeds and GitHub. A reachable stale LAN feed cannot hide a newer GitHub release. GitHub remains available when either PC is off. See [client verification and publishing](github-updates.md).

Both hosts share the established signing identity and GitHub repository, but keep their address, public directory, process record and startup task local. Earlier GPD records use the Windows name `JACKGPD`; do not rename the computer or copy JACK-PC's `server.json` to it. Preserve existing keys, task configuration, immutable archives and recovery backups. Source synchronization, HTTP serving, mirror refresh and client installation are separate operations.

The host needs .NET 8 SDK or later for building/publishing. Run interactive scripts in PowerShell 7 (`pwsh`); published clients and HTTP servers include their runtimes. The mirror helper needs PowerShell 7 and the public verification key, but no SDK, GitHub authentication or private key.

## Start the host

```powershell
.\scripts\Start-LanUpdateServer.ps1 -Address 192.168.2.59 -OpenFirewall
```

The example is for GPD-PC. On JACK-PC, retain `192.168.2.76`; do not replace it with `.59`. Omitting `-Address` detects a single physical connection with a gateway. Initial setup saves the local address/port (default **17845**), reuses the verified signing-key paths from that PC's publisher configuration, builds the server and starts it in the background. It does not generate a new signing identity. Both PCs already have publisher key setup; use it. Later invocations preserve the saved address and key.

Run host setup locally, then install or repair boot startup as described below. Firewall changes remain an explicit setup action: `-OpenFirewall` is limited to the host's address/port and local subnet. A successful local health request does not verify another PC's access or the boot task.

`-OpenFirewall` creates a rule when run as administrator, restricted to this executable, local address/port and clients in `LocalSubnet`. It applies to all Windows network profiles because home Wi-Fi is sometimes classified Public. Existing rules are not removed or widened.

Retain each reserved router address. The Windows scheduled task **HappyCheats LAN Update Server** starts the server at boot before sign-in, after a 30-second delay, then waits for the configured network address. Its supervisor retries an exited server after 15 seconds, without a retry limit. The task has no runtime limit and runs on battery power too. A LAN host is reachable while that PC is on; GitHub downloads do not depend on it.

To install or repair startup and enable peer mirror refresh, run this once from administrator **PowerShell 7** on that host:

```powershell
.\scripts\Install-LanUpdateStartup.ps1 -EnableMirror
```

For the shared-folder handoff to GPD-PC, copy `scripts/Enable-GPD-Mirror.cmd` and `scripts/Enable-GPD-Mirror.ps1` into the same folder and double-click the CMD on GPD-PC. The launcher finds its existing local checkout, verifies the saved `.59` host, and fast-forwards a clean checkout to GitHub `main`. It stops on unfinished or divergent work. It stages itself locally before requesting administrator access, so the elevated process does not depend on a mapped shared drive. The existing installer briefly restarts the LAN server and enables refresh using GPD-PC's own configuration and public key. A small timestamped result is saved beside the launcher; task enablement and a completed refresh are reported separately. It does not copy keys, replace host settings or change firewall rules.

It uses the current user's local file permissions through S4U, with no stored password and no interactive sign-in requirement. The task runs the published HTTP server through Windows' built-in PowerShell. Its supervisor launches the saved PowerShell 7 mirror helper when enabled; that helper uses only the public key. Setup verifies and exports a public-only key copy into the local server state directory, outside the served directory, so the task does not depend on access to the publisher's profile folder. The original signing-key paths and identity are preserved. It does not build code or read the private key at boot. Keep the checkout, published server and saved PowerShell 7 runtime at their configured paths. Preserve an existing compatible task; do not replace an unrelated task with the same name.

`scripts/Start-LanUpdateServer.ps1` reuses/starts the scheduled task. `scripts/Stop-LanUpdateServer.ps1` stops the task and its server until manually started or the next boot. For permanent disabling, disable **HappyCheats LAN Update Server** in Windows Task Scheduler. Startup failures are recorded in `artifacts/lan-updates/startup-error.log` and Task Scheduler's last-run result.

## Publishing and peer synchronization

Project policy in `AGENTS.md` requires source sync, a signed GitHub release, a fresh standalone EXE and the publishing PC's local LAN mirror. The normal publisher uses all three client feeds and requires that PC's saved LAN configuration. Substitute a globally unique, strictly higher unpublished version and matching English/Chinese notes:

```powershell
.\scripts\Publish-Update.ps1 -Version <new-version> `
  -NotesEnglish .\docs\releases\<new-version>.en.txt `
  -NotesChinese .\docs\releases\<new-version>.zh.txt
```

The command builds and tests once, stages the complete distributions, signs one GitHub feed and a separate feed for each publishing PC, then publishes verified GitHub assets before installing the local mirror. All three signed feeds identify the same update ZIP size and SHA-256. A signed `mirror.json` covers the feed assets, complete EXE, update ZIP and other release artifacts. GitHub stores `latest-lan-76.json` and `latest-lan-59.json`. Each PC installs its own feed as `latest.json`. JACK-NAS reuses GitHub's signed `latest.json` and needs only the public verification key.

`-SkipPayloads` is allowed only when payloads are unchanged or every changed payload was explicitly rebuilt and validated. Tests run by default. Reviewed release changes must be committed, pushed and integrated into shared `main`; the repository-wide publish lock prevents concurrent releases. `-PublishLan` and `Publish-LanUpdate.ps1` remain compatible with older staged releases, but the flag is unnecessary for a new release. See the [source and release workflow](github-updates.md). Optional `-NewGame 'Game name'` accepts multiple display names; the actual implementation and payload must also be included.

To refresh this host from the latest signed GitHub release without rebuilding or publishing, run in PowerShell 7:

```powershell
.\scripts\Sync-LanUpdate.ps1
```

The helper reads local `server.json`, downloads the signed `mirror.json`, verifies its established key, repository, stable channel, version and source commit, then downloads the host-specific feed, update ZIP and complete EXE from that version's pinned GitHub release. It verifies signed sizes/hashes, the LAN feed's exact endpoint and package identity, and the package's source metadata before exposing the new feed. It refuses downgrade, conflicting same-version feeds and changed immutable archives. Old feed/EXE copies are retained as backups. GitHub failures or invalid assets leave the existing published feed available; retry when the cause is resolved. Releases before 0.3.54 lack `mirror.json`, so refresh can report a missing asset until the first new-format release is published. A failed local mirror after GitHub publication is an incomplete release step: rerun the original publisher against its immutable stage or run the mirror helper.

With `-EnableMirror`, the boot supervisor runs this refresh when the server starts, then **300 seconds after each completed attempt** by default. `-MirrorIntervalSeconds` accepts 60–86400 seconds during setup. A refresh exceeding 30 minutes is stopped and retried after the interval; HTTP serving continues. The helper shares the local publication lock, so a release or another refresh cannot write the same mirror concurrently. This mechanism must be enabled locally on each PC; pulling source or starting an ordinary server does not enable it automatically. On the original PC, first fetch and integrate the current scripts, preserve its `.76` configuration, then run `Install-LanUpdateStartup.ps1 -EnableMirror` once from administrator PowerShell 7. Offline peers catch up after they come online and successfully refresh.

Interrupted update ZIP and complete EXE downloads retain bounded `.partial` files in the version's mirror cache, with the signed SHA-256 in each filename. A later attempt requests the remaining bytes from that same version-pinned GitHub asset. The helper validates the exact HTTP range and total signed size before appending; if the server ignores the range, it safely restarts the transfer. Transport failures, read timeouts and the supervisor's 30-minute limit preserve progress. Only the full signed size and SHA-256 allow a partial to become a complete cache asset; a final hash mismatch discards the partial and reports failure. Signed metadata/feed downloads remain bounded and nonresumable. An existing complete cache is reverified and reused. These cache files are outside the served public directory, so an interrupted download cannot replace the active release.

When the corresponding mirror is current and the host is reachable, another LAN PC can download either complete starter:

```text
http://192.168.2.76:17845/happycheats/HappyCheats.exe
http://192.168.2.59:17845/happycheats/HappyCheats.exe
```

The [latest complete EXE on GitHub](https://github.com/flazedude/happycheats/releases/latest/download/HappyCheats.exe) remains available independently. Every release requires new changelog files and a higher unpublished version. From 0.3.55, clients check at startup and every 30 minutes, automatically downloading verified updates in the background. **Updates** shows progress without disabling the cheat window. Once ready, users choose **Restart & install** or **Later**. After updating the client, use **Install / update** for affected games to apply new trainers.

Known official earlier configurations migrate at runtime only when their key and channel match the bundled defaults. Custom configurations are preserved. Older clients without a compatible update route need the latest standalone EXE once. User settings remain in `%LOCALAPPDATA%/HappyCheats/settings.json`.

## Historical bridge and setup status

The one-time **0.3.52** migration bridge served the identical signed GitHub feed at `.76`, with its ZIP URL pointing to GitHub. Versions **0.3.52–0.3.53** used GitHub directly; **0.3.46–0.3.51** could fall back to GitHub when LAN failed. Preserve those published artifacts and backups; do not rebuild a different package under an old version.

On 30 October 2026, JACK-PC's `.76` mirror was enabled with the 300-second interval, and its S4U scheduled supervisor completed an automatic refresh to 0.3.55 at 12:00:24 UTC (20:00 local). After a GitHub transport failure, the 0.3.55 ZIP and complete EXE were downloaded from GPD-PC's reachable `.59` LAN server, checked against GitHub's signed mirror metadata and package source record, then placed in the immutable local cache; the scheduled helper verified and activated them. Both hosted feeds and package identities matched the signed GitHub release. JACK-PC's original key identity, address and archive backups were preserved. GPD-PC's remote scheduled-task query timed out, so its automatic refresh configuration was not independently verified from JACK-PC. Neither host was reboot-tested in this check. These observations establish that cross-PC download and JACK-PC's scheduled activation worked at that time; verify each host's current feed/task state when assessing later synchronization.

## Files and troubleshooting

### ProxyKing namespace

The server can also serve ProxyKing at `/proxyking/` from the separate `public/proxyking` subdirectory. Only its feed, installer, signature, source and notice filenames are allowed. HappyCheats feeds, signing keys, packages, mirror refresh, startup task and port remain independent. ProxyKing uses its own established Tauri signing key; never use HappyCheats' key to sign it. ProxyKing's repository contains its publication and verified mirror instructions. Deploy the updated server executable on a host before claiming its ProxyKing namespace is available; older server builds return 404. This server-only change does not change the HappyCheats client or trainers.

- `artifacts/lan-updates/server.json`: saved address, port and paths (not secret key material).
- `artifacts/lan-updates/public/`: release ZIPs, signed feed and starter EXE.
- `%LOCALAPPDATA%/HappyCheatsPublisher/publisher.json`: machine-local protected key paths; existing older key locations remain valid. Back up the private key; replacing it breaks existing clients' trust.
- `artifacts/lan-updates/server.log` and `server-error.log`: server logs.
- `artifacts/lan-updates/mirror.log`, `mirror-error.log` and `mirror-supervisor.log`: refresh output and supervisor results.
- `artifacts/lan-updates/mirror-cache/` and `mirror-backups/`: verified release downloads and retained previous public files.
- `http://192.168.2.76:17845/health` and `http://192.168.2.59:17845/health`: connectivity checks, which must also be tested from another PC before claiming cross-PC access.

If only the host can connect, run the start command once as administrator with `-OpenFirewall`, verify both PCs are on the same LAN, and check router guest/client isolation. A proxy/VPN may require a private-address bypass. No router port forwarding is needed.

Changes to the signed addresses, port or LAN subnet still require a coordinated migration. Ordinary DHCP changes within the home subnet use the discovery procedure above.

HTTP is supported only on literal RFC1918 private IPv4 addresses and loopback; public endpoints still require HTTPS. LAN downloads retain signature and SHA-256 checks. HTTP does not encrypt downloads; signatures prevent substituting release content but do not prevent blocking or replaying an older feed. The server allows GET/HEAD for release filenames only, with no directory listing or upload API. Feed/starter responses bypass caching; versioned archives support ranges and immutable caching. See [recovery instructions](updates.md#recovery-and-retained-backups).

Run `scripts/Test-LanUpdateServer.ps1` for real HTTP checks. `tests/HappyCheats.Tests` also tests private address boundaries and signed LAN downloads.

