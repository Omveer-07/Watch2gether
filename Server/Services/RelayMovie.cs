using System.Net.WebSockets;
using System.Threading.Channels;
using Watch2Gether.Shared;

namespace Watch2Gether.Server.Services;

public sealed class RelayMovie(long length) : IDisposable
{
    public long Length => length;
    public string Secret { get; } = RoomManager.Secret();
    private readonly CancellationTokenSource closed = new();
    private readonly Channel<Read> queue = Channel.CreateBounded<Read>(12);
    private int connected;
    private sealed record Read(long Offset, int Count, TaskCompletionSource<byte[]> Reply, CancellationToken Token);

    public async Task<byte[]> ReadAsync(long offset, int count, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(TimeSpan.FromSeconds(14));
        var read = new Read(offset, count, new(TaskCreationOptions.RunContinuationsAsynchronously), wait.Token);
        await queue.Writer.WriteAsync(read, wait.Token);
        return await read.Reply.Task.WaitAsync(wait.Token);
    }

    public async Task AttachAsync(HttpContext context)
    {
        if (Interlocked.CompareExchange(ref connected, 1, 0) != 0)
        {
            context.Response.StatusCode = 409;
            return;
        }
        try
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, closed.Token);
            using var ws = await context.WebSockets.AcceptWebSocketAsync();
            // Synchronized viewers often request identical offsets. At most 8 x 256 KiB,
            // scoped to this authenticated producer and discarded on disconnect.
            var recent = new Queue<(long Offset, byte[] Data)>();
            while (!lifetime.IsCancellationRequested)
            {
                Read? read = null;
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                idle.CancelAfter(TimeSpan.FromSeconds(4));
                try { read = await queue.Reader.ReadAsync(idle.Token); }
                catch (OperationCanceledException) when (!lifetime.IsCancellationRequested) { }
                if (read?.Token.IsCancellationRequested == true) continue;

                if (read != null)
                {
                    var hit = recent.FirstOrDefault(b => b.Offset == read.Offset && b.Data.Length == read.Count);
                    if (hit.Data != null)
                    {
                        read.Reply.TrySetResult(hit.Data);
                        continue;
                    }
                }

                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(8));
                try
                {
                    var header = RelayWire.Request(read?.Offset ?? 0, read?.Count ?? 0);
                    await ws.SendAsync(header, WebSocketMessageType.Binary, true, deadline.Token);
                    byte[] result = new byte[read?.Count ?? 1];
                    await RelayWire.ReceiveAsync(ws, result, deadline.Token);
                    if (read != null)
                    {
                        if (recent.Count == 8) recent.Dequeue();
                        recent.Enqueue((read.Offset, result));
                        read.Reply.TrySetResult(result);
                    }
                }
                catch
                {
                    // The next authenticated upload connection can finish this range.
                    if (read != null && !queue.Writer.TryWrite(read))
                        read.Reply.TrySetException(new IOException("Relay unavailable."));
                    throw;
                }
            }
        }
        catch (Exception e) when (e is IOException or WebSocketException or OperationCanceledException
            or ChannelClosedException or InvalidDataException) { }
        finally { Volatile.Write(ref connected, 0); }
    }

    public void Dispose()
    {
        closed.Cancel();
        queue.Writer.TryComplete();
    }
}
