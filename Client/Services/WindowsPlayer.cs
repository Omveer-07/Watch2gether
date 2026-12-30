using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.UI;

namespace Watch2Gether.Client.Services;

// Windows Media Foundation through WPF. No external player or codec pack required
// for formats supported by the installed Windows media components.
internal static class WindowsPlayer
{
    public static Task<string?> PlayAsync(string source, PlaybackSync? sync, JoinInbox? inbox, CancellationToken ct, Action<double>? observe = null)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { result.TrySetResult(Run(source, sync, inbox, ct, observe)); }
            catch (Exception e) { result.TrySetResult($"Windows playback failed. {e.Message}"); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static string? Run(string source, PlaybackSync? sync, JoinInbox? inbox, CancellationToken ct, Action<double>? observe = null)
    {
        var video = new MediaElement { LoadedBehavior = MediaState.Manual, Volume = 0.8 };
        var window = new Window { Title = "Watch2Gether", Content = video, Width = 960, Height = 580,
            Background = System.Windows.Media.Brushes.Black };
        bool guest = sync is { Hosting: false };
        bool ready = false, paused = guest, busy = false, closed = false;
        string? message = null, prompt = null;
        var started = DateTime.UtcNow;
        long lastSeek = -1000;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };

        void Pause(bool value)
        {
            paused = value;
            if (paused) video.Pause(); else video.Play();
        }
        void Finish(string? error = null)
        {
            if (closed) return;
            message = error;
            window.Close();
        }
        void Control(ConsoleKey key)
        {
            switch (key)
            {
                case ConsoleKey.Q: Finish(); break;
                case ConsoleKey.UpArrow: video.Volume = Math.Min(1, video.Volume + .05); break;
                case ConsoleKey.DownArrow: video.Volume = Math.Max(0, video.Volume - .05); break;
                case ConsoleKey.Spacebar when !guest: Pause(!paused); break;
                case ConsoleKey.RightArrow when !guest:
                case ConsoleKey.LeftArrow when !guest:
                    video.Position = TimeSpan.FromSeconds(Math.Max(0, video.Position.TotalSeconds +
                        (key == ConsoleKey.RightArrow ? 10 : -10)));
                    break;
            }
        }
        window.KeyDown += (_, e) =>
        {
            var key = System.Windows.Input.KeyInterop.VirtualKeyFromKey(e.Key);
            Control((ConsoleKey)key);
        };
        video.MediaFailed += (_, _) => Finish("Windows cannot decode this stream. Try an H.264/AAC MP4 or use optional mpv.");
        video.MediaEnded += (_, _) => Finish();
        video.MediaOpened += (_, _) => { ready = true; Pause(paused); };
        window.Closed += (_, _) =>
        {
            closed = true;
            timer.Stop();
            video.Close();
            window.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        };
        timer.Tick += async (_, _) =>
        {
            if (ct.IsCancellationRequested) { Finish(); return; }
            if (busy || closed) return;
            busy = true;
            try
            {
                var incoming = inbox?.Prompt;
                if (incoming != prompt && incoming != null) Console.WriteLine(incoming);
                prompt = incoming;
                if (!Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var key = Console.ReadKey(true).Key;
                    if (inbox == null || !await inbox.HandleAsync(key)) Control(key);
                }
                if (closed) return;
                if (guest) sync!.ObserveBuffering(video.IsBuffering);
                if (!ready)
                {
                    if ((DateTime.UtcNow - started).TotalSeconds > 25) Finish("Timed out opening the stream.");
                    return;
                }
                var position = video.Position.TotalSeconds;
                observe?.Invoke(position);
                if (sync?.Hosting == true)
                    await sync.UpdateHostAsync(position, paused, video.IsBuffering, ct);
                else if (sync?.GuestState is { Session: > 0 } state)
                {
                    bool hold = state.Paused || state.Buffering;
                    if (!video.IsBuffering)
                    {
                        double target = state.PositionAt(DateTimeOffset.UtcNow);
                        if (Math.Abs(target - position) > (hold ? 0.1 : 0.3) && Environment.TickCount64 - lastSeek >= 750)
                        {
                            video.Position = TimeSpan.FromSeconds(target);
                            lastSeek = Environment.TickCount64;
                        }
                    }
                    if (hold != paused) Pause(hold);
                }
                if (!closed)
                    window.Title = $"Watch2Gether | {(video.IsBuffering ? "Buffering" : paused ? "Paused" : "Playing")} | {video.Position:hh\\:mm\\:ss} | {video.Volume:P0}";
            }
            catch (Exception e) { Finish(ct.IsCancellationRequested ? null : e.Message); }
            finally { busy = false; }
        };
        Console.WriteLine("Windows player | Space pause, arrows seek/volume, Q close. Guests follow the host.");
        if (observe != null)
        {
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            window.Opacity = 0;
            video.IsMuted = true;
        }
        window.Show();
        video.Source = new Uri(source);
        video.Play();
        timer.Start();
        Dispatcher.Run();
        return message;
    }
}
