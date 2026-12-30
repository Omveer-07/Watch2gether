using Microsoft.AspNetCore.SignalR.Client;
using Watch2Gether.Client.Services;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Networking;

// One instance per selected movie. Only the IPC loop talks to mpv.
sealed class PlaybackSync(HubConnection connection, string route, bool hosting, RoomClock? clock = null)
{
    private PlaybackState? latest;
    private volatile bool hasSaver;
    private long stalledAt;
    public bool UsingSaver { get; private set; }

    public void OfferSaver(string availableRoute)
    {
        if (!hosting && availableRoute == route) hasSaver = true;
    }

    public void ObserveBuffering(bool stalled)
    {
        if (!stalled) Interlocked.Exchange(ref stalledAt, 0);
        else Interlocked.CompareExchange(ref stalledAt, Environment.TickCount64, 0);
    }

    // Switch only at a fresh player open. A Range response must never mix files.
    public bool ShouldSwitch()
    {
        long since = Interlocked.Read(ref stalledAt);
        return hasSaver && !UsingSaver && since != 0 && Environment.TickCount64 - since >= 4000;
    }

    public void SwitchToSaver() => UsingSaver = true;

    private long sequence;
    private DateTimeOffset lastSeek;
    public bool Hosting => hosting;
    public long Session => Volatile.Read(ref latest)?.Session ?? 0;

    public void Receive(PlaybackState state)
    {
        if (!hosting && state.Route == route && state.Revision > (latest?.Revision ?? 0))
        {
            var received = DateTimeOffset.UtcNow;
            var sent = clock?.LocalTime(state.Timestamp, received) ?? received;
            // Discard implausible offsets after a wall clock jump.
            if (sent > received || received - sent > TimeSpan.FromSeconds(5)) sent = received;
            Volatile.Write(ref latest, state with { Timestamp = sent });
        }
    }

    public PlaybackState? GuestState => hosting ? null : Volatile.Read(ref latest);

    public async Task UpdateHostAsync(double position, bool paused, bool buffering, CancellationToken token)
    {
        var state = latest;
        var now = DateTimeOffset.UtcNow;
        if (state is not null && state.Session != 0 && paused == state.Paused &&
            buffering == state.Buffering && (now - state.Timestamp).TotalSeconds < 1 &&
            Math.Abs(position - state.PositionAt(now)) < 0.4)
            return;
        await PublishAsync(Math.Max(0, position), paused, buffering, true, token);
    }

    public async Task UpdateAsync(MpvIpc ipc, double position, bool paused, bool buffering,
        CancellationToken token)
    {
        var now = DateTimeOffset.UtcNow;
        var state = Volatile.Read(ref latest);
        if (hosting)
        {
            await UpdateHostAsync(position, paused, buffering, token);
            return;
        }

        if (state is null || state.Session == 0)
            return;

        var hold = state.Paused || state.Buffering;
        if (hold && !paused)
            await ipc.SendAsync(token, "set_property", "pause", true);
        if (buffering)
            return;

        var target = state.PositionAt(now);
        var tolerance = hold ? 0.1 : 0.3;
        if (Math.Abs(target - position) > tolerance && (now - lastSeek).TotalSeconds >= 0.75)
        {
            await ipc.SendAsync(token, "seek", target, "absolute+exact");
            lastSeek = now;
        }
        if (!hold && paused)
            await ipc.SendAsync(token, "set_property", "pause", false);
    }

    public async Task StopAsync()
    {
        if (!hosting || sequence == 0 || connection.State != HubConnectionState.Connected)
            return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await PublishAsync(0, true, false, false, timeout.Token);
    }

    private async Task PublishAsync(double position, bool paused, bool buffering, bool active,
        CancellationToken token)
    {
        var timestamp = DateTimeOffset.UtcNow;
        var transit = active && !paused && !buffering
            ? Math.Min(0.75, (clock?.RoundTrip.TotalSeconds ?? 0) / 2) : 0;
        await connection.InvokeAsync("UpdatePlayback", route, ++sequence, position + transit, paused,
            buffering, active, token);
        latest = new PlaybackState(route, sequence, active ? sequence : 0, position, paused, buffering, timestamp);
    }
}
