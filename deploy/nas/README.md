# HappyCheats LAN mirror on JACK-NAS

Container Station runs one read-only service on the NAS at `http://192.168.2.51:17845`. Reserve the NAS address on the router. An address change also requires updating Docker's port binding. Keep this port on the home network and leave the two existing Windows servers and their startup tasks intact.

The mirror checks the public signed GitHub client inventory and trainer catalog independently at startup and five minutes after each refresh. If the GitHub trainer catalog is unreachable, the mirror tries the same signed `cheats.json` from the configured LAN peers in order. Catalog requests have a one-minute timeout per source. The mirror verifies the publisher signature and checks for rollback or substitution before downloading any new packages. The client inventory still comes from GitHub.

For package downloads, the mirror tries LAN peers first and can retry GitHub after a transport failure. A signature, identity, size or digest failure stops that refresh. The mirror keeps serving the last complete verified set. No GitHub token, publisher configuration, private key, NAS account or game files belong in the image or the cache.

## Build

Use a supported Go toolchain in this directory. Build for the NAS CPU. The example targets Linux ARM64 from PowerShell 7.

```powershell
go test -count=1 ./...
$env:CGO_ENABLED = '0'
$env:GOOS = 'linux'
$env:GOARCH = 'arm64'
go build -trimpath -ldflags='-s -w' -o "$env:TEMP\mirror" .
Get-FileHash "$env:TEMP\mirror", .\Dockerfile
```

Use a new private build directory on the NAS. Copy only the verified executable as `mirror`, this Dockerfile, the NAS system CA bundle as `ca-certificates.crt`, and the established publisher's **public** SubjectPublicKeyInfo PEM as `public.pem`. Verify hashes on the NAS against the originals. Create an empty `data` directory for the non-root volume mount. The example uses the QNAP legacy Docker builder.

```sh
mkdir -m 755 data
chmod 555 mirror
chmod 644 public.pem ca-certificates.crt
image=happycheats-mirror:arm64-$(sha256sum mirror | cut -c1-8)
DOCKER_BUILDKIT=0 docker build --network=none -t "$image" .
docker run -d --name happycheats-mirror --restart unless-stopped \
  --read-only --cap-drop ALL --security-opt no-new-privileges --memory 128m \
  --log-opt max-size=2m --log-opt max-file=2 \
  -p 192.168.2.51:17845:17845 -v happycheats-mirror-data:/data \
  "$image" -peers 192.168.2.85
```

The optional `-peers` list uses current Windows mirror IPv4 addresses, separated by commas. Omit it to fetch signed packages directly from GitHub. A stale PC may have an older standalone EXE. In that case the server logs the mismatch and retries after the PC mirror updates. If replacing the container, keep the same private named volume and run only one writer. Keep the previous image for rollback. The volume retains old package bytes and needs enough space for future releases.

## Verify

```sh
docker logs --tail 20 happycheats-mirror
curl -fsS http://192.168.2.51:17845/health
curl -fsSI http://192.168.2.51:17845/happycheats/cheats.json
curl -fsSI http://192.168.2.51:17845/happycheats/latest.json
```

Health returns 503 during initial sync and 200 once both tracks are ready. It measures readiness, not freshness. Check the logged version and revision against GitHub. The server accepts GET and HEAD from the home subnet and supports byte ranges. It serves the original signed GitHub feeds plus the matching trainer archives, client ZIP and standalone `HappyCheats.exe` under `/happycheats/`. No upload or directory listing is provided. A restart verifies the cache before serving it even if GitHub is offline.

Official clients from 0.3.78 prefer JACK-NAS for both client and trainer downloads, followed by JACK-PC, GPD-PC and GitHub. Parallel checks still select the newest signed version. A stale NAS cannot hide a newer package. Only transport failures allow retrying another source for the same verified bytes. The original signed GitHub URL stays intact. Version 0.3.77 checks the NAS after the two PCs. No server change is required to upgrade download priority.
