using Watch2Gether.Client.Networking.Peer;
using Microsoft.AspNetCore.SignalR.Client;
using Spectre.Console;
using Watch2Gether.Client.Models;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.Services;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.UI;

static class RoomScreen
{
    public static async Task<string?> RunAsync(bool hosting, Func<string?> pickMovie, bool direct)
    {
        try
        {
            AnsiConsole.Clear();
            if (!direct && !ServerConnection.Configure()) return ServerConnection.InvalidAddress;
            var name = AnsiConsole.Ask<string>("Enter your name").Trim();
            var code = hosting ? null : AnsiConsole.Ask<string>(
                direct ? "Enter LAN code or invitation" : "Room code?").Trim();

            if (!direct)
                return await EnterAsync(hosting, pickMovie, name, code, null, null);

            if (hosting)
            {
                var scope = AnsiConsole.Prompt(new SelectionPrompt<string>()
                    .Title("Host Room")
                    .AddChoices("Private LAN", "Internet", "Back"));
                if (scope == "Back") return null;
                AnsiConsole.WriteLine("Starting an encrypted room...");
                await using var service = await PeerHost.StartAsync(scope == "Internet");
                return await EnterAsync(true, pickMovie, name, null, service.Local, service);
            }

            PeerAddress? peer;
            if (PeerAddress.ValidCode(code!.ToUpperInvariant()))
            {
                code = code.ToUpperInvariant();
                peer = await Discovery.FindAsync(code);
                if (peer == null)
                    return "Room not found on this LAN. Across networks ask the host to choose Internet and press C. On Wi-Fi try the full LAN invitation.";
            }
            else if (!PeerAddress.Parse(code, out code, out peer))
                return "Invalid invitation. Paste the full W2G1 string or an eight-character LAN code.";
            return await EnterAsync(false, pickMovie, name, code, peer, null);
        }
        catch (Exception ex)
        {
            return $"Cannot open room. {ex.Message}";
        }
    }

    private static async Task<string?> EnterAsync(bool hosting, Func<string?> pickMovie,
        string name, string? code, PeerAddress? peer, PeerHost? service)
    {
        AnsiConsole.WriteLine(peer == null ? $"Connecting to {ServerConnection.BaseUrl}" : "Connecting...");
        await using var connection = peer?.Connect(!hosting) ?? ServerConnection.Create(reconnect: !hosting);
        await using var clock = new RoomClock(connection);
        bool cloud = peer != null || ServerConnection.Internet;
        var ticket = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var inbox = hosting && cloud ? new JoinInbox(connection) : null;
        using var videos = new RoomVideo();
        await using var uploader = new HostMediaConnection();
        string? hostKey = null;
        if (cloud && hosting)
            hostKey = service?.HostKey ?? Environment.GetEnvironmentVariable("WATCH2GETHER_HOST_KEY")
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
            currentSync = new PlaybackSync(connection, route, hosting, clock);
            Interlocked.Exchange(ref incoming, new Movie(title, route, token, currentSync));
        });
        connection.On<string>("DataSaverAvailable", route => currentSync?.OfferSaver(route));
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
            await clock.StartAsync();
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
            var invitations = service == null ? null : new HostInvitations(service);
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
                var status = service?.Status ?? uploader.Status;
                if (prompt != shownPrompt || status != shownStatus) redraw = true;
                if (roster is not null && (redraw || update is not null || selection is not null))
                {
                    service?.Announce(roster.Code);
                    Draw(roster, name, movie, notice, peer != null, invitations);
                    shownStatus = status;
                    shownPrompt = prompt;
                    if (!string.IsNullOrEmpty(shownStatus)) AnsiConsole.WriteLine(shownStatus);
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
                if (invitations != null && roster != null && invitations.Handle(key, roster.Code, out var message))
                {
                    notice = message;
                    redraw = true;
                    continue;
                }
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
                        using var selectionTimeout = new CancellationTokenSource();
                        if (!cloud) selectionTimeout.CancelAfter(TimeSpan.FromSeconds(20));
                        if (cloud)
                        {
                            try
                            {
                                var quality = QualityMenu.Choose(roster!.Members.Length - 1, out var adaptive);
                                string? saver = null;
                                using var candidate = new RoomVideo();
                                if (quality != null)
                                {
                                    AnsiConsole.WriteLine($"Preparing {quality.Name} once for all guests. Esc cancels.");
                                    using var cancel = new CancellationTokenSource();
                                    async Task<string> PrepareAsync(string original)
                                    {
                                        var main = await candidate.PrepareAsync(original, quality, cancel.Token);
                                        if (adaptive && service != null && quality != Quality.Profiles[0])
                                        {
                                            AnsiConsole.WriteLine("Preparing Data Saver for slower guests...");
                                            saver = await candidate.PrepareAsync(original, Quality.Profiles[0], cancel.Token);
                                        }
                                        return main;
                                    }
                                    var ready = PrepareAsync(path);
                                    while (!ready.IsCompleted)
                                    {
                                        if (ended.Task.IsCompleted || Volatile.Read(ref reconnecting) != 0) cancel.Cancel();
                                        var request = inbox?.Prompt;
                                        if (request != shownPrompt && request != null) AnsiConsole.WriteLine(request);
                                        shownPrompt = request;
                                        if (Console.KeyAvailable)
                                        {
                                            var pressed = Console.ReadKey(true).Key;
                                            if (pressed == ConsoleKey.Escape) cancel.Cancel();
                                            else if (inbox != null) await inbox.HandleAsync(pressed);
                                        }
                                        await Task.WhenAny(ready, Task.Delay(150));
                                    }
                                    path = await ready;
                                }
                                selectionTimeout.CancelAfter(TimeSpan.FromSeconds(20));
                                if (service != null) await service.SelectAsync(roster.Code, path, saver);
                                else await uploader.SelectAsync(connection, path, selectionTimeout.Token);
                                videos.ReplaceWith(candidate);
                            }
                            catch (OperationCanceledException) { notice = "Preparation cancelled or timed out."; }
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
                    // Guests use a loopback URL so neither player needs remote credentials.
                    await using var bridge = !hosting || !cloud
                        ? await PlayerBridge.StartAsync(ServerConnection.BaseUrl, peer, movie, stop.Token)
                        : null;
                    var source = bridge?.Url ?? (cloud ? service?.MoviePath ?? uploader.LocalPath!
                        : ServerConnection.BaseUrl + movie.Route);
                    movie.Sync.ObserveBuffering(false);
                    var playback = MediaPlayerService.PlayAsync(source, null,
                        stop.Token, movie.Sync, inbox);
                    while (!playback.IsCompleted && !ended.Task.IsCompleted && Volatile.Read(ref incoming) is null
                        && Volatile.Read(ref reconnecting) == 0 && (hosting || movie.Sync.Session == session))
                    {
                        if (movie.Sync.ShouldSwitch())
                        {
                            movie.Sync.SwitchToSaver();
                            openedSession = 0;
                            break;
                        }
                        await Task.Delay(100);
                    }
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
            return peer == null ? "Room request timed out." : "Peer timed out. Check the invitation, firewall and NAT. CGNAT can block direct connections.";
        }
        catch (Exception error)
        {
            return peer == null ? $"Room connection failed. {error.Message}" :
                $"Direct connection failed. {error.Message} Check the invitation and host firewall. Some networks require a different host or network.";
        }
    }

    private static void Draw(Roster roster, string name, Movie? movie, string? notice, bool direct, HostInvitations? invitations)
    {
        AnsiConsole.Clear();
        if (invitations != null)
        {
            foreach (var line in invitations.Lines(roster.Code)) AnsiConsole.WriteLine(line);
            AnsiConsole.WriteLine();
        }
        else AnsiConsole.MarkupLineInterpolated($"{(direct ? "LAN Code" : "Room code")}: [bold cyan]{roster.Code}[/]");
        AnsiConsole.WriteLine($"Host: {roster.Host}");
        AnsiConsole.WriteLine($"Participants ({roster.Members.Length}/10)");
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
