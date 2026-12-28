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

        bool cloud = ServerConnection.Internet;
        var ticket = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var inbox = hosting && cloud ? new JoinInbox(connection) : null;
        await using var uploader = new HostMediaConnection();
        string? hostKey = null;
        if (cloud && hosting)
            hostKey = Environment.GetEnvironmentVariable("WATCH2GETHER_HOST_KEY")
                ?? AnsiConsole.Prompt(new TextPrompt<string>("Relay host key?").Secret());

        Task<string?> JoinAsync(CancellationToken token) => cloud
            ? connection.InvokeAsync<string?>("RequestJoin", code, name, ticket, token)
            : connection.InvokeAsync<string?>("JoinRoom", code, name, token);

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
        connection.On("Expired", () => { ended.TrySetResult("Room expired."); });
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
            if (cloud && !hosting) AnsiConsole.WriteLine("Waiting for host approval...");
            using var admission = new CancellationTokenSource(TimeSpan.FromSeconds(cloud ? 55 : 10));
            var failure = hosting
                ? cloud
                    ? await connection.InvokeAsync<string?>("CreateInternetRoom", name, hostKey, admission.Token)
                    : await connection.InvokeAsync<string?>("HostRoom", name, admission.Token)
                : await JoinAsync(admission.Token);
            if (failure is not null)
                return failure;

            Roster? roster = null;
            Movie? movie = null;
            string? notice = null;
            bool redraw = true;
            long openedSession = 0;
            string? shownPrompt = null;
            string? shownStatus = null;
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
                        failure = await JoinAsync(recovery.Token);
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
                var prompt = inbox?.Prompt;
                if (prompt != shownPrompt || uploader.Status != shownStatus) redraw = true;
                if (roster is not null && (redraw || update is not null || selection is not null))
                {
                    Draw(roster, name, movie, notice);
                    shownStatus = uploader.Status;
                    shownPrompt = prompt;
                    if (shownStatus != null) AnsiConsole.WriteLine(shownStatus);
                    if (shownPrompt != null) AnsiConsole.WriteLine(shownPrompt);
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
                if (inbox != null && await inbox.HandleAsync(key)) continue;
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
                        using var selectionTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                        if (cloud)
                        {
                            try { await uploader.SelectAsync(connection, path, selectionTimeout.Token); }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.AspNetCore.SignalR.HubException)
                            {
                                notice = $"Cannot share movie. {ex.Message}";
                            }
                        }
                        else
                        {
                            var relative = Path.GetRelativePath(MovieDiscovery.GetDownloadsFolder(), path);
                            notice = await connection.InvokeAsync<string?>("SelectMovie", relative, selectionTimeout.Token);
                        }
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
                    // The internet host plays directly from disk to avoid a redundant round trip.
                    bool localHost = cloud && hosting;
                    var playback = MediaPlayerService.PlayAsync(
                        localHost ? uploader.LocalPath! : ServerConnection.BaseUrl + movie.Route,
                        localHost ? null : movie.Token, stop.Token, movie.Sync, inbox);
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
