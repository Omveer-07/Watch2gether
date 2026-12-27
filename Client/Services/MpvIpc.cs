using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Watch2Gether.Client.Services;

sealed class MpvIpc : IDisposable
{
    private readonly NamedPipeClientStream pipe;
    private readonly StreamReader reader;

    public MpvIpc(string name)
    {
        pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        reader = new StreamReader(pipe, Encoding.UTF8);
    }

    public Task ConnectAsync(CancellationToken token) => pipe.ConnectAsync(5000, token);

    // Send one command at a time. mpv can send events between a command and its reply.
    public async Task<JsonElement> SendAsync(CancellationToken token, params object[] command)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        var json = JsonSerializer.Serialize(new { command }) + "\n";
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(json), timeout.Token);

        while (true)
        {
            var line = await reader.ReadLineAsync(timeout.Token);
            if (line is null)
            {
                throw new EndOfStreamException("mpv disconnected.");
            }

            var reply = JsonSerializer.Deserialize<JsonElement>(line);
            if (reply.ValueKind != JsonValueKind.Object)
            {
                throw new IOException("Invalid mpv response.");
            }
            if (reply.TryGetProperty("event", out _))
            {
                continue;
            }

            if (!reply.TryGetProperty("error", out var result) || result.ValueKind != JsonValueKind.String)
            {
                throw new IOException("Missing mpv command result.");
            }
            var error = result.GetString();
            if (command[0] is "get_property" && error == "property unavailable")
            {
                return default; // The movie may still be loading.
            }
            if (error != "success")
            {
                throw new MpvCommandException($"mpv rejected {command[0]} ({error}).");
            }

            reply.TryGetProperty("data", out var data);
            return data;
        }
    }

    public void Dispose() => reader.Dispose();
}

sealed class MpvCommandException(string message) : Exception(message);
