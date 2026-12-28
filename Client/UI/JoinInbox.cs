using Microsoft.AspNetCore.SignalR.Client;

namespace Watch2Gether.Client.UI;

// SignalR callbacks update the queue. Only the foreground UI reads keys.
sealed class JoinInbox
{
    private readonly HubConnection connection;
    private readonly Dictionary<string, string> waiting = new();

    public JoinInbox(HubConnection connection)
    {
        this.connection = connection;
        connection.On<string, string>("JoinRequested", (id, name) =>
        {
            lock (waiting) waiting[id] = name;
        });
        connection.On<string>("RequestEnded", id =>
        {
            lock (waiting) waiting.Remove(id);
        });
    }

    private string? shownId;
    public string? Prompt
    {
        get
        {
            lock (waiting)
            {
                if (waiting.Count == 0) { shownId = null; return null; }
                var first = waiting.First();
                shownId = first.Key;
                return $"{first.Value} wants to join. Y approve / N deny";
            }
        }
    }

    public async Task<bool> HandleAsync(ConsoleKey? key)
    {
        if (shownId == null || key is not (ConsoleKey.Y or ConsoleKey.N)) return false;
        lock (waiting)
        {
            if (!waiting.Remove(shownId)) return true;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await connection.InvokeAsync("Decide", shownId, key == ConsoleKey.Y, timeout.Token);
        shownId = null;
        return true;
    }
}
