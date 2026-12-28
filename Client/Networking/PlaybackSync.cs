using Microsoft.AspNetCore.SignalR.Client;
using Watch2Gether.Client.Services;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Networking;

// One instance per selected movie. Only the IPC loop talks to mpv.
sealed class PlaybackSync(HubConnection connection, string route, bool hosting)
{
    private PlaybackState? latest;
    private long sequence;
    private DateTimeOffset lastSeek;
    public bool Hosting => hosting;
    public long Session => Volatile.Read(ref latest)?.Session ?? 0;

    public void Receive(PlaybackState state)
    {
        if (!hosting && state.Route == route && state.Revision > (latest?.Revision ?? 0))
            // The server sends the position at dispatch. Track elapsed time on this device.
            Volatile.Write(ref latest, state with { Timestamp = DateTimeOffset.UtcNow });
    }

    public PlaybackState? GuestState => hosting ? null : Volatile.Read(ref latest);

    public async Task UpdateHostAsync(double position, bool paused, bool buffering, CancellationToken token)
    {
        var state = latest;
        var now = DateTimeOffset.UtcNow;
        if (state is not null && state.Session != 0 && paused == state.Paused &&
            buffering == state.Buffering && (now - state.Timestamp).TotalSeconds < 2 &&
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
        var tolerance = hold ? 0.1 : 0.5;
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
        await connection.InvokeAsync("UpdatePlayback", route, ++sequence, position, paused,
            buffering, active, token);
        latest = new PlaybackState(route, sequence, active ? sequence : 0, position, paused, buffering, timestamp);
    }
}
