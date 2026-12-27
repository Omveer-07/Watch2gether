using Microsoft.AspNetCore.SignalR;
using System.Security.Cryptography;

public sealed class RoomManager(IHubContext<WatchRoomHub> hub)
{
    private sealed record Room(string Code, string HostId)
    {
        public Dictionary<string, string> Members { get; } = new();
    }

    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly Dictionary<string, Room> rooms = new();
    private readonly Dictionary<string, Room> membership = new();
    // Keep group changes and participant updates in order across concurrent hub calls.
    private readonly SemaphoreSlim gate = new(1, 1);

    // A null result means the caller joined and will receive group updates.
    public async Task<string?> EnterAsync(string id, string name, string? code)
    {
        name = name?.Trim() ?? "";
        if (name.Length is < 1 or > 32 || name.Any(char.IsControl))
            return "Enter a display name of 1 to 32 characters.";

        await gate.WaitAsync();
        try
        {
            if (membership.ContainsKey(id))
                return "Leave your current room first.";

            Room room;
            if (code is null)
            {
                do
                {
                    code = RandomNumberGenerator.GetString(Alphabet, 6);
                } while (rooms.ContainsKey(code));
                room = new Room(code, id);
            }
            else
            {
                code = code.Trim().ToUpperInvariant();
                if (code.Length != 6 || !rooms.TryGetValue(code, out var existing))
                    return "Invalid room code or room closed.";
                room = existing;
                if (room.Members.Values.Contains(name, StringComparer.OrdinalIgnoreCase))
                    return "That display name is already in use.";
            }

            await hub.Groups.AddToGroupAsync(id, room.Code);
            rooms[room.Code] = room;
            membership.Add(id, room);
            room.Members.Add(id, name);
            await PublishAsync(room);
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task LeaveAsync(string id)
    {
        await gate.WaitAsync();
        try
        {
            if (!membership.Remove(id, out var room))
                return;

            room.Members.Remove(id);
            await hub.Groups.RemoveFromGroupAsync(id, room.Code);
            if (room.HostId != id)
            {
                await PublishAsync(room);
                return;
            }

            rooms.Remove(room.Code);
            foreach (var guest in room.Members.Keys)
                membership.Remove(guest);

            await hub.Clients.Group(room.Code).SendAsync("RoomClosed");
            foreach (var guest in room.Members.Keys)
                await hub.Groups.RemoveFromGroupAsync(guest, room.Code);
        }
        finally
        {
            gate.Release();
        }
    }

    private Task PublishAsync(Room room) =>
        hub.Clients.Group(room.Code).SendAsync("RoomUpdated", room.Code,
            room.Members[room.HostId], room.Members.Values.ToArray());
}
