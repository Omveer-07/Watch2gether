# Watch2Gether

Watch2Gether plays local movies on Windows x64. The terminal displays the
menu and controls while mpv opens a separate video window. Host Room,
Join Room and Settings are placeholders.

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

Put a movie directly in Downloads. Use the arrow keys and Enter to choose
**Browse Local Movies**, then select a file. The app skips subfolders.
It supports .mp4, .mkv, .avi, .mov and .webm in any letter case.
Focus the terminal
to use these controls while watching the position, duration and volume.

| Key | Action |
| --- | --- |
| Space | Pause or resume |
| Left / Right | Seek backward or forward 10 seconds |
| Up / Down | Raise or lower volume by 5 |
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
