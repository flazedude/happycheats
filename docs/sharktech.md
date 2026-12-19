# Sharktech update mirror

The VPS can pull signed HappyCheats releases and trainer packages directly from GitHub. The two LAN hosts keep their original addresses, startup tasks, signing identity and publication workflow. The VPS needs only the existing public verification key. It has no upload endpoint and needs no access to either PC.

**Client rollout is separate.** Client 0.3.74 still checks JACK-PC, GPD-PC and GitHub. Enabling a web server does not change installed clients. The signed feeds on the VPS retain their original GitHub URLs. A future client must recognize the exact approved HTTPS endpoint for both feeds and download the matching package from that endpoint. Editing a feed would invalidate its signature. Keep GitHub last and prefer matching LAN packages first. Verify the actual host before including its URL in a signed client release.

## Preparing the server

The example in [deploy/sharktech](../deploy/sharktech) uses Linux, systemd, PowerShell 7.4 or later at `/usr/bin/pwsh`, and an existing Nginx HTTPS virtual host. Choose a hostname with a valid certificate and decide whether that host should be reachable over the internet or only through a VPN. The example inherits the virtual host's network access policy. It does not set up DNS, TLS or a firewall.

1. Create an unprivileged service account named `happycheats-mirror`. Install the following four files from the reviewed source under `/opt/happycheats-mirror/`, owned by root and readable by the service.

   - `scripts/Sync-LanUpdate.ps1`
   - `scripts/Sync-CheatUpdate.ps1`
   - `scripts/LanMirror.Common.ps1`
   - `scripts/CheatUpdates.Common.ps1`

2. Place the established public key in the same directory as `release-public.pem`. Verify its identity against the existing publisher's public key. Keep the signing key, credentials, publisher settings and both LAN configurations on the PCs.
3. Install `happycheats-mirror.service` and `happycheats-mirror.timer` in `/etc/systemd/system/` as root-owned files with mode 0644. Run the first refresh and inspect the result before exposing downloads.

   ```sh
   sudo systemctl daemon-reload
   sudo systemctl start happycheats-mirror.service
   sudo journalctl -u happycheats-mirror.service -n 30
   ```

4. Include `happycheats.nginx.conf` **inside the intended HTTPS server block** after checking for overlapping locations. Run `sudo nginx -t` and reload Nginx after validation. Only the allowlisted files under `/var/lib/happycheats-mirror/public/` should be served at `/happycheats/`. Keep the parent directory, cache, backups, logs, temporary files and scripts outside web access.
5. From a client network, verify `latest.json` and `cheats.json` against the original GitHub bytes. Verify the ZIPs and `HappyCheats.exe` against signed sizes and SHA-256 hashes. Check GET, HEAD, byte ranges, rejection of uploads and rejection of unlisted files. Then enable recurring refresh with `sudo systemctl enable --now happycheats-mirror.timer`. Check the next completed run in the journal.

## Refresh and recovery

For a standalone refresh, run as the service account with the same state and key paths.

```sh
pwsh -NoProfile -NonInteractive -File /opt/happycheats-mirror/Sync-LanUpdate.ps1 \
  -SharktechRoot /var/lib/happycheats-mirror \
  -PublicKeyPath /opt/happycheats-mirror/release-public.pem
```

The timer runs five minutes after each completed attempt. The helper locks the dedicated state directory, refreshes independent trainers first, then checks the stable client release. It validates the signed GitHub mirror manifest, the exact version-pinned package URL, the source commit in the client ZIP, and signed file sizes and hashes. Each feed advances only after its files verify. One feed can advance while the other reports a failure. Repeating an unchanged refresh verifies the files without creating new backup copies.

Monitor available disk space. The first refresh stores both a cache and a served copy of the downloads. Later refreshes retain older ZIPs and backups. Keep the state and served files on one filesystem. After a connection failure, retry the same command to reuse verified files and resume incomplete client downloads. Investigate signature errors, conflicting versions or changed files before retrying. Preserve existing releases and backups.

To stop refreshes, disable the timer with `sudo systemctl disable --now happycheats-mirror.timer`. To stop serving this mirror, remove only its Nginx include, validate the configuration and reload. GitHub releases and both LAN services remain independent.
