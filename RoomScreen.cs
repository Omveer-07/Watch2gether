using Microsoft.AspNetCore.SignalR.Client;
using Spectre.Console;

static class RoomScreen
{
    private record Roster(string Code, string Host, string[] Members);

    public static async Task<string?> RunAsync(bool hosting)
    {
        AnsiConsole.Clear();
        var name = AnsiConsole.Ask<string>("Display name?").Trim();
        var code = hosting ? null : AnsiConsole.Ask<string>("Room code?");
        await using var connection = ServerConnection.Create();

        // SignalR callbacks run in the background. Only the screen loop draws the UI.
        Roster? pending = null;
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

            while (!ended.Task.IsCompleted)
            {
                var roster = Interlocked.Exchange(ref pending, null);
                if (roster is not null)
                    Draw(roster, name);

                if (Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.L)
                {
                    using var leaveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await connection.InvokeAsync("LeaveRoom", leaveTimeout.Token);
                    return null;
                }
                await Task.Delay(100);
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

    private static void Draw(Roster roster, string name)
    {
        AnsiConsole.Clear();
        AnsiConsole.MarkupLineInterpolated($"Room code: [bold cyan]{roster.Code}[/]");
        AnsiConsole.WriteLine($"Host: {roster.Host}");
        AnsiConsole.WriteLine($"Participants ({roster.Members.Length})");
        foreach (var member in roster.Members)
            AnsiConsole.WriteLine($"  {member}{(member == name ? " (you)" : "")}");

        AnsiConsole.MarkupLine("[cyan]L[/] Leave Room");
        if (name == roster.Host)
            AnsiConsole.WriteLine("Leaving closes the room for everyone.");
    }
}
