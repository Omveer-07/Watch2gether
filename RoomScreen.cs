using Microsoft.AspNetCore.SignalR.Client;
using Spectre.Console;

static class RoomScreen
{
    private record Roster(string Code, string Host, string[] Members);
    private record Movie(string Name, string Route, string Token);

    public static async Task<string?> RunAsync(bool hosting, Func<string?> pickMovie)
    {
        AnsiConsole.Clear();
        var name = AnsiConsole.Ask<string>("Display name?").Trim();
        var code = hosting ? null : AnsiConsole.Ask<string>("Room code?");
        await using var connection = ServerConnection.Create();

        // SignalR callbacks run in the background. Only the screen loop draws the UI.
        Roster? pending = null;
        Movie? incoming = null;
        connection.On<string, string, string>("MovieAvailable", (title, route, token) =>
        {
            Interlocked.Exchange(ref incoming, new Movie(title, route, token));
        });
        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string, string, string[]>("RoomUpdated", (roomCode, host, members) =>
        {
            Interlocked.Exchange(ref pending, new Roster(roomCode, host, members));
        });
        connection.On("RoomClosed", () => { ended.TrySetResult("The host left. Room closed."); });
        connection.Closed += _ =>
        {
            ended.TrySetResult("Disconnected from the server.");
            return Task.CompletedTask;
        };

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await connection.StartAsync(timeout.Token);
            var failure = hosting
                ? await connection.InvokeAsync<string?>("HostRoom", name, timeout.Token)
                : await connection.InvokeAsync<string?>("JoinRoom", code, name, timeout.Token);
            if (failure is not null)
                return failure;

            Roster? roster = null;
            Movie? movie = null;
            string? notice = null;
            bool redraw = true;
            while (!ended.Task.IsCompleted)
            {
                var update = Interlocked.Exchange(ref pending, null);
                var selection = Interlocked.Exchange(ref incoming, null);
                roster = update ?? roster;
                movie = selection ?? movie;
                if (roster is not null && (redraw || update is not null || selection is not null))
                {
                    Draw(roster, name, movie, notice);
                    redraw = false;
                }

                if (!Console.KeyAvailable)
                {
                    await Task.Delay(100);
                    continue;
                }

                var key = Console.ReadKey(true).Key;
                if (key == ConsoleKey.L)
                {
                    using var leaveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await connection.InvokeAsync("LeaveRoom", leaveTimeout.Token);
                    return null;
                }
                if (key == ConsoleKey.M && hosting)
                {
                    var path = pickMovie();
                    notice = null;
                    if (path is not null && !ended.Task.IsCompleted)
                    {
                        var relative = Path.GetRelativePath(MovieDiscovery.GetDownloadsFolder(), path);
                        notice = await connection.InvokeAsync<string?>("SelectMovie", relative);
                    }
                    redraw = true;
                }
                if (key == ConsoleKey.P && movie is not null)
                {
                    using var stop = new CancellationTokenSource();
                    var playback = MediaPlayerService.PlayAsync(ServerConnection.BaseUrl + movie.Route,
                        movie.Token, stop.Token);
                    while (!playback.IsCompleted && !ended.Task.IsCompleted && Volatile.Read(ref incoming) is null)
                        await Task.Delay(100);
                    if (!playback.IsCompleted)
                        stop.Cancel();
                    notice = await playback;
                    redraw = true;
                }
            }
            return await ended.Task;
        }
        catch (OperationCanceledException)
        {
            return "Room request timed out.";
        }
        catch (Exception error)
        {
            return $"Room connection failed. {error.Message}";
        }
    }

    private static void Draw(Roster roster, string name, Movie? movie, string? notice)
    {
        AnsiConsole.Clear();
        AnsiConsole.MarkupLineInterpolated($"Room code: [bold cyan]{roster.Code}[/]");
        AnsiConsole.WriteLine($"Host: {roster.Host}");
        AnsiConsole.WriteLine($"Participants ({roster.Members.Length})");
        foreach (var member in roster.Members)
            AnsiConsole.WriteLine($"  {member}{(member == name ? " (you)" : "")}");

        if (name == roster.Host)
            AnsiConsole.MarkupLine("[cyan]M[/] Select a movie to share");
        if (movie is not null)
        {
            AnsiConsole.WriteLine($"Movie: {movie.Name}");
            AnsiConsole.MarkupLine("[cyan]P[/] Play stream (Q returns to room)");
        }
        if (notice is not null)
            AnsiConsole.WriteLine(notice);
        AnsiConsole.MarkupLine("[cyan]L[/] Leave Room");
        if (name == roster.Host)
            AnsiConsole.WriteLine("Leaving closes the room for everyone.");
    }
}
