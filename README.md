# Watch2Gether

Watch2Gether plays local movies on Windows x64. The terminal displays the
menu and controls while mpv opens a separate video window. Settings
is a placeholder.

## Install on Windows x64

1. Copy the published `Watch2Gether.exe` into a folder of your choice.
   The executable includes the .NET runtime. No SDK is required to run it.
2. Install [mpv for Windows](https://mpv.io/installation/) separately.
   Use a build with JSON IPC support. Testing used mpv 0.42.0.
3. Add the folder containing `mpv.exe` to your user PATH. Reopen PowerShell
   and verify that `mpv --version` prints the version.
4. Open PowerShell in the folder containing Watch2Gether and run
   `.\Watch2Gether.exe`. Use an interactive terminal with keyboard input.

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
| Up / Down | Raise or lower volume by 5, within 0–100, in either window |
| Q | Stop and return to the main menu |

The menu also returns when playback ends or you close the video window.
Each movie uses a separate Windows named pipe for mpv JSON IPC.

If a movie fails to open, verify it still exists and try playing it directly
with mpv. If the terminal loses contact with mpv, return to the menu and
select the movie again to start a fresh session.

## Build from source

Install the .NET 10 SDK. In the project directory, run `dotnet run` for
development or publish the single Windows executable with PowerShell.

```powershell
dotnet publish -c Release -r win-x64 -p:PublishProfile=Windows
.\artifacts\win-x64\Watch2Gether.exe
```

## Try rooms on localhost

Start `dotnet run --project Server` and open two more terminals in the
project folder. Run `dotnet run` in each.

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

These estimates use the shared system clock on localhost. After a lost
connection, rejoin using the code if the host is still connected.

### Streaming scope

Run the server and host on the same trusted Windows machine under the same
account. The server reads its own Downloads folder and listens on loopback
only. This setup does not support clients on other computers. Keep the
server on loopback because it uses local HTTP and has no user accounts.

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
2. In the second terminal, run `dotnet run` and choose **Test Server Connection**.
3. Check for `Pong` and match the connection ID with the server's connect
   and disconnect logs. Press any key to return to the menu. Press Ctrl+C in the first terminal
   to stop the server.

The server listens only on this computer at `http://127.0.0.1:5178`.
The client connects to `/watch` and calls `Ping`. For a command-line check,
`dotnet run -- --check-server` exits with code 0 on success or 1 on failure.
The check sends no movie paths, playback state or media.
