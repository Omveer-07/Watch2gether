using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Watch2Gether.Server.Services;
using Watch2Gether.Server.Hubs;
using Watch2Gether.Server.Endpoints;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Peer;

internal sealed class PeerHost : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly X509Certificate2 certificate;
    public string HostKey { get; } = RoomManager.Secret();
    public PeerAddress Local { get; private set; } = null!;
    public List<PeerAddress> Addresses { get; } = new();
    private string status = "";
    public bool Internet { get; private set; }

    public IEnumerable<PeerAddress> RemoteAddresses => Addresses
        .Where(a => PortLease.PublicAddress(a.Endpoint.Address) &&
            !(lease?.Lost == true && lease.External.Equals(a.Endpoint)))
        .OrderByDescending(a => a.Endpoint.AddressFamily == AddressFamily.InterNetwork);

    public string Status => lease?.Lost == true ? "Router mapping lost. Rehost to obtain a new invitation." : status;
    public string? MoviePath { get; private set; }
    private Discovery? discovery;
    private PortLease? lease;

    private PeerHost(bool localOnly, bool internet)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Watch2Gether", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(6));
        // Schannel needs a key handle it can reopen. Do not add a trust root.
        certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null);

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection();
        builder.Logging.ClearProviders();
        builder.Configuration["WATCH2GETHER_CLOUD"] = "true";
        builder.Configuration["WATCH2GETHER_HOST_KEY"] = HostKey;
        builder.Configuration["WATCH2GETHER_MAX_ROOMS"] = "1";
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxConcurrentConnections = 48;
            options.Limits.MaxConcurrentUpgradedConnections = 24;
            options.Limits.MaxRequestBodySize = 8192;
            int port = 0;
            if (!localOnly && Environment.GetEnvironmentVariable("WATCH2GETHER_PEER_PORT") is { Length: > 0 } text &&
                (!int.TryParse(text, out port) || port is < 1024 or > 65535))
                throw new InvalidOperationException("Set WATCH2GETHER_PEER_PORT to 1024 through 65535.");
            if (localOnly) options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate));
            else options.ListenAnyIP(port, listen => listen.UseHttps(certificate));
        });
        builder.Services.AddSingleton(new InternetSettings(builder.Configuration));
        builder.Services.AddSingleton<MediaBudget>();
        builder.Services.AddSingleton<RoomManager>();
        builder.Services.AddSingleton<HubLimits>();
        builder.Services.AddHostedService<ExpirationService>();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 240, Window = TimeSpan.FromMinutes(1) }));
        });
        builder.Services.AddSignalR(options =>
        {
            options.AddFilter<HubLimits>();
            options.MaximumReceiveMessageSize = 8192;
            options.KeepAliveInterval = TimeSpan.FromSeconds(5);
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(20);
        });
        app = builder.Build();
        app.UseRateLimiter();
        var adapter = LanAddress.Find("auto");
        var subnet = adapter == null ? (System.Net.IPNetwork?)null : LanAddress.Subnet(adapter);
        app.Use(async (context, next) =>
        {
            var ip = context.Connection.RemoteIpAddress;
            if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
            bool allowed = ip != null && (internet || IPAddress.IsLoopback(ip) || subnet?.Contains(ip) == true);
            if (!allowed || !context.Request.IsHttps || context.Request.Headers.ContainsKey("Origin"))
                context.Response.StatusCode = 403;
            else await next();
        });
        app.MapHub<WatchRoomHub>("/watch", options => options.Transports = HttpTransportType.WebSockets);
        app.MapMethods("/media/{movieId:guid}", ["GET", "HEAD"], MediaEndpoint.ServeAsync);
    }

    public static async Task<PeerHost> StartAsync(bool internet, bool localOnly = false)
    {
        var host = new PeerHost(localOnly, internet) { Internet = internet };
        try
        {
            await host.app.StartAsync();
            var port = new Uri(host.app.Urls.Single()).Port;
            var pin = host.certificate.GetCertHashString(HashAlgorithmName.SHA256);
            host.Local = new PeerAddress(new IPEndPoint(IPAddress.Loopback, port), pin);
            if (localOnly) return host;

            var lan = LanAddress.Find("auto");
            if (lan != null) host.Addresses.Add(new(new(lan.Address, port), pin));
            if (internet)
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .Select(i => i.GetIPProperties()).ToList();
                foreach (var ip in interfaces.SelectMany(i => i.UnicastAddresses).Select(i => i.Address)
                    .Where(PortLease.PublicAddress).Distinct().OrderByDescending(ip => ip.AddressFamily == AddressFamily.InterNetwork).Take(3))
                    host.Addresses.Add(new(new(ip, port), pin));

                var gateway = interfaces.FirstOrDefault(i => i.UnicastAddresses.Any(a => a.Address.Equals(lan?.Address)))?
                    .GatewayAddresses.Select(g => g.Address).FirstOrDefault(LanAddress.IsPrivate);
                var manual = Environment.GetEnvironmentVariable("WATCH2GETHER_PUBLIC_ENDPOINT");
                if (!string.IsNullOrWhiteSpace(manual))
                {
                    if (!IPEndPoint.TryParse(manual, out var endpoint) || endpoint.Port == 0 || !PortLease.PublicAddress(endpoint.Address))
                        throw new InvalidOperationException("Use a public IP:port for WATCH2GETHER_PUBLIC_ENDPOINT.");
                    host.Addresses.Insert(0, new(endpoint, pin));
                }
                else if (gateway != null)
                    host.lease = await PortLease.TryOpenAsync(new(gateway, 5351), port);
                if (host.lease != null) host.Addresses.Add(new(host.lease.External, pin));
                if (!host.Addresses.Any(a => PortLease.PublicAddress(a.Endpoint.Address)))
                    host.status = "LAN only. No public endpoint found. Try another host, public IPv6 or manual TCP forwarding. CGNAT may block hosting.";
            }
            return host;
        }
        catch { await host.DisposeAsync(); throw; }
    }

    public void Announce(string code)
    {
        if (discovery != null) return;
        try { discovery = new Discovery(code, Local); }
        catch (SocketException) { status += " LAN discovery unavailable. Share the full invitation."; }
    }

    // Only the local UI has access to this method. No remote hub method accepts a file path.
    public async Task SelectAsync(string code, string path)
    {
        var rooms = app.Services.GetRequiredService<RoomManager>();
        await rooms.SelectOnDeviceAsync(code, path);
        MoviePath = path;
    }

    private bool disposed;
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        if (discovery != null) await discovery.DisposeAsync();
        if (lease != null) await lease.DisposeAsync();
        await app.Services.GetRequiredService<RoomManager>().CloseDeviceRoomsAsync();
        await app.StopAsync(TimeSpan.FromSeconds(3));
        await app.DisposeAsync();
        certificate.Dispose();
    }
}
