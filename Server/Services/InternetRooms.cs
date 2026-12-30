using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;

namespace Watch2Gether.Server.Services;

public sealed partial class RoomManager
{
    private sealed record Pending(Room Room, string Name, TaskCompletionSource<bool> Decision);
    private readonly Dictionary<string, Pending> requests = new();
    private readonly Dictionary<string, RelayMovie> producers = new();
    internal static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public async Task<string?> RequestAsync(string id, string code, string name, string ticket,
        CancellationToken disconnected)
    {
        name = name?.Trim() ?? "";
        code = code?.Replace("-", "").Trim().ToUpperInvariant() ?? "";
        if (ticket is not { Length: 64 } || name.Length is < 1 or > 32 || name.Any(char.IsControl))
            return "Invalid guest session or name.";

        string requestId = Guid.NewGuid().ToString("N");
        Pending pending;
        await gate.WaitAsync(disconnected);
        try
        {
            if (membership.ContainsKey(id)) return "Leave your current room first.";
            if (!rooms.TryGetValue(code, out var room)) return "Invalid room code or room closed.";
            if (room.Members.Values.Contains(name, StringComparer.OrdinalIgnoreCase))
                return "That display name is already in use.";
            if (room.Members.Count >= Capacity) return "Room full.";
            if (room.Tickets.TryGetValue(ticket, out var previous) &&
                previous.Name == name && previous.Until > DateTimeOffset.UtcNow)
                return await AdmitAsync(room, id, name, ticket);
            if (requests.Values.Count(p => p.Room == room) >= Capacity - 1) return "Too many pending requests.";
            pending = new Pending(room, name, new(TaskCreationOptions.RunContinuationsAsynchronously));
            requests.Add(requestId, pending);
        }
        finally { gate.Release(); }

        try
        {
            await hub.Clients.Client(pending.Room.HostId).SendAsync("JoinRequested", requestId, name, disconnected);
            if (!await pending.Decision.Task.WaitAsync(TimeSpan.FromSeconds(45), disconnected))
                return "Join request declined or room closed.";
            await gate.WaitAsync(disconnected);
            try
            {
                if (!rooms.TryGetValue(code, out var room) || !ReferenceEquals(room, pending.Room))
                    return "Room closed.";
                return await AdmitAsync(room, id, name, ticket);
            }
            finally { gate.Release(); }
        }
        catch (TimeoutException) { return "Host approval timed out."; }
        finally
        {
            await gate.WaitAsync();
            try { requests.Remove(requestId); }
            finally { gate.Release(); }
            await hub.Clients.Client(pending.Room.HostId).SendAsync("RequestEnded", requestId);
        }
    }

    private async Task<string?> AdmitAsync(Room room, string id, string name, string ticket)
    {
        if (room.Members.Count >= Capacity) return "Room full.";
        if (room.Members.Values.Contains(name, StringComparer.OrdinalIgnoreCase))
            return "That display name is already in use.";
        await AddMemberAsync(room, id, name);
        room.Tickets[ticket] = (name, DateTimeOffset.MaxValue);
        room.GuestKeys[id] = ticket;
        return null;
    }

    public async Task DecideAsync(string id, string requestId, bool allow)
    {
        await gate.WaitAsync();
        try
        {
            if (requests.TryGetValue(requestId, out var pending) && pending.Room.HostId == id)
                pending.Decision.TrySetResult(allow);
        }
        finally { gate.Release(); }
    }

    public async Task<string> RegisterAsync(string id, string title, long length)
    {
        if (!settings.Enabled || title is not { Length: > 0 and <= 255 } ||
            title.Any(char.IsControl) || title.IndexOfAny(['/', '\\', ':']) >= 0 ||
            length is < 1 or > 1_099_511_627_776)
            throw new HubException("Invalid movie metadata.");
        await gate.WaitAsync();
        try
        {
            if (!membership.TryGetValue(id, out var room) || room.HostId != id)
                throw new HubException("Only the host can select a movie.");
            var relay = new RelayMovie(length);
            producers.Add(relay.Secret, relay);
            await ReplaceAsync(room, new Movie(Guid.NewGuid(), title, null, relay));
            return relay.Secret;
        }
        finally { gate.Release(); }
    }

    public async Task<RelayMovie?> ProducerAsync(string token)
    {
        await gate.WaitAsync();
        try { return producers.GetValueOrDefault(token); }
        finally { gate.Release(); }
    }

    private void ReleaseMovie(Room room)
    {
        room.Selection?.Handle?.Dispose();
        if (room.Selection?.Relay is { } relay)
        {
            producers.Remove(relay.Secret);
            relay.Dispose();
        }
    }

    public async Task ExpireAsync(DateTimeOffset now)
    {
        await gate.WaitAsync();
        try
        {
            foreach (var room in rooms.Values.ToArray())
            {
                foreach (var ticket in room.Tickets.Where(t => t.Value.Until <= now).ToArray())
                    room.Tickets.Remove(ticket.Key);
                if (room.Expires > now) continue;
                await hub.Clients.Client(room.HostId).SendAsync("Expired");
                await RemoveMemberAsync(room.HostId, false);
            }
        }
        finally { gate.Release(); }
    }
}

public sealed class ExpirationService(RoomManager rooms) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await rooms.ExpireAsync(DateTimeOffset.UtcNow);
    }
}
