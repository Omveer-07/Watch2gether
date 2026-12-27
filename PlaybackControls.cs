using System.Text.Json;
using Spectre.Console;

static class PlaybackControls
{
    public static async Task RunAsync(MpvIpc ipc, CancellationToken token)
    {
        AnsiConsole.WriteLine("Space pause/resume   Left/Right seek 10s   Up/Down volume   Q stop");
        await AnsiConsole.Live(new Text("Loading...")).StartAsync(async display =>
        {
            while (true)
            {
                var paused = await ipc.SendAsync(token, "get_property", "pause");
                var position = await ipc.SendAsync(token, "get_property", "time-pos");
                var duration = await ipc.SendAsync(token, "get_property", "duration");
                var volume = await ipc.SendAsync(token, "get_property", "volume");

                var state = position.ValueKind != JsonValueKind.Number ? "Loading"
                    : paused.ValueKind == JsonValueKind.True ? "Paused" : "Playing";
                var level = volume.ValueKind == JsonValueKind.Number ? $"{volume.GetDouble():0}%" : "--";
                display.UpdateTarget(new Text($"{state}   {Time(position)} / {Time(duration)}   Volume {level}"));

                var key = await ReadKeyAsync(token);
                if (key == ConsoleKey.Q)
                {
                    await ipc.SendAsync(token, "quit");
                    return;
                }

                try
                {
                    switch (key)
                    {
                        case ConsoleKey.Spacebar:
                            await ipc.SendAsync(token, "cycle", "pause");
                            break;
                        case ConsoleKey.LeftArrow:
                        case ConsoleKey.RightArrow:
                            await ipc.SendAsync(token, "seek", key == ConsoleKey.RightArrow ? 10 : -10, "relative+exact");
                            break;
                        case ConsoleKey.UpArrow:
                        case ConsoleKey.DownArrow:
                            await ipc.SendAsync(token, "add", "volume", key == ConsoleKey.UpArrow ? 5 : -5);
                            break;
                    }
                }
                catch (MpvCommandException error)
                {
                    display.UpdateTarget(new Text(error.Message));
                    await Task.Delay(800, token);
                }
            }
        });
    }

    // Return periodically so the display refreshes even when no key is pressed.
    private static async Task<ConsoleKey?> ReadKeyAsync(CancellationToken token)
    {
        for (int i = 0; i < 5; i++)
        {
            if (Console.KeyAvailable)
            {
                return Console.ReadKey(intercept: true).Key;
            }
            await Task.Delay(50, token);
        }
        return null;
    }

    private static string Time(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            return "--:--:--";
        }

        var time = TimeSpan.FromSeconds(value.GetDouble());
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }
}
