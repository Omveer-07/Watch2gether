using Microsoft.AspNetCore.SignalR;

public sealed class WatchRoomHub(ILogger<WatchRoomHub> logger) : Hub
{
    public override Task OnConnectedAsync()
    {
        logger.LogInformation("Client {Id} connected", Context.ConnectionId);
        return base.OnConnectedAsync();
    }

    public string Ping() => "Pong";

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (exception is null)
            logger.LogInformation("Client {Id} disconnected", Context.ConnectionId);
        else
            logger.LogWarning(exception, "Client {Id} lost connection", Context.ConnectionId);

        return base.OnDisconnectedAsync(exception);
    }
}
