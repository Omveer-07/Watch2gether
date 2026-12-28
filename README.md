# Watch2Gether

Watch2Gether plays local movies on Windows x64. The terminal displays the
menu and controls while mpv opens a separate video window. Settings selects local, LAN or internet rooms. The local 0.3.0 candidate
adds a private [internet relay](INTERNET.md). It requires a configured HTTPS
origin. The public 0.2.0 release contains local and LAN functionality only.

## Install on Windows x64

### Command line

Open a regular PowerShell window. This one command downloads and runs the
installer from the [latest release](https://github.com/Omveer-07/Watch2gether/releases/latest).
Only run it if you trust this repository. You can also download and review
`install.ps1` from the release first.

```powershell
& ([scriptblock]::Create((Invoke-RestMethod 'https://github.com/Omveer-07/Watch2gether/releases/latest/download/install.ps1')))
```

The installer checks the ZIP against its SHA-256 file and the GitHub asset
digest when present. These checks catch corruption, not a compromised
release account. It installs under `%LOCALAPPDATA%\Programs\Watch2Gether`
and adds that directory to your user PATH. Watch2Gether includes .NET and installs without administrator rights.

Playback uses a separate mpv installation. The installer checks PATH,
WinGet links and standard MPV Player and mpv folders under Program Files
and LocalAppData\Programs. If missing, it asks before running
`winget install --id shinchiro.mpv --exact --source winget`.
WinGet may request elevation. Decline or skip this step to use the server
without playback. If WinGet is unavailable, install Windows App Installer
or install mpv separately. Run `watch2gether --find-mpv` to check detection.

In the same PowerShell session or a newly opened CMD or PowerShell window,
run `watch2gether --version`, then `watch2gether`. Run `Watch2Gether.Server.exe`
to host rooms. Restart any open terminal apps if PATH has not refreshed.

Close the client, server and mpv before updating or removing them. Run
these commands from outside the install directory in PowerShell.

```powershell
# Update to the latest stable release
& ([scriptblock]::Create((Invoke-RestMethod 'https://github.com/Omveer-07/Watch2gether/releases/latest/download/install.ps1'))) -Update

# Uninstall locally, even when offline
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "$env:LOCALAPPDATA\Programs\Watch2Gether\install.ps1" -Uninstall
```

Updates replace the managed app directory. Keep personal files elsewhere.
Uninstall leaves external mpv and your Downloads folder untouched.

### Portable ZIP

1. Extract **Watch2Gether-win-x64.zip** using **Extract All**.
2. For playback install mpv separately using the WinGet command above.
3. Open Watch2Gether.exe. Watch2Gether.Server.exe hosts rooms without mpv.
4. See [START-HERE.txt](START-HERE.txt) for portable room and LAN commands.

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

The scan checks filenames only. For example, a TypeScript file ending in
`.ts` can appear alongside MPEG transport streams. Playback depends on
the file contents and your mpv build.

Focus the terminal
to use these controls while watching the position, duration and volume.

| Key | Action |
| --- | --- |
| Space | Pause or resume |
| Left / Right | Seek backward or forward 10 seconds |
| Up / Down | Raise or lower volume by 5, within 0ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬ÃƒÂ¢Ã¢â€šÂ¬Ã…â€œ100, in either window |
| Q | Stop and return to the main menu |

The menu also returns when playback ends or you close the video window.
Each movie uses a separate Windows named pipe for mpv JSON IPC.

If a movie fails to open, verify it still exists and try playing it directly
with mpv. If the terminal loses contact with mpv, return to the menu and
select the movie again to start a fresh session.

## Project layout

Open `Watch2Gether.slnx` with the .NET 10 SDK. It contains two projects.

| Directory | Purpose |
| --- | --- |
| `Client/Services` | mpv process management and JSON IPC |
| `Client/Models` | Room roster and movie data |
| `Client/UI` | Room screen and playback controls |
| `Client/Networking` | SignalR connection and playback synchronization |
| `Server/Endpoints` | Authorized HTTP range streaming |
| `Server/Hubs` | SignalR room commands |
| `Server/Services` | Room membership, stream access and playback state |
| `Shared/` | Movie discovery, LAN addresses and the playback state model |
| `scripts/` | Windows packaging and connection tests |

Both project files link the same C# sources in `Shared/`. Each application
builds independently and communicates with the other through HTTP and SignalR.

## Build and test from source

Run these commands in PowerShell at the repository root. Use the .NET 10
SDK and install mpv for development playback.

```powershell
dotnet build Watch2Gether.slnx -c Release
.\scripts\Test-Connection.ps1
dotnet run --project Client
```

The Windows test starts its own loopback server on a temporary port, checks
the HTTP greeting and SignalR Ping/Pong, then shuts down that server.
GitHub Actions runs the test for both built and published binaries.

## Publish Windows executables

```powershell
dotnet publish Client/Watch2Gether.Client.csproj -c Release -r win-x64 -p:PublishProfile=Windows
dotnet publish Server/Watch2Gether.Server.csproj -c Release -r win-x64 -p:PublishProfile=Windows
.\scripts\Test-Connection.ps1 -ClientDirectory .\artifacts\win-x64 -ServerDirectory .\artifacts\server-win-x64
.\artifacts\win-x64\Watch2Gether.exe
```

To assemble a versioned portable package, use 64-bit PowerShell on Windows
with internet access. The ZIP excludes the external player. See [third-party notices](THIRD-PARTY-NOTICES.txt).

```powershell
.\scripts\Package-Windows.ps1 -Version 0.3.0
.\scripts\Test-Installer.ps1
```

For a local installation before a public release, keep the checksum next to
the ZIP and run `.\install.ps1 -PackagePath .\artifacts\Watch2Gether-win-x64.zip`.
The test script uses a temporary installation and briefly adds it to user PATH.

### Release process and WinGet

Run **Actions > Package Windows CLI** with a version such as `0.3.0`. By
default the workflow only uploads build artifacts. On master, selecting
the draft option also creates an unpublished GitHub Release with tag
`v0.3.0`, the ZIP, its checksum, install.ps1, THIRD-PARTY-NOTICES.txt
the Linux server archive and its checksum, and SHA256SUMS.txt. Confirm the tag matches the build, verify the hashes
and check that the ZIP excludes external player binaries before publishing.


### WinGet submission

The proposed command is `winget install Omveer.Watch2Gether`. It becomes
available after Microsoft accepts and indexes the package. Until then use
the PowerShell installer above. Choose one installation method to avoid
duplicate commands on PATH.

WinGet uses its portable links directory for `watch2gether` and
`watch2gether-server` and resolves `shinchiro.mpv` as a package dependency.
It extracts the ZIP directly without executing install.ps1.

The packager generates three manifests under
`artifacts/winget/manifests/o/Omveer/Watch2Gether/<version>`.
Use the published ZIP when regenerating a released version, since rebuilds
can change the SHA-256. See [submission notes](winget/SUBMISSION.md).

## Internet rooms

See [INTERNET.md](INTERNET.md) for participant instructions, security limits,
two-network verification, and deployment. The source deployment files are in
`deployment/`. Leave the server in its default mode for local and LAN rooms.
Only the relay operator needs to deploy a server. Clients initiate outbound
connections and the host plays its file locally.

## Try rooms on localhost

Start `dotnet run --project Server` and open two more terminals in the
repository root. Run `dotnet run --project Client` in each.

1. Select **Host Room**, enter a display name and note the six-character code.
2. Select **Join Room** in the second client. Enter a different name and
   the code. Both screens show the host and update the participant list.
3. On the host, press **M** and choose a movie you are authorized to share
   from Downloads. Everyone in the room sees its filename, including late joiners.
4. Press **P** on the host to play the HTTP stream. Guest players start
   automatically, including when someone joins during playback.
5. Press **L** to leave. The room closes when the host leaves or disconnects.

Rooms exist in server memory until closed or the server stops. Codes are
case-insensitive. Anyone with the code can join while the room is open.
Keep the code private.

### Shared playback

| Key in the terminal | Host | Guest |
| --- | --- | --- |
| Space | Pause or resume everyone | Follows host |
| Left / Right | Seek backward or forward 10 seconds | Follows host |
| Up / Down | Adjust local volume | Adjust local volume |
| Q | Stop playback for everyone | Return to room locally |
| P in the room | Start playback | Rejoin the current playback |

The host reports mpv changes and refreshes the playback position every
two seconds. The server timestamps each accepted update and keeps the latest
state for late joiners. Guests check their position about four times a
second and seek when drift exceeds half a second during playback or a tenth
of a second while paused. Host buffering holds guest playback. A buffering
guest catches up when ready without pausing the rest of the room.

For late joiners the server projects the position to the time it sends
the update. Guests measure elapsed time from receipt on their own clock.
This avoids clock offsets between PCs. It does not compensate for network latency.

### Streaming scope

Run the server and host on the same trusted Windows machine under the same
account. Only a loopback connection can host. The server reads its own
Downloads folder. LAN guests can join using the instructions below.

SignalR delivers the media route and a separate bearer credential to each
member. mpv sends the credential in an HTTP header. The server checks it
for every request to `/media/{movieId}` and streams the selected file from
disk with HTTP byte ranges. A URL alone does not grant access.

The server holds the selected file open for reading on Windows. Selecting
another movie stops the previous stream. Leaving, disconnecting or closing
the room revokes access, including outstanding transfers. Already delivered
bytes cannot be recalled.

## Check the local SignalR server

Local playback works without a server. To test communication, open two
PowerShell terminals in the project directory with the .NET 10 SDK installed.

1. Start the server with `dotnet run --project Server`.
2. In the second terminal, run `dotnet run --project Client` and choose **Test Server Connection**.
3. Check for `Pong` and match the connection ID with the server's connect
   and disconnect logs. Press any key to return to the menu. Press Ctrl+C in the first terminal
   to stop the server.

The default address is `http://127.0.0.1:5178`. LAN mode is opt-in.
The client connects to `/watch` and calls `Ping`. For a command-line check,
`dotnet run --project Client -- --check-server` exits with code 0 on success or 1 on failure.
The check sends no movie paths, playback state or media.

## Test on two Windows PCs over a trusted LAN

See [LAN verification and portable test commands](LAN-TEST.md) for the local results and the remaining physical checks.

Use the same private Wi-Fi or Ethernet subnet. Do not use public Wi-Fi,
forward router ports or expose this server to the internet. HTTP is
unencrypted, including room codes, bearer credentials and media. Keep the
room code private and share only authorized files. For portable copies,
replace the server and client `dotnet run` commands below with the EXE
commands in START-HERE.txt. Source builds use the .NET 10 SDK.

### 1. Start the server on the host PC

```powershell
Get-NetConnectionProfile | Format-Table InterfaceAlias, NetworkCategory
$env:WATCH2GETHER_LAN = 'auto'
$env:WATCH2GETHER_PORT = '5178'
dotnet run --project Server -c Release
```

Check the printed **Guest address** against `ipconfig`. Auto detection
prefers an active private IPv4 address with a gateway. If a VPN or virtual
adapter wins, stop with Ctrl+C, set `$env:WATCH2GETHER_LAN` to the actual
Wi-Fi or Ethernet IPv4 address and restart. The server binds loopback and
that single address. Use the selected port in all commands below.

### 2. Allow only trusted inbound connections

On the host, use a **Private** Windows profile only on a network you trust.
If Windows shows Public, check Settings > Network & internet > Wi-Fi or
Ethernet > network properties before proceeding. Do not enable public access.
In a separate **Administrator PowerShell** run this once, replacing the
example IP with the printed guest IP. For just one guest, replace
`LocalSubnet` with that guest PC's IPv4 address.

```powershell
New-NetFirewallRule -Name 'Watch2Gether-LAN' -DisplayName 'Watch2Gether LAN' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5178 -LocalAddress 192.168.1.9 -Profile Private -RemoteAddress LocalSubnet
```

Keep Windows Firewall enabled. The rule is scoped by port, address and
profile. Remove it after testing. See [Microsoft's firewall rule reference](https://learn.microsoft.com/en-us/powershell/module/netsecurity/new-netfirewallrule).

### 3. Start the host client in another terminal on the host PC

```powershell
$env:WATCH2GETHER_SERVER = 'http://127.0.0.1:5178'
dotnet run --project Client -c Release
```

Choose **Host Room**, enter a name and note the code. Press **M** to
select an authorized movie. Leave this terminal and the server running.

### 4. Check the guest PC

Replace the example IP with the printed guest IP. Use the base address
without `/watch`. Run all commands in the same guest PowerShell window.

```powershell
$ip = '192.168.1.9'
$env:WATCH2GETHER_SERVER = "http://${ip}:5178"
Test-NetConnection -ComputerName $ip -Port 5178
Invoke-RestMethod $env:WATCH2GETHER_SERVER
dotnet run --project Client -c Release -- --check-server
dotnet run --project Client -c Release
```

Expect `TcpTestSucceeded : True`, the server greeting, then `Received Pong.`.
For the published client use `.\Watch2Gether.exe --check-server` and
`.\Watch2Gether.exe` in its folder after setting the same variable.

1. Choose **Join Room** with a distinct name and the code. Both PCs should list both names.
2. Press **P** on the host. Check that the guest plays without a local copy.
   Pause and seek on the host. Compare positions and change only guest volume.
3. On the guest press **Q**, then **P** to rejoin playback. Briefly disconnect
   guest Wi-Fi for about 25 seconds, then restore it. Verify the guest rejoins
   the same room and resumes with the host. If retries expire, join manually.
4. Press **Q**, then **L** on the host. Verify the guest stops and the code
   no longer works. Stop the server with Ctrl+C.

If TCP fails, check the selected adapter, firewall profile, current DHCP
address and router client isolation. Guest Wi-Fi often separates devices.
The connection check times out after 10 seconds. SignalR uses a 20-second
silence timeout. The source client retries with delays of 0, 2, 5, 10, 10 and 10 seconds, then requests
fresh room membership and media credentials. Recovery is bounded to 45
seconds. Initial failures require a manual retry. A disconnected host closes
the room and a server restart clears all rooms.

### 5. Clean up

In Administrator PowerShell on the host run
`Remove-NetFirewallRule -Name 'Watch2Gether-LAN'`. Close the test terminals
to discard the session-only environment variables. New terminals default
to loopback. If you changed the Windows network profile, restore it as needed.
