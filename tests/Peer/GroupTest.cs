using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.Networking.Peer;
using Watch2Gether.Client.Services;
using Watch2Gether.Shared;

internal static class GroupTest
{
    private static void Require(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }

    internal static async Task Run(PeerHost server, HubConnection host, string code, string fixture,
        string? video, CancellationToken ct)
    {
        Require(Quality.Fit(10, 9).Name == "Data Saver" && Quality.Fit(10, 1).Name == "1080p",
            "automatic profile accounts for upload and audience");
        var clients = Enumerable.Range(0, 9).Select(_ => server.Local.Connect(true)).ToArray();
        var tickets = clients.Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(32))).ToArray();
        var clocks = clients.Select(c => new RoomClock(c)).ToArray();
        var media = clients.Select(_ => Channel.CreateUnbounded<(string Route, string Token)>()).ToArray();
        var states = clients.Select(_ => Channel.CreateUnbounded<PlaybackState>()).ToArray();
        var requests = Channel.CreateUnbounded<string>();
        using var subscription = host.On<string, string>("JoinRequested", (id, _) => { requests.Writer.TryWrite(id); });
        Task<string?> Join(int i) => clients[i].InvokeAsync<string?>("RequestJoin", code, $"Guest{i}", tickets[i], ct);
        try
        {
            for (int i = 0; i < clients.Length; i++)
            {
                var index = i;
                clients[i].On<string, string, string>("MovieAvailable", (_, route, token) =>
                    { media[index].Writer.TryWrite((route, token)); });
                clients[i].On<PlaybackState>("PlaybackChanged", state => { states[index].Writer.TryWrite(state); });
            }
            await Task.WhenAll(clients.Select(c => c.StartAsync(ct)));
            await Task.WhenAll(clocks.Select(c => c.StartAsync()));
            var joins = Enumerable.Range(0, 9).Select(Join).ToArray();
            var pending = new List<string>();
            for (int i = 0; i < 9; i++) pending.Add(await requests.Reader.ReadAsync(ct));
            foreach (var id in pending) await host.InvokeAsync("Decide", id, true, ct);
            Require((await Task.WhenAll(joins)).All(e => e == null), "nine simultaneous admissions");
            await using var extra = server.Local.Connect(true);
            await extra.StartAsync(ct);
            Require(await extra.InvokeAsync<string?>("RequestJoin", code, "Extra", new string('A', 64), ct)
                == "Room full.", "eleventh participant refused");

            using var shared = new RoomVideo();
            var selected = fixture;
            if (video != null)
            {
                foreach (var quality in Quality.Profiles.Reverse())
                {
                    using var candidate = new RoomVideo();
                    var watch = Stopwatch.StartNew();
                    selected = await candidate.PrepareAsync(video, quality, ct);
                    Console.WriteLine($"{quality.Name}: {new FileInfo(selected).Length} bytes from {new FileInfo(video).Length}, {watch.Elapsed.TotalSeconds:F2}s");
                    shared.ReplaceWith(candidate);
                }
            }
            var offer = new TaskCompletionSource<string>();
            clients[0].On<string>("DataSaverAvailable", route => { offer.TrySetResult(route); });
            await server.SelectAsync(code, selected, fixture);
            var grants = await Task.WhenAll(media.Select(m => m.Reader.ReadAsync(ct).AsTask()));
            Require(grants.Select(g => g.Token).Distinct().Count() == 9 && grants.All(g => g.Route == grants[0].Route),
                "one source and nine distinct grants");
            var expected = await File.ReadAllBytesAsync(selected, ct);
            var elapsed = Stopwatch.StartNew();
            await Task.WhenAll(grants.Select(async grant =>
            {
                using var http = new HttpClient(server.Local.Handler()) { BaseAddress = new Uri(server.Local.Origin) };
                http.DefaultRequestHeaders.Authorization = new("Bearer", grant.Token);
                http.DefaultRequestHeaders.Range = new(0, expected.Length - 1);
                using var response = await http.GetAsync(grant.Route, ct);
                if ((int)response.StatusCode != 206 || !(await response.Content.ReadAsByteArrayAsync(ct)).SequenceEqual(expected))
                    throw new IOException("Concurrent range mismatch");
            }));
            Console.WriteLine($"PASS 9 HTTPS ranges, {9 * expected.Length} bytes in {elapsed.Elapsed.TotalMilliseconds:F1} ms");
            var sent = Stopwatch.GetTimestamp();
            await host.InvokeAsync("UpdatePlayback", grants[0].Route, 1L, 3d, false, false, true, ct);
            var snapshots = await Task.WhenAll(states.Select(s => s.Reader.ReadAsync(ct).AsTask()));
            Console.WriteLine($"All nine snapshots: {Stopwatch.GetElapsedTime(sent).TotalMilliseconds:F2} ms; median clock RTT: {clocks.Select(c => c.RoundTrip.TotalMilliseconds).Order().ElementAt(4):F2} ms");
            Require(snapshots.All(s => s.Session == 1 && s.Position == 3), "all guests track the same session");
            var follower = new PlaybackSync(clients[0], grants[0].Route, false, clocks[0]);
            await Task.Delay(180, ct);
            follower.Receive(snapshots[0]);
            Require(follower.GuestState!.PositionAt(DateTimeOffset.UtcNow) > 3.12, "delayed snapshot compensated");
            follower.OfferSaver(await offer.Task.WaitAsync(ct));
            follower.ObserveBuffering(true);
            Require(!follower.ShouldSwitch(), "brief buffering stays on primary");
            await Task.Delay(4100, ct);
            Require(follower.ShouldSwitch(), "sustained buffering selects Data Saver");
            follower.SwitchToSaver();
            var item = new Watch2Gether.Client.Models.Movie("test.mp4", grants[0].Route, grants[0].Token, follower);
            await using (var bridge = await PlayerBridge.StartAsync("", server.Local, item, ct))
            {
                using var local = new HttpClient();
                var fallback = await local.GetByteArrayAsync(bridge.Url, ct);
                var alternate = await File.ReadAllBytesAsync(fixture, ct);
                Require(fallback.SequenceEqual(alternate) && !follower.ShouldSwitch(),
                    "authorized fallback opens separate bytes without a switch loop");
            }
            await clients[0].StopAsync(ct);
            await Task.Delay(250, ct);
            await clients[0].StartAsync(ct);
            Require(await Join(0) == null && (await media[0].Reader.ReadAsync(ct)).Token != grants[0].Token &&
                (await states[0].Reader.ReadAsync(ct)).Position > 3.12, "rejoin at current position with rotated grant");
            if (video != null)
            {
                // Refresh all grants after reconnection so each decoder uses its own token.
                await server.SelectAsync(code, selected);
                var fresh = await Task.WhenAll(media.Select(m => m.Reader.ReadAsync(ct).AsTask()));
                var ready = new CountdownEvent(9);
                var tasks = clients.Select((c, i) => Decode(c, clocks[i], server.Local, fresh[i], ready, ct)).ToArray();
                if (!await Task.Run(() => ready.Wait(20000, ct)))
                    throw new TimeoutException("Nine decoders did not open in time.");
                await host.InvokeAsync("UpdatePlayback", fresh[0].Route, 1L, 2d, false, false, true, ct);
                var readings = await Task.WhenAll(tasks);
                var spread = readings.Max() - readings.Min();
                Require(spread < 0.5, $"9 simultaneous mpv decoders, normalized position spread {spread * 1000:F1} ms");
                ready.Dispose();
            }
            await host.InvokeAsync("LeaveRoom", ct);
        }
        finally
        {
            foreach (var clock in clocks) await clock.DisposeAsync();
            foreach (var c in clients) await c.DisposeAsync();
        }
    }

    private static async Task<double> Decode(HubConnection connection, RoomClock clock, PeerAddress address,
        (string Route, string Token) grant, CountdownEvent ready, CancellationToken ct)
    {
        var sync = new PlaybackSync(connection, grant.Route, false, clock);
        using var sub = connection.On<PlaybackState>("PlaybackChanged", sync.Receive);
        var movie = new Watch2Gether.Client.Models.Movie("sample.mp4", grant.Route, grant.Token, sync);
        await using var bridge = await PlayerBridge.StartAsync("", address, movie, ct);
        var pipe = "w2g-test-" + Guid.NewGuid().ToString("N");
        using var player = Process.Start(new ProcessStartInfo(MediaPlayerService.FindPlayer()!)
        {
            UseShellExecute = false, CreateNoWindow = true,
            ArgumentList = { "--no-config", "--no-terminal", "--vo=null", "--ao=null", "--pause",
                "--vd-lavc-threads=1", "--cache=yes", "--cache-secs=12", "--cache-pause-wait=2",
                "--demuxer-max-bytes=32MiB", @"--input-ipc-server=\\.\pipe\" + pipe, "--", bridge.Url }
        })!;
        using var ipc = new MpvIpc(pipe);
        try
        {
            await ipc.ConnectAsync(ct);
            while ((await ipc.SendAsync(ct, "get_property", "time-pos")).ValueKind != System.Text.Json.JsonValueKind.Number)
                await Task.Delay(50, ct);
            ready.Signal();
            while (sync.Session == 0) await Task.Delay(20, ct);
            for (var i = 0; i < 25; i++)
            {
                var pos = await ipc.SendAsync(ct, "get_property", "time-pos");
                var paused = await ipc.SendAsync(ct, "get_property", "pause");
                var buffering = await ipc.SendAsync(ct, "get_property", "paused-for-cache");
                if (pos.ValueKind == System.Text.Json.JsonValueKind.Number)
                    await sync.UpdateAsync(ipc, pos.GetDouble(), paused.GetBoolean(), buffering.GetBoolean(), ct);
                await Task.Delay(100, ct);
            }
            var position = (await ipc.SendAsync(ct, "get_property", "time-pos")).GetDouble();
            if (position < 3) throw new IOException("Guest failed to advance.");
            return position - Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        }
        finally
        {
            if (!player.HasExited) player.Kill();
            await player.WaitForExitAsync();
        }
    }
}
