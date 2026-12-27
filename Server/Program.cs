using System.Net;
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

var requested = builder.Configuration["WATCH2GETHER_LAN"];
var lan = string.IsNullOrWhiteSpace(requested) ? null : LanAddress.Find(requested);
if (!string.IsNullOrWhiteSpace(requested) && lan is null)
{
    Console.Error.WriteLine("No matching private LAN IPv4 address. Check WATCH2GETHER_LAN or unset it for local use.");
    Environment.ExitCode = 1;
    return;
}
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(IPAddress.Loopback, port);
    if (lan is not null)
        options.Listen(lan.Address, port);
});
builder.Services.AddSignalR(options =>
{
    options.KeepAliveInterval = TimeSpan.FromSeconds(5);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(20);
});
builder.Services.AddSingleton<RoomManager>();

var app = builder.Build();
IPNetwork? subnet = lan is null ? null : LanAddress.Subnet(lan);
app.Use(async (context, next) =>
{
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
app.MapHub<WatchRoomHub>("/watch");
app.MapMethods("/media/{movieId:guid}", ["GET", "HEAD"], MediaEndpoint.ServeAsync);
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
