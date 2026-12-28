using System.Diagnostics;
using System.Text.Json;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.Services;

static class PlaybackTest
{
    public static async Task RunAsync(string mpv, string ca, string path, string url, string bearer,
        PlaybackSync host, PlaybackSync guest, CancellationToken ct)
    {
        var players = new List<Process>();
        async Task<MpvIpc> Open(string source, bool remote)
        {
            var name = Guid.NewGuid().ToString("N");
            var start = new ProcessStartInfo(mpv)
            {
                UseShellExecute = false, CreateNoWindow = true,
                ArgumentList = { "--no-config", "--vo=null", "--ao=null", "--pause", "--idle=once",
                    "--no-ytdl", "--tls-verify=yes", "--tls-ca-file=" + ca, @"--input-ipc-server=\\.\pipe\" + name }
            };
            players.Add(Process.Start(start)!);
            var ipc = new MpvIpc(name);
            await ipc.ConnectAsync(ct);
            if (remote) await ipc.SendAsync(ct, "set_property", "http-header-fields",
                new[] { "Authorization: Bearer " + bearer });
            await ipc.SendAsync(ct, "loadfile", source);
            for (int i = 0; i < 100; i++)
            {
                if ((await ipc.SendAsync(ct, "get_property", "time-pos")).ValueKind == JsonValueKind.Number)
                    return ipc;
                await Task.Delay(100, ct);
            }
            throw new Exception("mpv could not load " + (remote ? "HTTPS stream" : "test file"));
        }

        async Task<double> Position(MpvIpc player) => (await player.SendAsync(ct, "get_property", "time-pos")).GetDouble();
        async Task<bool> Paused(MpvIpc player) => (await player.SendAsync(ct, "get_property", "pause")).GetBoolean();
        try
        {
            using var h = await Open(path, false);
            using var g = await Open(url, true);
            async Task Follow(string label, bool paused, bool buffering = false)
            {
                for (int i = 0; i < 35; i++)
                {
                    await Task.Delay(125, ct);
                    await host.UpdateAsync(h, await Position(h), await Paused(h), buffering, ct);
                    await guest.UpdateAsync(g, await Position(g), await Paused(g), false, ct);
                    if (i > 5 && await Paused(g) == paused && Math.Abs(await Position(h) - await Position(g)) < (paused ? 0.11 : 0.5))
                    {
                        Console.WriteLine($"PASS {label} host={await Position(h):F2} guest={await Position(g):F2}");
                        return;
                    }
                }
                throw new Exception(label);
            }
            await h.SendAsync(ct, "set_property", "pause", false);
            await Follow("play", false);
            await h.SendAsync(ct, "set_property", "pause", true);
            await Follow("pause", true);
            await h.SendAsync(ct, "seek", 18, "absolute+exact");
            await Follow("seek", true);
            if (await Position(g) < 17) throw new Exception("seek target");
            await Follow("buffering state", true, true);
            await h.SendAsync(ct, "set_property", "pause", false);
            await Follow("resume", false);
            await g.SendAsync(ct, "seek", 4, "absolute+exact");
            await Follow("drift correction", false);
            await host.StopAsync();
            await Task.Delay(400, ct);
            if (guest.Session != 0) throw new Exception("guest stop");
        }
        finally
        {
            foreach (var p in players)
            {
                if (!p.HasExited) { p.Kill(); p.WaitForExit(); }
                p.Dispose();
            }
        }
    }
}
