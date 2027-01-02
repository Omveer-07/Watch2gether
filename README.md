# Watch2Gether

Watch2Gether plays videos on Windows x64. You pick a file from Downloads and
up to nine friends can watch along. The host controls playback. Each guest
streams the video from the host and adjusts their own volume.

Direct rooms run inside the app. You don't need an account or a separate
server. The host has to stay online.

## Install on each PC

Close any running copies. In PowerShell, run the command below after reviewing
the [installer](https://github.com/Omveer-07/Watch2gether/releases/download/v0.5.0/install.ps1).
It installs the newest compatible P2P build, including prereleases, under
`%LOCALAPPDATA%\Programs\Watch2Gether` and adds it to your user PATH.

```powershell
& ([scriptblock]::Create((Invoke-RestMethod 'https://github.com/Omveer-07/Watch2gether/releases/download/v0.5.0/install.ps1')))
watch2gether --version
watch2gether
```

For a portable copy, download `Watch2Gether-win-x64.zip` and its `.sha256`
file from the [0.5.0 prerelease](https://github.com/Omveer-07/Watch2gether/releases/tag/v0.5.0).
Compare `Get-FileHash .\Watch2Gether-win-x64.zip` with the checksum, extract
the ZIP and run `Watch2Gether.exe`. The Windows package includes .NET. To update a portable copy,
extract the new ZIP into a fresh folder.

Watch2Gether uses mpv when installed. Otherwise it uses the Windows player.
An H.264 MP4 with AAC audio is a good first test. If Windows can't decode
your file, try mpv. Only the host needs mpv to prepare lower-quality streams.

## Watch a movie

For solo playback, choose **Browse Local Movies**. The app looks in Downloads
and its subfolders. For a room, use the same client version on both PCs.

1. Choose **Host Room**, enter your name and pick **Private LAN** or **Internet**.
2. On the same network, press **K** to copy the LAN code. If discovery fails,
   press **A** for the full LAN invitation. Across networks, press **C** for
   the Internet invitation. **V** shows or hides invitations.
3. Send the invitation privately. Your friend chooses **Join Room**, enters
   a name and pastes the code or invitation. Check who's joining before
   pressing **Y** to approve or **N** to decline.
4. Press **M** to choose a movie. Pick **Original** to skip conversion,
   then **P** to play. Guests follow automatically.

Use the terminal for controls. **Space** pauses or resumes. **Left/Right**
seek ten seconds. Those controls belong to the host during shared playback.
**Up/Down** change local volume by five points. **Q** stops playback on
your PC. If the host stops, playback stops for everyone. A guest can press
**P** to rejoin an active movie. **L** leaves the room. When the host
leaves, the room closes.

A LAN code only works on the local network. If **Internet Invitation**
says **Unavailable**, see the [connection guide](INTERNET.md). For two PCs
on the same network, see the [LAN guide](LAN-TEST.md).

## Update or remove an installed copy

Run the appropriate command in PowerShell with the app closed.

```powershell
# Update
& "$env:LOCALAPPDATA\Programs\Watch2Gether\install.ps1" -Update

# Uninstall
& "$env:LOCALAPPDATA\Programs\Watch2Gether\install.ps1" -Uninstall
```

If an older installer keeps selecting 0.2.0, use the install command above.
Run `where.exe watch2gether` to check which copy your terminal finds.

## Work on the project

Install the .NET 10 SDK on Windows. From the repository root, run
`dotnet build Watch2Gether.slnx -c Release` and `dotnet run --project Client`.

In the source checkout, the [developer guide](docs/development.md) covers the C# projects, playback
timing, tests and packaging. The [connection guide](INTERNET.md) explains
quality settings, bandwidth and the optional relay.
