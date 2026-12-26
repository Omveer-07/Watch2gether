# Watch2Gether

A terminal-based media player built with C# and Spectre.Console.

## Run the starter

Install the .NET 10 SDK and run `dotnet run` from this directory.
The first run restores packages from NuGet. Use the arrow keys to move
and Enter to select. Host Room, Join Room and Settings are placeholders.
Press any key to return to the menu or select Exit to quit.

## Level 1

Browse Local Movies lists videos directly in Downloads, skipping subfolders.
It supports .mp4, .mkv, .avi, .mov and .webm in any letter case.
Install mpv and check that `mpv --version` works in your terminal.
Select a movie to open it in mpv. Use Space in the player to pause or
resume. Press Q to quit. The main menu returns when playback ends or
you close the player.
