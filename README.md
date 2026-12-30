# Watch2Gether

Watch local movies or invite up to nine friends to watch in sync. Each Windows
x64 host runs an encrypted room inside Watch2Gether. The host must stay online.
You need no account, hosted service, or separate server for direct rooms.

## Start on Windows

Close old copies of Watch2Gether. On **each PC**, run this in PowerShell
to install or upgrade to the newest P2P build, including testing prereleases.
Review the [installer](https://github.com/Omveer-07/Watch2gether/releases/download/v0.5.0/install.ps1)
before running downloaded code.

```powershell
& ([scriptblock]::Create((Invoke-RestMethod 'https://github.com/Omveer-07/Watch2gether/releases/download/v0.5.0/install.ps1')))
watch2gether --version
watch2gether --check-peer
```

Expect 0.5.0 or later. The check creates a temporary encrypted local room.
It cannot verify reachability across the internet. The old stable installer
at releases/latest skips prereleases. If you still see an old version,
run `where.exe watch2gether` outside the old ZIP folder and check the first
path. The installer manages `%LOCALAPPDATA%\Programs\Watch2Gether`.
Do not launch an old extracted copy or a stale shortcut.

### Portable alternative

Download the [0.5.0 testing prerelease](https://github.com/Omveer-07/Watch2gether/releases/tag/v0.5.0).

1. Compare `Get-FileHash .\Watch2Gether-win-x64.zip` with the trusted release checksum.
2. Extract the ZIP and open **Watch2Gether.exe**. The .NET runtime is included.
3. For a global command, place the release installer, ZIP and checksum files together
   and run `.\install.ps1 -PackagePath .\Watch2Gether-win-x64.zip` in PowerShell.
   Open a new terminal and run `watch2gether`. Use the same installer with
   `-Update` for upgrades or `-Uninstall` to remove the installed copy.

Windows playback works with supported system codecs. Try an H.264/AAC MP4
first. Windows N editions may lack media components. If installed, mpv is
preferred for broader format support. The installer offers it only with
`-InstallMpv`. Set `$env:WATCH2GETHER_PLAYER='windows'` to force native playback.

## Watch together

1. Choose **Settings > Direct P2P** (default at startup, even with a saved server address).
   Choose **Host Room**, enter your name and select **Private LAN** or
   **Internet**. Permit the host app on
   the intended Windows firewall profile if prompted.
2. On trusted Wi-Fi press **K** to copy the LAN code. If discovery fails,
   press **A** for the full LAN invitation. **V** reveals or hides invitations
   so you can compare fingerprints privately. Across networks press **C** to copy the entire
   **Internet** invitation beginning with `W2G1|` through a trusted private channel.
   It contains the host IP, port, code and certificate fingerprint.
   Press **C** again for an alternate address if available. An eight-character
   direct code never works across the internet. If no Internet invitation
   appears, try another host or see troubleshooting below.
3. Guests open **Join Room**, enter a name and paste the code or invitation.
   The host verifies the person separately and presses **Y** or **N**.
   Display names alone prove no identity.
4. Host presses **M** to choose a movie from Downloads and a quality, then **P** to play.
   Guests follow automatically and can press **P** to rejoin playback.
   Space pauses or resumes, left/right seek, up/down adjust local volume
   and Q closes playback. Only the host controls shared playback.
5. **L** leaves. Host departure closes the room. Open another app instance
   for another independent room. Use automatic ports for simultaneous hosts.

Share only authorized media with trusted peers. Use a full invitation on
untrusted networks. Short codes permit offline guessing from captured LAN
discovery traffic. Compare fingerprints privately. Anyone you admit can save
received bytes. Each guest consumes roughly the movie bitrate in host upload.

## Quality and bandwidth

Rooms have **10 seats including the host**. Use 0.5.0 or later on all devices.
Choose quality after pressing M in a direct room. Original starts immediately
and preserves every byte. Other options require a host mpv build with H.264
(libx264) and AAC encoding support. Guests need no encoder. Windows can play
supported MP4 files using its native components.

| Choice | Maximum frame | Target video ceiling | Approx. upload for nine guests including audio |
|---|---|---:|---:|
| Data Saver | 640 x 360 | 500 kbps | 5.36 Mbps |
| 480p | 854 x 480 | 1,000 kbps | 9.86 Mbps |
| 720p | 1280 x 720 | 2,200 kbps | 20.66 Mbps |
| 1080p | 1920 x 1080 | 4,500 kbps | 41.36 Mbps |
| Original | Source | Source | Nine times source bitrate |

These estimates exclude transport overhead and bursts during seeks. Allow
extra capacity. Files are never upscaled. Reduced modes may omit additional
audio tracks, subtitles or HDR information. Encoded copies may be larger
than originals for efficient sources.

**Auto** asks for available upload in Mbps and expected guests. It reserves
20% headroom and picks the highest fitting profile, down to Data Saver.
For direct rooms above Data Saver it also prepares a shared Data Saver copy.
After four seconds of continuous reported buffering, only the affected
guest reopens the smaller stream and follows the current host position.
This can briefly interrupt playback. It stays at that quality for the
current selection. Rejoining starts a fresh session. There is no automatic
upshift. The optional relay uses only the initial profile. Legacy separate
LAN servers use Original.

The host encodes each chosen profile once before playback. Allow enough
time and temporary disk space for the entire movie, or press Esc to cancel.
Copies are removed on replacement or normal exit. After a crash check
%TEMP% for leftover watch2gether- folders. Direct hosting still sends
separate encrypted bytes to every guest. There is no hosting subscription.

Clock probes estimate network delay and clock differences without changing
the system clock. Guests use server timestamps to account for travel time
and correct drift over 300 ms while playing or 100 ms while paused.
A host stall holds the group. Guest buffering is handled independently.
Late and reconnecting guests receive the current position and a fresh token.

## Direct networking and troubleshooting

* The host opens a temporary TCP listener. SignalR uses WSS and selected
  movie bytes travel over HTTPS using Range requests. The invitation pins
  the room certificate. The player uses a temporary loopback URL on its own
  PC. No movie is uploaded to a service. Rejoin with the current invitation
  if reconnection fails. A restarted host creates a new room and certificate.
* LAN discovery uses IPv4 multicast on UDP 46178. Client isolation, VPNs,
  multiple adapters or firewalls may interfere. Try the LAN invitation.
* Internet mode can expose the room listener to incoming connections.
  It checks public addresses and tries a renewable TCP port mapping using
  [PCP](https://www.rfc-editor.org/rfc/rfc6887.html) or
  [NAT-PMP](https://www.rfc-editor.org/info/rfc6886/) on compatible routers.
  The app requests removal when hosting ends. An advertised address does
  not guarantee reachability. Test from another network.
* No Internet invitation or timeout? Check inbound TCP permissions, try
  another host or use reachable IPv6 on both sides. CGNAT, double NAT,
  restrictive firewalls and routers with mapping disabled can prevent access.
  If you manage a public IPv4 router, set WATCH2GETHER_PEER_PORT to a
  fixed port (1024-65535), forward TCP to it and set
  WATCH2GETHER_PUBLIC_ENDPOINT to your public IP:port before starting.
  This skips automatic mapping. Remove your manual rule after use.
* There is no global code directory. A distributed lookup network would
  need bootstrap peers. [WebRTC](https://webrtc.org/getting-started/peer-connections)
  with [ICE](https://www.rfc-editor.org/info/rfc8445/) needs signaling to
  exchange candidates. STUN discovery of a UDP mapping cannot open this TCP
  listener. Some peer pairs still need TURN. This version uses invitations
  and direct TCP, without WebRTC, STUN, TURN or automatic relay fallback.

## Other modes

The separate server remains available for older trusted LAN setups.
Choose **Settings > Local / LAN host** or **LAN guest** and follow
[LAN-TEST.md](LAN-TEST.md). Keep legacy HTTP private.
[Optional cloud relay](INTERNET.md) is an explicit choice for users who
already have a trusted relay. GitHub is used only for development and distribution.

## Verify and package

With the .NET 10 SDK on Windows, run these commands at the repository root.

```powershell
dotnet build -c Release
dotnet run --project tests/Peer -c Release
.\scripts\Test-Connection.ps1
.\scripts\Test-Relay.ps1
.\scripts\Package-Windows.ps1 -Version 0.5.0
.\scripts\Test-Installer.ps1
```

For native playback tests append `-- path\to\sample.mp4` to the Peer command
using a seekable H.264 test video at least 12 seconds long.
Physical LAN and internet verification remain pending. Repeat the watch
steps on two PCs first on Wi-Fi, then on different networks. Leave the
guest Downloads empty. Verify deny and approve, playback, host pause/seek,
independent volume, brief network loss, resync and revocation after host exit.

## Play a movie

Put a movie in Downloads or one of its subfolders. Use the arrow keys and
Enter to choose **Browse Local Movies**, then select a file. Scroll past
the first ten entries to see more. The scan skips inaccessible folders
and reparse points such as junctions and symbolic links.

Discovery ignores file dates and matches these extensions in any letter case.

```text
.3g2  .3gp  .asf  .avi  .divx  .f4v  .flv  .m2ts
.m2v  .m4v  .mkv  .mov  .mp4   .mpe  .mpeg .mpg
.mts  .mxf  .ogv  .rm   .rmvb  .ts   .vob  .webm  .wmv
```

