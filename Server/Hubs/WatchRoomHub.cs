using Microsoft.AspNetCore.SignalR;
using Watch2Gether.Server.Services;

namespace Watch2Gether.Server.Hubs;

public sealed class WatchRoomHub(RoomManager rooms, ILogger<WatchRoomHub> logger) : Hub
{
    public override Task OnConnectedAsync()
    {
        logger.LogInformation("Client {Id} connected", Context.ConnectionId);
        return base.OnConnectedAsync();
    }

    public string Ping() => "Pong";

    public Task<string?> HostRoom(string name)
    {
        var peer = Context.GetHttpContext()?.Connection.RemoteIpAddress;
        if (peer is null || !System.Net.IPAddress.IsLoopback(peer))
            return Task.FromResult<string?>("Host on the server PC using its loopback address.");
        return rooms.EnterAsync(Context.ConnectionId, name, null);
    }

    public Task<string?> JoinRoom(string code, string name) =>
        rooms.EnterAsync(Context.ConnectionId, name, code ?? "");

    public Task LeaveRoom() => rooms.LeaveAsync(Context.ConnectionId);

    public Task UpdatePlayback(string route, long sequence, double position, bool paused,
        bool buffering, bool active) => rooms.UpdatePlaybackAsync(Context.ConnectionId,
            route, sequence, position, paused, buffering, active);

    public Task<string?> SelectMovie(string relativePath) =>
        rooms.SelectMovieAsync(Context.ConnectionId, relativePath);

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (exception is null)
            logger.LogInformation("Client {Id} disconnected", Context.ConnectionId);
        else
            logger.LogWarning(exception, "Client {Id} lost connection", Context.ConnectionId);

        await rooms.LeaveAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
