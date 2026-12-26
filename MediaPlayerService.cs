using System.ComponentModel;
using System.Diagnostics;

static class MediaPlayerService
{
    // A null result means playback finished without an error.
    public static string? Play(string moviePath)
    {
        if (!File.Exists(moviePath))
        {
            return "The selected movie is missing or inaccessible. Browse Downloads again.";
        }

        var startInfo = new ProcessStartInfo("mpv")
        {
            UseShellExecute = false,
            ArgumentList = { "--no-terminal", "--no-idle", "--keep-open=no", "--", moviePath }
        };

        try
        {
            using var player = Process.Start(startInfo);
            if (player is null)
            {
                return "Could not start mpv.";
            }

            player.WaitForExit();
            return player.ExitCode switch
            {
                0 => null,
                2 => "mpv could not open the movie. Check that the file is readable and valid.",
                _ => $"Playback failed (mpv exit code {player.ExitCode})."
            };
        }
        catch (Win32Exception error) when (error.NativeErrorCode is 2 or 3)
        {
            return "mpv was not found. Install mpv or add it to PATH and restart the terminal.";
        }
        catch (Win32Exception error)
        {
            return $"Could not run mpv. {error.Message}";
        }
    }
}
