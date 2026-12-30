using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Watch2Gether.Client.Models;
using Watch2Gether.Client.Services;

namespace Watch2Gether.Client.Networking.Peer;

// Native players do not all support certificate pinning or custom headers.
// A per-playback loopback URL exposes only the selected stream to the player.
internal sealed class PlayerBridge : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly HttpClient client;
    private readonly string route;
    private readonly string mime;
    private readonly string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string Url { get; private set; } = "";

    private PlayerBridge(string origin, PeerAddress? peer, Movie movie)
    {
        if (!movie.Route.StartsWith("/media/", StringComparison.Ordinal) ||
            !Guid.TryParseExact(movie.Route[7..], "D", out _))
            throw new InvalidDataException("Invalid media route.");
        route = movie.Route + (movie.Sync.UsingSaver ? "?quality=saver" : "");
        client = new HttpClient(peer?.Handler() ?? new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = new Uri(peer?.Origin ?? origin),
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", movie.Token);
        var extension = Path.GetExtension(movie.Name);
        if (extension.Length > 12 || !extension.Skip(1).All(char.IsAsciiLetterOrDigit)) extension = "";
        new FileExtensionContentTypeProvider().TryGetContentType("movie" + extension, out var type);
        mime = type?.StartsWith("video/") == true ? type : "application/octet-stream";
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0);
            options.Limits.MaxConcurrentConnections = 12;
        });
        app = builder.Build();
        app.MapMethods("/" + key + extension, ["GET", "HEAD"], ForwardAsync);
        Url = "/" + key + extension;
    }

    public static async Task<PlayerBridge> StartAsync(string origin, PeerAddress? peer, Movie movie, CancellationToken ct)
    {
        var bridge = new PlayerBridge(origin, peer, movie);
        try
        {
            await bridge.app.StartAsync(ct);
            bridge.Url = bridge.app.Urls.Single() + bridge.Url;
            return bridge;
        }
        catch { await bridge.DisposeAsync(); throw; }
    }

    private async Task ForwardAsync(HttpContext context)
    {
        var req = context.Request;
        var response = context.Response;
        if (req.Host.Host != "127.0.0.1" || req.Headers.ContainsKey("Origin"))
        {
            response.StatusCode = 403;
            return;
        }

        using var request = new HttpRequestMessage(new HttpMethod(req.Method), route);
        if (req.Headers.TryGetValue("Range", out var range))
        {
            if (!RangeHeaderValue.TryParse(range.ToString(), out var parsed))
            {
                response.StatusCode = 416;
                return;
            }
            request.Headers.Range = parsed;
        }
        try
        {
            using var upstream = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
            response.StatusCode = (int)upstream.StatusCode;
            response.Headers.CacheControl = "private, no-store";
            response.Headers.AcceptRanges = "bytes";
            if (upstream.Content.Headers.ContentRange is { } cr) response.Headers.ContentRange = cr.ToString();
            if (!upstream.IsSuccessStatusCode) return;
            response.ContentType = mime;
            response.ContentLength = upstream.Content.Headers.ContentLength;
            if (!HttpMethods.IsHead(req.Method))
                await upstream.Content.CopyToAsync(response.Body, context.RequestAborted);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            if (response.HasStarted) context.Abort();
            else { response.Clear(); response.StatusCode = 502; }
        }
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.StopAsync(TimeSpan.FromSeconds(2));
        await app.DisposeAsync();
    }
}
