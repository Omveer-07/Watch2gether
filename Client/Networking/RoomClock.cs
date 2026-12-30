using System.Diagnostics;
using Microsoft.AspNetCore.SignalR.Client;

namespace Watch2Gether.Client.Networking;

// Estimate the server clock at the local midpoint. Prefer the least queued round trip.
internal sealed class RoomClock(HubConnection connection) : IAsyncDisposable
{
    private sealed record Sample(TimeSpan Offset, TimeSpan RoundTrip);
    private Sample? sample;
    private readonly CancellationTokenSource stop = new();
    private Task? worker;

    public TimeSpan RoundTrip => Volatile.Read(ref sample)?.RoundTrip ?? TimeSpan.Zero;
    public DateTimeOffset LocalTime(DateTimeOffset server, DateTimeOffset received) =>
        Volatile.Read(ref sample) is { } s ? server - s.Offset : received;

    public async Task StartAsync()
    {
        await MeasureAsync(1);
        worker = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(15), stop.Token);
                if (connection.State == HubConnectionState.Connected)
                    await MeasureAsync(3);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    private async Task MeasureAsync(int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(2000);
        Sample? best = null;
        try
        {
            for (int i = 0; i < count; i++)
            {
                var start = DateTimeOffset.UtcNow;
                var tick = Stopwatch.GetTimestamp();
                var server = await connection.InvokeAsync<DateTimeOffset>("Clock", timeout.Token);
                var elapsed = Stopwatch.GetElapsedTime(tick);
                if (best == null || elapsed < best.RoundTrip)
                    best = new(server - (start + elapsed / 2), elapsed);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or
            InvalidOperationException or Microsoft.AspNetCore.SignalR.HubException) { }
        if (best != null) Volatile.Write(ref sample, best);
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        if (worker != null) await worker;
        stop.Dispose();
    }
}
