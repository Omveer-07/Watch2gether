using Microsoft.AspNetCore.SignalR.Client;

static class ServerConnection
{
    private const string HubUrl = "http://127.0.0.1:5178/watch";

    public static async Task<bool> CheckAsync()
    {
        await using var connection = new HubConnectionBuilder()
            .WithUrl(HubUrl)
            .Build();

        connection.Closed += error =>
        {
            if (error is not null)
                Console.Error.WriteLine($"Connection lost. {error.Message}");
            return Task.CompletedTask;
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await connection.StartAsync(timeout.Token);
            Console.WriteLine($"Connected to {HubUrl}");
            var reply = await connection.InvokeAsync<string>("Ping", timeout.Token);
            Console.WriteLine($"Ping received {reply}");
            await connection.StopAsync(timeout.Token);
            Console.WriteLine("Disconnected.");
            return reply == "Pong";
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            Console.Error.WriteLine("Server check timed out.");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Server check failed. {error.Message}");
        }

        return false;
    }
}
