using Microsoft.AspNetCore.SignalR.Client;
using Spectre.Console;
using Watch2Gether.Client.Models;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.Services;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.UI;

static class RoomScreen
{
    public static async Task<string?> RunAsync(bool hosting, Func<string?> pickMovie)
    {
        AnsiConsole.Clear();
        if (!ServerConnection.Configure())
            return ServerConnection.InvalidAddress;
        AnsiConsole.WriteLine($"Server: {ServerConnection.BaseUrl}");
        var name = AnsiConsole.Ask<string>("Display name?").Trim();
        var code = hosting ? null : AnsiConsole.Ask<string>("Room code?");
        await using var connection = ServerConnection.Create(reconnect: !hosting);

        // SignalR callbacks run in the background. Only the screen loop draws the UI.
        Roster? pending = null;
        Movie? incoming = null;
        PlaybackSync? currentSync = null;
        connection.On<string, string, string>("MovieAvailable", (title, route, token) =>
        {
            currentSync = new PlaybackSync(connection, route, hosting);
            Interlocked.Exchange(ref incoming, new Movie(title, route, token, currentSync));
        });
        connection.On<PlaybackState>("PlaybackChanged", state => currentSync?.Receive(state));
        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string, string, string[]>("RoomUpdated", (roomCode, host, members) =>
        {
            Interlocked.Exchange(ref pending, new Roster(roomCode, host, members));
        });
        connection.On("RoomClosed", () => { ended.TrySetResult("The host left. Room closed."); });
        int reconnecting = 0;
        connection.Reconnecting += _ =>
        {
            Interlocked.Exchange(ref reconnecting, 1);
            return Task.CompletedTask;
        };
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
            long openedSession = 0;
            while (!ended.Task.IsCompleted)
            {
                if (Interlocked.Exchange(ref reconnecting, 0) != 0)
                {
                    AnsiConsole.WriteLine("Connection lost. Rejoining the room...");
                    movie = null;
                    currentSync = null;
                    Interlocked.Exchange(ref incoming, null);
                    using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                    while (connection.State == HubConnectionState.Reconnecting)
                        await Task.Delay(200, recovery.Token);
                    if (connection.State != HubConnectionState.Connected)
                        return "Could not reconnect. Check the server address and join again.";

                    // A restored transport has a new ID. The old ID may still be timing out.
                    do
                    {
                        failure = await connection.InvokeAsync<string?>("JoinRoom", code, name, recovery.Token);
                        if (failure != "That display name is already in use.")
                            break;
                        await Task.Delay(1500, recovery.Token);
                    } while (!ended.Task.IsCompleted);
                    if (failure is not null)
                        return failure;
                    notice = "Reconnected.";
                    redraw = true;
                }
                var update = Interlocked.Exchange(ref pending, null);
                var selection = Interlocked.Exchange(ref incoming, null);
                roster = update ?? roster;
                movie = selection ?? movie;
                if (selection is not null)
                {
                    openedSession = 0;
                    notice = null;
                }
                if (roster is not null && (redraw || update is not null || selection is not null))
                {
                    Draw(roster, name, movie, notice);
                    redraw = false;
                }

                var session = movie?.Sync.Session ?? 0;
                bool autoStart = !hosting && session != 0 && session != openedSession;
                if (!autoStart && !Console.KeyAvailable)
                {
                    await Task.Delay(100);
                    continue;
                }

                var key = autoStart ? ConsoleKey.P : Console.ReadKey(true).Key;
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
                        using var selectionTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                        notice = await connection.InvokeAsync<string?>("SelectMovie", relative, selectionTimeout.Token);
                    }
                    redraw = true;
                }
                if (key == ConsoleKey.P && movie is not null)
                {
                    if (!hosting && session == 0)
                    {
                        notice = "Waiting for the host to start playback.";
                        redraw = true;
                        continue;
                    }
                    openedSession = session;
                    using var stop = new CancellationTokenSource();
                    var playback = MediaPlayerService.PlayAsync(ServerConnection.BaseUrl + movie.Route,
                        movie.Token, stop.Token, movie.Sync);
                    while (!playback.IsCompleted && !ended.Task.IsCompleted && Volatile.Read(ref incoming) is null
                        && Volatile.Read(ref reconnecting) == 0 && (hosting || movie.Sync.Session == session))
                        await Task.Delay(100);
                    if (!playback.IsCompleted)
                        stop.Cancel();
                    notice = await playback;
                    if (hosting && !ended.Task.IsCompleted)
                        await movie.Sync.StopAsync();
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
            AnsiConsole.MarkupLine(name == roster.Host
                ? "[cyan]P[/] Start playback for everyone (Q stops)"
                : "Playback follows the host. [cyan]P[/] Rejoin playback");
        }
        if (notice is not null)
            AnsiConsole.WriteLine(notice);
        AnsiConsole.MarkupLine("[cyan]L[/] Leave Room");
        if (name == roster.Host)
            AnsiConsole.WriteLine("Leaving closes the room for everyone.");
    }
}
