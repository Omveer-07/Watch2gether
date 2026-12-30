using System.ComponentModel;
using System.Diagnostics;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.UI;

namespace Watch2Gether.Client.Services;

static class MediaPlayerService
{
    public static string? FindPlayer()
    {
        // WinGet may have installed mpv after this terminal inherited PATH.
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folders = new List<string>();
        foreach (var scope in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            var path = Environment.GetEnvironmentVariable("PATH", scope) ?? "";
            folders.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        }

        folders.Add(Path.Combine(local, "Microsoft", "WinGet", "Links"));
        folders.Add(Path.Combine(local, "Programs", "MPV Player"));
        folders.Add(Path.Combine(local, "Programs", "mpv"));
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MPV Player"));
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "mpv"));

        foreach (var entry in folders)
        {
            var folder = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(folder))
                continue;
            var player = Path.Combine(folder, "mpv.exe");
            if (File.Exists(player))
                return player;
        }
        return null;
    }

    // A null result means playback finished without an error.
    public static async Task<string?> PlayAsync(string moviePath, string? bearer = null,
        CancellationToken cancellation = default, PlaybackSync? sync = null, JoinInbox? inbox = null)
    {
        bool stream = sync != null && moviePath.StartsWith("http://127.0.0.1:", StringComparison.Ordinal);
        if (!stream && bearer is null && !File.Exists(moviePath))
        {
            return "The selected movie is missing or inaccessible. Browse Downloads again.";
        }

        var executable = FindPlayer();
        if (executable is null || Environment.GetEnvironmentVariable("WATCH2GETHER_PLAYER") == "windows")
            return await WindowsPlayer.PlayAsync(moviePath, sync, inbox, cancellation);

        var pipeName = $"watch2gether-{Guid.NewGuid():N}";
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            ArgumentList =
            {
                "--no-terminal", "--keep-open=no",
                // Match the terminal controls when the mpv window has keyboard focus.
                "--volume-max=100",
                "--input-commands-append=keybind UP \"add volume 5\"",
                "--input-commands-append=keybind DOWN \"add volume -5\"",
                $@"--input-ipc-server=\\.\pipe\{pipeName}"
            }
        };

        if (bearer is null && !stream)
        {
            startInfo.ArgumentList.Add("--no-idle");
            startInfo.ArgumentList.Add("--");
            startInfo.ArgumentList.Add(moviePath);
        }
        else
        {
            startInfo.ArgumentList.Add("--idle=once");
            startInfo.ArgumentList.Add("--tls-verify=yes");
            startInfo.ArgumentList.Add("--no-access-references");
            startInfo.ArgumentList.Add("--no-ytdl");
            startInfo.ArgumentList.Add("--network-timeout=30");
            startInfo.ArgumentList.Add("--cache=yes");
            startInfo.ArgumentList.Add("--cache-secs=12");
            startInfo.ArgumentList.Add("--cache-pause-wait=2");
            startInfo.ArgumentList.Add("--demuxer-max-bytes=32MiB");
            if (sync is { Hosting: false })
            {
                startInfo.ArgumentList.Add("--pause");
                startInfo.ArgumentList.Add("--no-osc");
                startInfo.ArgumentList.Add("--no-input-default-bindings");
                startInfo.ArgumentList.Add("--input-commands-append=keybind q quit");
            }
        }

        try
        {
            using var player = Process.Start(startInfo);
            if (player is null)
            {
                return "Could not start mpv.";
            }

            try
            {
                var error = await ControlPlayerAsync(player, pipeName, moviePath, bearer, cancellation, sync, inbox);
                return error ?? (player.ExitCode switch
                {
                    0 => null,
                    2 => "mpv could not open the movie. Check that the file is readable and valid.",
                    _ => $"Playback failed (mpv exit code {player.ExitCode})."
                });
            }
            finally
            {
                if (!player.HasExited)
                {
                    player.Kill();
                    await player.WaitForExitAsync();
                }
            }
        }
        catch (Win32Exception error) when (error.NativeErrorCode is 2 or 3)
        {
            return "Could not find mpv. Check your external mpv installation.";
        }
        catch (Win32Exception error)
        {
            return $"Could not run mpv. {error.Message}";
        }
        catch (Exception error)
        {
            return $"Unexpected playback error. {error.Message}";
        }
    }

    private static async Task<string?> ControlPlayerAsync(Process player, string pipeName,
        string moviePath, string? bearer, CancellationToken cancellation, PlaybackSync? sync, JoinInbox? inbox)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using var ipc = new MpvIpc(pipeName);
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            session.Cancel();
        }

        void OnExit(object? sender, EventArgs args) => session.Cancel();

        try
        {
            Console.CancelKeyPress += Cancel;
            player.Exited += OnExit;
            player.EnableRaisingEvents = true;
            await ipc.ConnectAsync(session.Token);
            if (bearer is not null || (sync != null && moviePath.StartsWith("http://127.0.0.1:")))
            {
                // Keep credentials out of process arguments and URLs.
                if (bearer != null)
                    await ipc.SendAsync(session.Token, "set_property", "http-header-fields",
                        new[] { $"Authorization: Bearer {bearer}" });
                await ipc.SendAsync(session.Token, "loadfile", moviePath);
            }
            await PlaybackControls.RunAsync(ipc, session.Token, sync, inbox);
            return await ExitedAsync(player) ? null : "mpv did not stop in time.";
        }
        catch (Exception error) when (error is IOException or TimeoutException or MpvCommandException or
            OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // Normal playback also closes the pipe, sometimes just before the process exits.
            if (cancellation.IsCancellationRequested)
                return "Stream ended.";
            if (await ExitedAsync(player))
            {
                return null;
            }
            return session.IsCancellationRequested
                ? "Playback cancelled."
                : $"Lost contact with mpv. {error.Message}";
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
            player.Exited -= OnExit;
        }
    }

    private static async Task<bool> ExitedAsync(Process player)
    {
        var exit = player.WaitForExitAsync();
        await Task.WhenAny(exit, Task.Delay(1500));
        return player.HasExited;
    }
}
