using Microsoft.AspNetCore.SignalR.Client;
using System.Net.WebSockets;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Networking;

// A selected file is opened on the host only. The server can request bounded
// offsets from this handle, never an arbitrary pathname.
sealed class HostMediaConnection : IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? worker;
    private CancellationTokenSource? selected;
    public string? LocalPath { get; private set; }
    public string? Status => Volatile.Read(ref status);
    private string? status;

    public async Task SelectAsync(HubConnection hub, string path, CancellationToken token)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            1, FileOptions.Asynchronous | FileOptions.RandomAccess);
        try
        {
            var secret = await hub.InvokeAsync<string>("RegisterMovie", Path.GetFileName(path), file.Length, token);
            await StopAsync();
            LocalPath = path;
            selected = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var endpoint = new UriBuilder(ServerConnection.BaseUrl) { Scheme = "wss", Path = "/relay" }.Uri;
            worker = RunAsync(file, endpoint, secret, selected.Token);
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private async Task RunAsync(FileStream file, Uri endpoint, string secret, CancellationToken token)
    {
        await using var handle = file;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.SetRequestHeader("Authorization", "Bearer " + secret);
                using var start = CancellationTokenSource.CreateLinkedTokenSource(token);
                start.CancelAfter(TimeSpan.FromSeconds(10));
                await socket.ConnectAsync(endpoint, start.Token);
                Volatile.Write(ref status, "Media relay connected.");
                await RespondAsync(file, socket, token);
            }
            catch (Exception e) when (e is WebSocketException or IOException or OperationCanceledException or InvalidDataException)
            {
                if (token.IsCancellationRequested) break;
                Volatile.Write(ref status, "Media connection interrupted. Retrying...");
                try { await Task.Delay(1500, token); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    internal static async Task RespondAsync(FileStream file, WebSocket socket, CancellationToken token)
    {
        var header = new byte[RelayWire.Header];
        var buffer = new byte[RelayWire.Block];
        while (!token.IsCancellationRequested)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            await RelayWire.ReceiveAsync(socket, header, timeout.Token);
            var (offset, count) = RelayWire.Parse(header, file.Length);
            if (count > 0)
            {
                file.Position = offset;
                await file.ReadExactlyAsync(buffer.AsMemory(0, count), timeout.Token);
            }
            else buffer[0] = 0;
            await socket.SendAsync(buffer.AsMemory(0, Math.Max(1, count)), WebSocketMessageType.Binary, true, timeout.Token);
        }
    }

    private async Task StopAsync()
    {
        selected?.Cancel();
        if (worker != null) await worker;
        selected?.Dispose();
        selected = null;
    }

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        await StopAsync();
        lifetime.Dispose();
    }
}
