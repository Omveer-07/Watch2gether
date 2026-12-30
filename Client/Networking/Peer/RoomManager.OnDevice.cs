// This partial class is compiled into the desktop client only.
namespace Watch2Gether.Server.Services;

public sealed partial class RoomManager
{
    internal async Task SelectOnDeviceAsync(string code, string path, string? saver)
    {
        await gate.WaitAsync();
        try
        {
            if (!rooms.TryGetValue(code, out var room))
                throw new IOException("Room closed.");
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            await ReplaceAsync(room, new Movie(Guid.NewGuid(), path, file, Saver: saver));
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
