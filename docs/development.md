# Working on Watch2Gether

The quickest way to follow a room through the code is to start in
[RoomScreen.cs](../Client/UI/RoomScreen.cs). It opens the room, processes
keyboard input and starts the player. SignalR callbacks hand updates back
to the screen loop so they don't redraw the terminal while you're typing.

## Build and run

Use Windows x64 and the .NET 10 SDK. Run these commands from the repository
root in an interactive PowerShell window.

```powershell
dotnet build Watch2Gether.slnx -c Release
dotnet run --project Client -c Release
```

Open a second terminal and run the client again to join your own room.
For a local-only startup check, run
`dotnet run --project Client -c Release -- --check-peer`.

The client targets `net10.0-windows`. Spectre.Console draws the menus.
The SignalR client handles room events. WPF provides the Windows playback
window when mpv isn't available. The Windows distribution includes the
.NET runtimes. A source build restores packages through NuGet.

## From invitation to playback

1. [PeerHost](../Client/Networking/Peer/PeerHost.cs) starts an ASP.NET Core
   Minimal API on Kestrel with a temporary TLS certificate. The client project
   compiles the server's hub, services and endpoints alongside its own code.
   Starting a direct room doesn't launch the separate server executable.
2. [Discovery](../Client/Networking/Peer/Discovery.cs) sends a random challenge
   on the LAN. The host signs its reply with an HMAC keyed by the room code.
   The guest checks the reply and pins the certificate fingerprint. A captured
   reply lets someone guess short codes offline. Prefer a full invitation
   shared privately on an untrusted network.
3. [WatchRoomHub](../Server/Hubs/WatchRoomHub.cs) handles SignalR calls at
   `/watch`. [RoomManager](../Server/Services/RoomManager.cs) keeps membership,
   grants and playback state in memory. A direct host runs one room per app
   instance. Use separate instances with automatic ports for independent rooms.
4. The host selects a file. [MovieDiscovery](../Shared/MovieDiscovery.cs)
   checks Downloads recursively, including a relocated Windows Downloads
   folder. Extension matching ignores case and file age. The scan skips
   inaccessible directories and reparse points. An extension only identifies
   a candidate. For example, a TypeScript file can match `.ts`.
5. The host keeps the selected file open. Each member gets a separate bearer
   token for the movie. [MediaEndpoint](../Server/Endpoints/MediaEndpoint.cs)
   serves GET and HEAD at `/media/{movieId}`. HTTP Range requests let the
   player seek without fetching the entire file. A guest can't request an
   arbitrary host path. Replacing the movie revokes the previous grants.
6. [PlayerBridge](../Client/Networking/Peer/PlayerBridge.cs) gives the guest
   player a temporary loopback URL. It forwards ranges, adds the bearer token
   and checks the remote TLS certificate for direct rooms. The video travels
   over HTTPS. SignalR carries control messages and playback state.

For network setup and the optional relay, see [connectivity](../INTERNET.md)
and [LAN testing](../LAN-TEST.md).

## How the players stay together

[PlaybackSync](../Client/Networking/PlaybackSync.cs) publishes the host's
position, pause and buffering flags. While playback is steady it limits
updates to roughly once a second. Changes to pause or buffering and larger
position changes trigger earlier updates. The server rejects guest controls
and stale sequence numbers. A session identifies a run of the current movie.

[RoomClock](../Client/Networking/RoomClock.cs) measures a round trip at
connection time. Every 15 seconds it takes three samples and keeps the
shortest round trip. It compares the server time with the local midpoint
without changing the PC clock. For moving playback, the host allows half
a round trip for travel to the server, capped at 750 ms.

The guest converts the server timestamp to local time and adds the elapsed
time to the reported position. The target stops advancing while the host
is paused or buffering. Guests correct errors above 300 ms while playing
or 100 ms while held. The players wait at least 750 ms between corrective
seeks so a slow seek can finish.

An approved late joiner receives the movie and a current position snapshot.
After a guest disconnects, direct and relay rooms retain the resume ticket
for 60 seconds. Rejoining issues a fresh media grant. If automatic recovery
fails, join manually. Leaving as host closes the room.

## Files the browser lists

The extension list lives in [MovieDiscovery.cs](../Shared/MovieDiscovery.cs).
These are the extensions the browser recognizes in 0.5.0.

```text
.3g2  .3gp  .asf  .avi  .divx  .f4v  .flv  .m2ts
.m2v  .m4v  .mkv  .mov  .mp4   .mpe  .mpeg .mpg
.mts  .mxf  .ogv  .rm   .rmvb  .ts   .vob  .webm  .wmv
```

## Players and encoders

[MediaPlayerService](../Client/Services/MediaPlayerService.cs) looks for
`mpv.exe` on PATH and in common Windows install locations. It launches mpv
as a separate process and exchanges JSON commands over a Windows named pipe.
To exercise the native player even with mpv installed, run the following
in a new PowerShell window.

```powershell
$env:WATCH2GETHER_PLAYER = 'windows'
dotnet run --project Client
```

[RoomVideo](../Client/Services/RoomVideo.cs) uses mpv separately for encoding.
Original bypasses the encoder. Auto chooses a profile from the host's stated
upload budget and audience size. When a direct guest switches to Data Saver,
the player reopens a separate file. Byte offsets in one encode don't identify
the same frames in another. See [quality settings](../INTERNET.md#choosing-a-quality).

## Tests and packages

```powershell
.\scripts\Test-Connection.ps1
dotnet run --project tests/Peer -c Release
.\scripts\Test-Relay.ps1
```

Build Release first. The connection script starts the standalone server
and checks Ping/Pong. The peer suite opens local rooms and simulates router
responses. The relay suite uses a local test server. Add `-Playback` to
the relay script for mpv playback or `-Expiry` for room expiration.
The [group test notes](../tests/RESULTS-0.5.0.md) include the media fixtures
and commands for testing nine decoders.

To build local distribution files, use the same version for both scripts.
The Windows script creates the checksum list and WinGet manifests. The Linux
script adds the optional relay archive to that list.

```powershell
.\scripts\Package-Windows.ps1 -Version 0.5.0
.\scripts\Package-Linux.ps1 -Version 0.5.0
.\scripts\Test-Installer.ps1
```

The default output directory is `artifacts`. The installer test temporarily
changes the user PATH and restores it during cleanup. See the
[WinGet notes](../winget/SUBMISSION.md) for manifest checks and the
[relay guide](../deployment/README.md) for Linux setup.

## Test a downloaded package

To install a specific build, put `install.ps1`, `Watch2Gether-win-x64.zip`
and `Watch2Gether-win-x64.zip.sha256` in the same directory. Run this from
that directory in a test account.

```powershell
.\install.ps1 -PackagePath .\Watch2Gether-win-x64.zip
watch2gether --version
watch2gether --check-peer
```

For an online install, `.\install.ps1 -Version 0.5.0` selects that release.
Add `-InstallMpv` to offer installation through WinGet if mpv is missing.
Use `-Update` for an existing managed installation. The installer checks
the ZIP hash and refuses downgrades.
