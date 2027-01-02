# Connecting across networks

Start with **Host Room > Internet**. Watch2Gether starts a temporary HTTPS
listener on the host PC. If it finds a public address, press **C** to copy
the full invitation. Press **C** again to cycle through alternatives. Use
**V** to inspect the addresses and compare fingerprints privately.

The guest chooses **Join Room** and pastes the complete invitation. A direct
invitation starts with `W2G1|` and includes the room code, IP address, TCP port
and certificate fingerprint. The guest checks the host certificate against
that fingerprint. Send the invitation over a trusted channel. Display names
are chosen by participants, so confirm who requested access before approving.

The eight-character LAN code alone can't locate a host across the internet.
There is no global room directory. A new room gets a new certificate, so
discard old invitations.

## If the guest can't connect

Run `watch2gether --check-peer` on the host. This creates an encrypted room
on the same PC. It checks the application without testing the router or the
guest's path to the host.

- **No Internet invitation.** The app checks for public IPv4 and IPv6
  addresses. On compatible routers it requests a temporary TCP mapping
  using PCP or NAT-PMP. If the router is behind another NAT, including
  carrier-grade NAT, that mapping may still be private. Try a host on
  another network or a reachable IPv6 address.
- **Invitation exists but the connection times out.** An advertised address
  doesn't prove that incoming traffic can reach it. Check the host firewall
  for the app and the active network profile. Try the next address with **C**.
  An IPv6 invitation requires IPv6 connectivity on the guest side too.
- **Mapping lost or host restarted.** Rehost and send a fresh invitation.
  The app renews temporary mappings while hosting and requests removal
  when the host leaves.
- **Both PCs are on the same network.** Follow the [LAN guide](LAN-TEST.md).
  Some routers can't route a connection from inside the LAN back through
  their own public address.

If you control a router with public IPv4, you can forward a TCP port to the
host manually. For example, forward external TCP 25178 to TCP 25178 on the
host's private address. Allow that port for the app in the host firewall.
Run the following in the same PowerShell window you'll use to host.

```powershell
$env:WATCH2GETHER_PEER_PORT = '25178'
$publicIP = Read-Host 'Public IPv4 address of your router'
$env:WATCH2GETHER_PUBLIC_ENDPOINT = "${publicIP}:25178"
watch2gether
```

Choose **Internet**. The manual public endpoint skips automatic router
mapping. The local port must be between 1024 and 65535. Close that shell
and remove any manual forwarding and firewall rules when finished. Never
expose the separate LAN server's plain HTTP port to the internet.

## Choosing a quality

Every direct guest receives a separate stream. For example, a 4 Mbps movie
sent to five guests needs about 20 Mbps of host upload before overhead.
A guest can start watching without downloading the entire file first.

Choose **Original** to stream the existing file. For a smaller stream the
host needs an mpv build with libx264 and AAC encoding. Run
`watch2gether --find-mpv` to check which executable the app finds. To install
mpv separately with WinGet, use `winget install --id shinchiro.mpv --exact`.

| Profile | Maximum size | Video rate limit |
| --- | --- | ---: |
| Data Saver | 640 x 360 | 500 kbps |
| 480p | 854 x 480 | 1,000 kbps |
| 720p | 1280 x 720 | 2,200 kbps |
| 1080p | 1920 x 1080 | 4,500 kbps |

The encoder preserves aspect ratio and avoids upscaling. Allow another
96 kbps for audio per guest. These rates are estimates for planning. Seeking
can cause bursts. Re-encoding can lose subtitles, extra audio tracks and HDR
information, and some originals are already smaller than the encoded copy.

**Auto** asks for your available upload speed and expected guest count.
It divides 80% of that upload budget among the guests and picks the highest
profile that fits. It falls back to Data Saver if none fit. Enter the number
you expect, including friends who will join later.

In direct rooms, Auto also prepares a Data Saver copy if it picked a higher
profile. After four continuous seconds of reported buffering, the affected
guest reopens the smaller file and catches up to the host. Playback may
pause briefly during the change. Quality stays lower for that selection.
Fixed profiles don't switch automatically.

The host prepares each copy once, before playback. Allow time and temporary
disk space for the whole movie. Press **Esc** to cancel preparation.
Watch2Gether removes temporary copies on replacement or normal exit. After
a crash, check for leftover `watch2gether-` folders under `%TEMP%`.

## Test across two networks

Keep the movie on the host PC only. Put the guest on a different network,
such as a phone hotspot. Join using the full Internet invitation. Check
that declining a request blocks access, then try again and approve it.
Play, pause and seek. Have another guest join partway through and check
that playback starts near the host position. Disconnect a guest briefly
and check that playback resumes. Finally, close the room and confirm the
old invitation no longer works.

## Using a private relay

If neither network accepts inbound connections, you can use a relay you
trust. Watch2Gether never switches to a relay automatically. The operator
can see room membership and media because TLS ends at the relay.

Both participants need the same HTTPS origin. Replace the example with
the operator's address before starting the client.

```powershell
$env:WATCH2GETHER_CLOUD_URL = 'https://relay.example.org'
watch2gether
```

You can also put the origin in `cloud-url.txt` next to the executable.
The environment variable takes precedence. Use just the origin, without
a path, query or embedded credentials.

1. On both PCs, select **Settings > Optional cloud relay**. Check the origin.
2. Choose **Host Room** and enter the operator's host key when prompted.
   Hosts can also set `WATCH2GETHER_HOST_KEY` in their own process. Never
   share this key with guests.
3. Give guests the eight-character relay room code. They choose **Join Room**
   on the same relay. Approve each request as usual.

The relay uses the initial quality only. It serves authorized byte ranges
and keeps a small memory cache. Only share media you have permission to
distribute. An admitted viewer can save the bytes they receive.
