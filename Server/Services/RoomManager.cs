using Microsoft.AspNetCore.SignalR;
using System.Security.Cryptography;
using Watch2Gether.Server.Hubs;
using Watch2Gether.Shared;

namespace Watch2Gether.Server.Services;

public sealed partial class RoomManager(IHubContext<WatchRoomHub> hub, InternetSettings settings)
{
    private sealed record Room(string Code, string HostId)
    {
        public Dictionary<string, string> Members { get; } = new();
        public DateTimeOffset Expires { get; init; }
        public Dictionary<string, (string Name, DateTimeOffset Until)> Tickets { get; } = new();
        public Dictionary<string, string> GuestKeys { get; } = new();
        public Movie? Selection { get; set; }
    }

    private sealed record Movie(Guid Id, string Path, FileStream? Handle, RelayMovie? Relay = null, string? Saver = null)
    {
        public string Route => $"/media/{Id}";
        public PlaybackState? Playback { get; set; }
    }
    public sealed record Grant(Guid MovieId, string Path, CancellationToken Revoked, RelayMovie? Relay, string? Saver);
    private readonly Dictionary<string, Grant> grants = new();
    private readonly Dictionary<string, (string Token, CancellationTokenSource Lifetime)> access = new();

    private const int Capacity = 10;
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
                if (settings.Enabled && rooms.Count >= settings.MaxRooms) return "Server at capacity.";
                do
                {
                    code = RandomNumberGenerator.GetString(Alphabet, settings.Enabled ? 8 : 6);
                } while (rooms.ContainsKey(code));
                room = new Room(code, id)
                {
                    Expires = DateTimeOffset.UtcNow.AddMinutes(settings.RoomMinutes)
                };
            }
            else
            {
                if (settings.Enabled) return "Host approval required.";
                code = code.Trim().ToUpperInvariant();
                if (code.Length != 6 || !rooms.TryGetValue(code, out var existing))
                    return "Invalid room code or room closed.";
                room = existing;
                if (room.Members.Count >= Capacity) return "Room full.";
                if (room.Members.Values.Contains(name, StringComparer.OrdinalIgnoreCase))
                    return "That display name is already in use.";
            }

            await AddMemberAsync(room, id, name);
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task AddMemberAsync(Room room, string id, string name)
    {
        await hub.Groups.AddToGroupAsync(id, room.Code);
        rooms[room.Code] = room;
        membership.Add(id, room);
        room.Members.Add(id, name);
        await PublishAsync(room);
        if (room.Selection is not null)
            await ShareAsync(id, room.Selection);
    }

    private async Task ReplaceAsync(Room room, Movie movie)
    {
        ReleaseMovie(room);
        room.Selection = movie;
        foreach (var member in room.Members.Keys)
            Revoke(member);
        foreach (var member in room.Members.Keys)
            await ShareAsync(member, movie);
    }

    public async Task<string?> SelectMovieAsync(string id, string relativePath)
    {
        await gate.WaitAsync();
        try
        {
            if (!membership.TryGetValue(id, out var room) || room.HostId != id)
                return "Only the host can select a movie.";

            if (settings.Enabled) return "Internet rooms require an outbound media connection.";
            // Only accept an exact match from discovery, never open a path supplied by a client.
            var root = MovieDiscovery.GetDownloadsFolder();
            var path = MovieDiscovery.FindMovies(root)
                .FirstOrDefault(file => Path.GetRelativePath(root, file) == relativePath);
            if (path is null)
                return "Movie not found in the server's Downloads folder.";

            // Keep a read lock on Windows so the selected file cannot be replaced between ranges.
            var movie = new Movie(Guid.NewGuid(), path, File.OpenRead(path));
            await ReplaceAsync(room, movie);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "The selected movie is missing or inaccessible.";
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task UpdatePlaybackAsync(string id, string route, long sequence,
        double position, bool paused, bool buffering, bool active)
    {
        await gate.WaitAsync();
        try
        {
            if (!membership.TryGetValue(id, out var room) || room.HostId != id)
                throw new HubException("Only the host can control playback.");
            if (room.Selection is not { } movie || movie.Route != route ||
                !double.IsFinite(position) || position < 0)
                throw new HubException("Invalid movie or position.");

            var previous = movie.Playback;
            if (sequence <= (previous?.Revision ?? 0))
                return;

            // A new session starts only when the host opens a stopped movie.
            long session = previous?.Session ?? 0;
            if (!active)
                session = 0;
            else if (session == 0)
                session = sequence;

            movie.Playback = new PlaybackState(route, sequence, session, position,
                paused || !active, buffering, DateTimeOffset.UtcNow);
            await hub.Clients.GroupExcept(room.Code, id).SendAsync("PlaybackChanged", movie.Playback);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task ShareAsync(string id, Movie movie)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var lifetime = new CancellationTokenSource();
        access.Add(id, (token, lifetime));
        grants.Add(token, new Grant(movie.Id, movie.Path, lifetime.Token, movie.Relay, movie.Saver));
        await hub.Clients.Client(id).SendAsync("MovieAvailable", Path.GetFileName(movie.Path),
            movie.Route, token);
        if (movie.Saver != null)
            await hub.Clients.Client(id).SendAsync("DataSaverAvailable", movie.Route);
        if (movie.Playback is not null)
        {
            var now = DateTimeOffset.UtcNow;
            var snapshot = movie.Playback with { Position = movie.Playback.PositionAt(now), Timestamp = now };
            await hub.Clients.Client(id).SendAsync("PlaybackChanged", snapshot);
        }
    }

    private void Revoke(string id)
    {
        if (!access.Remove(id, out var entry))
            return;
        grants.Remove(entry.Token);
        entry.Lifetime.Cancel();
        entry.Lifetime.Dispose();
    }

    public async Task<Grant?> AuthorizeAsync(Guid movieId, string token)
    {
        await gate.WaitAsync();
        try
        {
            return grants.TryGetValue(token, out var grant) && grant.MovieId == movieId ? grant : null;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task LeaveAsync(string id, bool disconnected = false)
    {
        await gate.WaitAsync();
        try { await RemoveMemberAsync(id, disconnected); }
        finally { gate.Release(); }
    }

    private async Task RemoveMemberAsync(string id, bool disconnected)
    {
        if (!membership.Remove(id, out var room))
            return;

        if (room.GuestKeys.Remove(id, out var ticket))
        {
            if (disconnected)
                room.Tickets[ticket] = (room.Members[id], DateTimeOffset.UtcNow.AddSeconds(60));
            else
                room.Tickets.Remove(ticket);
        }
        room.Members.Remove(id);
        Revoke(id);
        await hub.Groups.RemoveFromGroupAsync(id, room.Code);
        if (room.HostId != id)
        {
            await PublishAsync(room);
            return;
        }

        rooms.Remove(room.Code);
        ReleaseMovie(room);
        foreach (var pending in requests.Values.Where(p => p.Room == room))
            pending.Decision.TrySetResult(false);
        foreach (var guest in room.Members.Keys)
        {
            membership.Remove(guest);
            Revoke(guest);
        }

        await hub.Clients.Group(room.Code).SendAsync("RoomClosed");
        foreach (var guest in room.Members.Keys)
            await hub.Groups.RemoveFromGroupAsync(guest, room.Code);
    }

    private Task PublishAsync(Room room) =>
        hub.Clients.Group(room.Code).SendAsync("RoomUpdated", room.Code,
            room.Members[room.HostId], room.Members.Values.ToArray());
}
