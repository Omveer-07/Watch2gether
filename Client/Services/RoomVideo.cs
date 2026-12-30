using System.Diagnostics;
using System.ComponentModel;

namespace Watch2Gether.Client.Services;

// One seekable representation per selection. Guests share the file, never their credentials.
internal sealed record Quality(string Name, int Width, int Height, int Kbps)
{
    public static readonly Quality[] Profiles =
    [
        new("Data Saver", 640, 360, 500),
        new("480p", 854, 480, 1000),
        new("720p", 1280, 720, 2200),
        new("1080p", 1920, 1080, 4500)
    ];

    public static Quality Fit(double uploadMbps, int guests)
    {
        // Reserve 20% for overhead, jitter and other users. Audio is 96 kb/s.
        double budget = uploadMbps * 800 / Math.Max(1, guests);
        return Profiles.LastOrDefault(p => p.Kbps + 96 <= budget) ?? Profiles[0];
    }
}

internal sealed class RoomVideo : IDisposable
{
    private DirectoryInfo? folder;

    public async Task<string> PrepareAsync(string source, Quality quality, CancellationToken token)
    {
        var mpv = MediaPlayerService.FindPlayer() ??
            throw new IOException("Reduced quality requires mpv on the host. Choose Original to continue.");
        folder ??= Directory.CreateTempSubdirectory("watch2gether-");
        var output = Path.Combine(folder.CreateSubdirectory(quality.Name).FullName, Path.GetFileNameWithoutExtension(source) + ".mp4");
        var start = new ProcessStartInfo(mpv)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "--no-config", "--no-terminal", "--no-ytdl", "--no-access-references",
                "--sub-auto=no", "--audio-file-auto=no", "--of=mp4", "--ofopts=movflags=+faststart",
                "--ovc=libx264", "--oac=aac", "--oacopts=b=96000", "--audio-channels=stereo",
                $"--ovcopts=preset=veryfast,crf=24,maxrate={quality.Kbps}k,bufsize={quality.Kbps * 2}k,g=48",
                $"--vf=lavfi=[scale='min({quality.Width},iw)':'min({quality.Height},ih)':force_original_aspect_ratio=decrease:force_divisible_by=2,format=yuv420p]",
                "--o=" + output, "--", Path.GetFullPath(source)
            }
        };
        try
        {
            using var encoder = Process.Start(start) ?? throw new IOException("Could not start mpv.");
            var stdout = encoder.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var stderr = encoder.StandardError.BaseStream.CopyToAsync(Stream.Null);
            try { await encoder.WaitForExitAsync(token); }
            catch (OperationCanceledException)
            {
                if (!encoder.HasExited) encoder.Kill(true);
                await encoder.WaitForExitAsync();
                throw;
            }
            await Task.WhenAll(stdout, stderr);
            if (encoder.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
                throw new IOException("Encoding failed. Check disk space and mpv encoder support, or choose Original.");
            return output;
        }
        catch (Win32Exception ex) { throw new IOException("Cannot run mpv. Choose Original.", ex); }
    }

    public void ReplaceWith(RoomVideo candidate)
    {
        Dispose();
        folder = candidate.folder;
        candidate.folder = null;
    }

    public void Dispose()
    {
        if (folder == null) return;
        try { folder.Delete(true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Temporary video could not be removed: {folder.FullName}");
        }
        folder = null;
    }
}
