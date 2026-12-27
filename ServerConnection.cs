using Microsoft.AspNetCore.SignalR.Client;

static class ServerConnection
{
    public const string BaseUrl = "http://127.0.0.1:5178";
    private const string HubUrl = BaseUrl + "/watch";

    public static HubConnection Create() => new HubConnectionBuilder().WithUrl(HubUrl).Build();

    public static async Task<bool> CheckAsync()
    {
        var connection = Create();

        connection.Closed += error =>
        {
            if (error is not null)
                Console.Error.WriteLine($"Connection lost. {error.Message}");
            return Task.CompletedTask;
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            Console.WriteLine($"Connecting to {HubUrl}");
            await connection.StartAsync(timeout.Token);
            Console.WriteLine($"State: {connection.State}");
            Console.WriteLine($"Connection ID: {connection.ConnectionId}");
            Console.WriteLine("Sending Ping...");
            var reply = await connection.InvokeAsync<string>("Ping", timeout.Token);
            Console.WriteLine(reply == "Pong" ? "Received Pong." : $"Unexpected response: {reply}");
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
        finally
        {
            await connection.DisposeAsync();
            Console.WriteLine($"State: {connection.State}");
        }

        return false;
    }
}
