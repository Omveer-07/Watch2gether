using System.Security.Cryptography;
using System.Text;

namespace Watch2Gether.Server.Services;

public sealed class InternetSettings(IConfiguration config)
{
    public bool Enabled { get; } = config.GetValue<bool>("WATCH2GETHER_CLOUD");
    public bool Proxy { get; } = config.GetValue<bool>("WATCH2GETHER_PROXY");
    public int RoomMinutes { get; } = Math.Clamp(config.GetValue("WATCH2GETHER_ROOM_MINUTES", 240), 1, 720);
    public int MaxRooms { get; } = Math.Clamp(config.GetValue("WATCH2GETHER_MAX_ROOMS", 10), 1, 500);
    public int Mbps { get; } = Math.Clamp(config.GetValue("WATCH2GETHER_MBPS", 40), 1, 1000);
    private readonly string key = config["WATCH2GETHER_HOST_KEY"] ?? "";

    public void Validate()
    {
        if (Enabled && key.Length < 32)
            throw new InvalidOperationException("Set a random WATCH2GETHER_HOST_KEY of at least 32 characters.");
    }

    public bool Accepts(string? supplied) => Enabled && supplied != null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(supplied));
}

// One shared budget for all outgoing movie data, including separate Range requests.
public sealed class MediaBudget(InternetSettings settings)
{
    private readonly SemaphoreSlim turn = new(1, 1);
    public async Task ReserveAsync(int bytes, CancellationToken token)
    {
        await turn.WaitAsync(token);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(bytes * 8d / (settings.Mbps * 1_000_000)), token);
        }
        finally { turn.Release(); }
    }
}
