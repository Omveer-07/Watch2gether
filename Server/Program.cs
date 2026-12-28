using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.SignalR;
using System.Threading.RateLimiting;
using Watch2Gether.Server.Endpoints;
using Watch2Gether.Server.Hubs;
using Watch2Gether.Server.Services;
using Watch2Gether.Shared;

var builder = WebApplication.CreateBuilder(args);
if (!int.TryParse(builder.Configuration["WATCH2GETHER_PORT"] ?? "5178", out var port)
    || port is < 1 or > 65535)
{
    Console.Error.WriteLine("WATCH2GETHER_PORT must be between 1 and 65535.");
    Environment.ExitCode = 1;
    return;
}

var internet = new InternetSettings(builder.Configuration);
internet.Validate();
builder.Services.AddSingleton(internet);
builder.Services.AddSingleton<MediaBudget>();
if (internet.Enabled)
{
    builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
    builder.Services.AddHostedService<ExpirationService>();
    builder.Services.AddSingleton<HubLimits>();
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = 429;
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 240, Window = TimeSpan.FromMinutes(1) }));
    });
}
var requested = internet.Enabled ? null : builder.Configuration["WATCH2GETHER_LAN"];
var lan = string.IsNullOrWhiteSpace(requested) ? null : LanAddress.Find(requested);
if (!string.IsNullOrWhiteSpace(requested) && lan is null)
{
    Console.Error.WriteLine("No matching private LAN IPv4 address. Check WATCH2GETHER_LAN or unset it for local use.");
    Environment.ExitCode = 1;
    return;
}
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxConcurrentConnections = 256;
    options.Limits.MaxConcurrentUpgradedConnections = 128;
    options.Limits.MaxRequestBodySize = 65536;
    if (internet.Enabled && !internet.Proxy)
        options.Listen(IPAddress.Loopback, port, listen => listen.UseHttps());
    else
        options.Listen(IPAddress.Loopback, port);
    if (lan is not null)
        options.Listen(lan.Address, port);
});
builder.Services.AddSignalR(options =>
{
    if (internet.Enabled)
    {
        options.AddFilter<HubLimits>();
        options.MaximumReceiveMessageSize = 8192;
    }
    options.KeepAliveInterval = TimeSpan.FromSeconds(5);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(20);
});
builder.Services.AddSingleton<RoomManager>();

var app = builder.Build();
if (internet.Enabled)
{
    if (internet.Proxy)
    {
        // Kestrel listens exclusively on loopback behind the local TLS proxy.
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1
        });
    }
    app.UseRateLimiter();
    app.UseWebSockets();
    app.MapGet("/relay", async (HttpContext context, RoomManager rooms) =>
    {
        var header = context.Request.Headers.Authorization.ToString();
        var movie = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await rooms.ProducerAsync(header[7..]) : null;
        if (movie == null || !context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = 403;
            return;
        }
        await movie.AttachAsync(context);
    });
}
System.Net.IPNetwork? subnet = lan is null ? null : LanAddress.Subnet(lan);
app.Use(async (context, next) =>
{
    if (internet.Enabled)
    {
        if (!context.Request.IsHttps || context.Request.Headers.ContainsKey("Origin"))
        {
            context.Response.StatusCode = 403;
            return;
        }
        await next();
        return;
    }
    // Only native clients on loopback or the selected adapter's IPv4 subnet.
    var peer = context.Connection.RemoteIpAddress;
    var host = context.Request.Host.Host;
    var local = peer is not null && IPAddress.IsLoopback(peer);
    var onLan = peer is not null && subnet?.Contains(peer) == true;
    if ((!local && !onLan) || context.Request.Headers.ContainsKey("Origin") ||
        (host != "127.0.0.1" && host != "localhost" && host != lan?.Address.ToString()))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next();
});
app.MapGet("/", () => "Watch2Gether server is running.");
app.MapHub<WatchRoomHub>("/watch", options =>
{
    if (internet.Enabled)
        options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.WebSockets;
});
app.MapMethods("/media/{movieId:guid}", ["GET", "HEAD"], MediaEndpoint.ServeAsync);
if (internet.Enabled)
    Console.WriteLine($"Internet relay on loopback port {port}. TLS proxy: {internet.Proxy}");
else
    Console.WriteLine($"Host address: http://{IPAddress.Loopback}:{port}");
if (lan is not null)
    Console.WriteLine($"Guest address: http://{lan.Address}:{port}");
try
{
    app.Run();
}
catch (IOException error)
{
    Console.Error.WriteLine($"Could not listen on port {port}. Check the address and port. {error.Message}");
    Environment.ExitCode = 1;
}
