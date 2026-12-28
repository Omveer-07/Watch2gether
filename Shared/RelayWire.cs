using System.Buffers.Binary;
using System.Net.WebSockets;

namespace Watch2Gether.Shared;

// One request in flight per movie. A zero-length request is a heartbeat.
public static class RelayWire
{
    public const int Block = 256 * 1024;
    public const int Header = 12;

    public static byte[] Request(long offset, int count)
    {
        byte[] bytes = new byte[Header];
        BinaryPrimitives.WriteInt64BigEndian(bytes, offset);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), count);
        return bytes;
    }

    public static (long Offset, int Count) Parse(byte[] bytes, long length)
    {
        long offset = BinaryPrimitives.ReadInt64BigEndian(bytes);
        int count = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(8));
        if (offset < 0 || count is < 0 or > Block || offset > length - count)
            throw new InvalidDataException("Invalid media range.");
        return (offset, count);
    }

    public static async Task ReceiveAsync(WebSocket socket, Memory<byte> destination, CancellationToken token)
    {
        while (true)
        {
            var part = await socket.ReceiveAsync(destination, token);
            if (part.MessageType != WebSocketMessageType.Binary)
                throw new IOException("Binary relay disconnected.");
            destination = destination[part.Count..];
            if (part.EndOfMessage && destination.IsEmpty) return;
            if (part.EndOfMessage || destination.IsEmpty)
                throw new InvalidDataException("Unexpected relay message length.");
        }
    }
}
