using Microsoft.AspNetCore.SignalR.Client;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Networking;

static class ServerConnection
{
    public static string BaseUrl { get; private set; } = "http://127.0.0.1:5178";
    private static string HubUrl => BaseUrl + "/watch";

    public static bool Internet => BaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    public static string? Override { get; set; }

    public static string? CloudUrl()
    {
        var value = Environment.GetEnvironmentVariable("WATCH2GETHER_CLOUD_URL");
        var file = Path.Combine(AppContext.BaseDirectory, "cloud-url.txt");
        if (string.IsNullOrWhiteSpace(value) && File.Exists(file))
        {
            try { value = File.ReadAllText(file).Trim(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
            uri.UserInfo == "" && uri.PathAndQuery == "/" && uri.Fragment == "" && uri.Port > 0
            ? uri.GetLeftPart(UriPartial.Authority) : null;
    }

    public static bool Configure()
    {
        var value = Override ?? Environment.GetEnvironmentVariable("WATCH2GETHER_SERVER");
        if (string.IsNullOrWhiteSpace(value))
            value = "http://127.0.0.1:5178";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.Port == 0 || uri.PathAndQuery != "/" || uri.Fragment != "" || uri.UserInfo != "")
            return false;
        if (uri.Scheme == "http" && uri.Host != "localhost" && uri.Host != "127.0.0.1" &&
            (!System.Net.IPAddress.TryParse(uri.Host, out var address) || !LanAddress.IsPrivate(address)))
            return false;
        BaseUrl = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }

    public static HubConnection Create(bool reconnect = false)
    {
        var builder = new HubConnectionBuilder().WithUrl(HubUrl)
            .WithKeepAliveInterval(TimeSpan.FromSeconds(5))
            .WithServerTimeout(TimeSpan.FromSeconds(20));
        // Retry at roughly 0, 2, 7, 17, 27 and 37 seconds within the room recovery window.
        if (reconnect)
            builder.WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)]);
        return builder.Build();
    }

    public const string InvalidAddress = "Set WATCH2GETHER_SERVER to a private HTTP or trusted HTTPS base address (no /watch suffix).";

    public static async Task<bool> CheckAsync()
    {
        if (!Configure())
        {
            Console.Error.WriteLine(InvalidAddress);
            return false;
        }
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
