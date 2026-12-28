// This partial class is compiled into the desktop client only.
namespace Watch2Gether.Server.Services;

public sealed partial class RoomManager
{
    internal async Task SelectOnDeviceAsync(string code, string path)
    {
        await gate.WaitAsync();
        try
        {
            if (!rooms.TryGetValue(code, out var room))
                throw new IOException("Room closed.");
            var file = File.OpenRead(path);
            await ReplaceAsync(room, new Movie(Guid.NewGuid(), path, file));
        }
        finally { gate.Release(); }
    }

    internal async Task CloseDeviceRoomsAsync()
    {
        await gate.WaitAsync();
        try
        {
            foreach (var room in rooms.Values.ToArray())
                await RemoveMemberAsync(room.HostId, false);
        }
        finally { gate.Release(); }
    }
}
