using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.Services;
using Watch2Gether.Shared;

static void Check(bool pass, string test)
{
    if (!pass) throw new InvalidOperationException(test);
    Console.WriteLine("PASS " + test);
}

var server = Path.GetFullPath(args[0]);
var temp = Directory.CreateTempSubdirectory("w2g-relay-");
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(110));
var ct = stop.Token;
using var rsa = RSA.Create(2048);
var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
var names = new SubjectAlternativeNameBuilder();
names.AddDnsName("localhost");
names.AddIpAddress(IPAddress.Loopback);
request.CertificateExtensions.Add(names.Build());
request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
var pfx = Path.Combine(temp.FullName, "tls.pfx");
var pem = Path.Combine(temp.FullName, "tls.pem");
var password = Guid.NewGuid().ToString("N");
File.WriteAllBytes(pfx, cert.Export(X509ContentType.Pfx, password));
File.WriteAllText(pem, cert.ExportCertificatePem());
var key = Guid.NewGuid().ToString("N");
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
var port = ((IPEndPoint)listener.LocalEndpoint).Port;
listener.Stop();
var url = $"https://127.0.0.1:{port}";
var start = new ProcessStartInfo("dotnet")
{
    ArgumentList = { server },
    CreateNoWindow = true,
    UseShellExecute = false,
    WorkingDirectory = temp.FullName
};
start.Environment["WATCH2GETHER_CLOUD"] = "true";
start.Environment["WATCH2GETHER_PROXY"] = "false";
start.Environment["WATCH2GETHER_HOST_KEY"] = key;
start.Environment["WATCH2GETHER_PORT"] = port.ToString();
start.Environment["WATCH2GETHER_ROOM_MINUTES"] = "1";
start.Environment["WATCH2GETHER_MBPS"] = "16";
start.Environment["Kestrel__Certificates__Default__Path"] = pfx;
start.Environment["Kestrel__Certificates__Default__Password"] = password;
start.Environment["Logging__LogLevel__Default"] = "Error";

// Pin only this test's ephemeral self-signed leaf. No changes to machine trust.
bool Pin(X509Certificate? peer, SslPolicyErrors errors) =>
    peer?.Equals(cert) == true && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0;
HttpClientHandler Handler() => new()
{
    UseProxy = false, ServerCertificateCustomValidationCallback = (_, peer, _, errors) => Pin(peer, errors)
};
void Configure(ClientWebSocketOptions options) =>
    options.RemoteCertificateValidationCallback = (_, peer, _, errors) => Pin(peer, errors);
HubConnection Connect() => new HubConnectionBuilder().WithUrl(url + "/watch", options =>
{
    options.HttpMessageHandlerFactory = _ => Handler();
    options.WebSocketConfiguration = Configure;
}).Build();

using var proxy = StartProxy();
using var process = Process.Start(start)!;
try
{
    using var http = new HttpClient(Handler()) { BaseAddress = new Uri(url) };
    for (int i = 0; ; i++)
    {
        try { await http.GetStringAsync("/", ct); break; }
        catch (HttpRequestException) when (i < 40 && !process.HasExited && proxy?.HasExited != true) { await Task.Delay(200, ct); }
    }
    using var origin = new HttpRequestMessage(HttpMethod.Get, "/");
    origin.Headers.Add("Origin", "https://example.org");
    Check((await http.SendAsync(origin, ct)).StatusCode == HttpStatusCode.Forbidden, "browser origin denied");
    Check((await http.GetAsync("/relay", ct)).StatusCode == HttpStatusCode.Forbidden, "anonymous relay denied");
    await using var host = Connect();
    await using var guest = Connect();
    var code = new TaskCompletionSource<string>();
    var requests = Channel.CreateUnbounded<string>();
    var movies = Channel.CreateUnbounded<(string Route, string Token)>();
    var expired = new TaskCompletionSource();
    var closed = new TaskCompletionSource();
    PlaybackSync? guestSync = null;
    host.On<string, string, string[]>("RoomUpdated", (value, _, _) => { code.TrySetResult(value); });
    host.On<string, string>("JoinRequested", (id, _) => { requests.Writer.TryWrite(id); });
    guest.On<string, string, string>("MovieAvailable", (_, route, token) =>
    {
        guestSync = new PlaybackSync(guest, route, false);
        movies.Writer.TryWrite((route, token));
    });
    guest.On<PlaybackState>("PlaybackChanged", state => guestSync?.Receive(state));
    host.On("Expired", () => { expired.TrySetResult(); });
    guest.On("RoomClosed", () => { closed.TrySetResult(); });
    await host.StartAsync(ct);
    await guest.StartAsync(ct);
    Check(await guest.InvokeAsync<string>("Ping", ct) == "Pong", "TLS SignalR");
    Check(await host.InvokeAsync<string?>("HostRoom", "h", ct) != null, "LAN host API denied");
    Check(await host.InvokeAsync<string?>("CreateInternetRoom", "h", "wrong", ct) != null, "wrong key denied");
    Check(await host.InvokeAsync<string?>("CreateInternetRoom", "h", key, ct) == null, "authenticated host");
    var room = await code.Task.WaitAsync(ct);
    Check(room.Length == 8, "eight-character code");
    Check(await guest.InvokeAsync<string?>("JoinRoom", room, "g", ct) != null, "no approval bypass");
    string Ticket() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    var resume = Ticket();
    Task<string?> Join(HubConnection who, string name, string ticket) =>
        who.InvokeAsync<string?>("RequestJoin", room.ToLowerInvariant(), name, ticket, ct);
    async Task Approve(HubConnection who, string name, string ticket, bool allow)
    {
        var result = Join(who, name, ticket);
        var id = await requests.Reader.ReadAsync(ct);
        Check(!result.IsCompleted, "approval pending");
        await host.InvokeAsync("Decide", id, allow, ct);
        Check((await result == null) == allow, allow ? "admitted" : "denied");
    }
    await Approve(guest, "g", resume, false);
    await Approve(guest, "g", resume, true);
    await using var other = Connect();
    await using var third = Connect();
    await using var fourth = Connect();
    foreach (var connection in new[] { other, third, fourth }) await connection.StartAsync(ct);
    await Approve(other, "two", Ticket(), true);
    await Approve(third, "three", Ticket(), true);
    Check(await Join(fourth, "four", Ticket()) == "Room full.", "three guest cap");
    await other.InvokeAsync("LeaveRoom", ct);
    Check(await host.InvokeAsync<string?>("SelectMovie", "anything.mp4", ct) != null, "cloud refuses disk paths");
    async Task Denied(Task invocation)
    {
        try { await invocation; throw new Exception("Expected rejection"); }
        catch (HubException) { Console.WriteLine("PASS unauthorized operation denied"); }
    }
    await Denied(guest.InvokeAsync("RegisterMovie", "movie.mkv", 100L, ct));
    await Denied(host.InvokeAsync("RegisterMovie", "../movie.mkv", 100L, ct));
    var bytes = args.Length >= 3 ? File.ReadAllBytes(args[1]) : RandomNumberGenerator.GetBytes(850000);
    var path = Path.Combine(temp.FullName, "host only.mkv");
    File.WriteAllBytes(path, bytes);
    var secret = await host.InvokeAsync<string>("RegisterMovie", "host only.mkv", (long)bytes.Length, ct);
    var movie = await movies.Reader.ReadAsync(ct);
    await Denied(guest.InvokeAsync("UpdatePlayback", movie.Route, 1L, 3d, true, false, true, ct));
    async Task<ClientWebSocket> Upload()
    {
        var socket = new ClientWebSocket();
        Configure(socket.Options);
        socket.Options.SetRequestHeader("Authorization", "Bearer " + secret);
        await socket.ConnectAsync(new Uri($"wss://127.0.0.1:{port}/relay"), ct);
        return socket;
    }
    async Task Pump(ClientWebSocket socket)
    {
        await using var file = File.OpenRead(path);
        try { await HostMediaConnection.RespondAsync(file, socket, ct); }
        catch (Exception e) when (e is IOException or WebSocketException or OperationCanceledException or ObjectDisposedException) { }
    }
    using var upload = await Upload();
    var pump = Pump(upload);
    async Task<HttpStatusCode> Read(string? bearer, string? range, byte[]? expected = null, bool head = false)
    {
        using var req = new HttpRequestMessage(head ? HttpMethod.Head : HttpMethod.Get, movie.Route);
        if (range != null) req.Headers.TryAddWithoutValidation("Range", range);
        if (bearer != null) req.Headers.Authorization = new("Bearer", bearer);
        using var response = await http.SendAsync(req, ct);
        if (expected != null)
        {
            Check(response.Content.Headers.ContentLength == expected.Length, "content length");
            if (!head)
            {
                var actual = await response.Content.ReadAsByteArrayAsync(ct);
                Check(expected.SequenceEqual(actual), "original bytes");
            }
        }
        return response.StatusCode;
    }
    Check(await Read(null, null) == HttpStatusCode.Forbidden, "anonymous media denied");
    Check(await Read(secret, null) == HttpStatusCode.Forbidden, "producer secret cannot read media");
    Check(await Read(movie.Token, null, bytes, true) == HttpStatusCode.OK, "HEAD");
    Check((int)await Read(movie.Token, "bytes=9999999999-") == 416, "unsatisfiable range");
    Check((int)await Read(movie.Token, "bytes=0-1,3-4") == 416, "multipart refused");
    Check((int)await Read(movie.Token, "bytes=-100", bytes[^100..]) == 206, "suffix range");
    Check((int)await Read(movie.Token, "bytes=100-300000", bytes[100..300001]) == 206, "multi-block range");
    var elapsed = Stopwatch.StartNew();
    Check(await Read(movie.Token, null, bytes) == HttpStatusCode.OK, "complete stream");
    Check(elapsed.Elapsed.TotalSeconds >= bytes.Length / 2_000_000d * 0.9, "bandwidth pacing");
    var hs = new PlaybackSync(host, movie.Route, true);
    if (args.Length >= 3)
        await PlaybackTest.RunAsync(args[2], pem, path, url + movie.Route, movie.Token, hs, guestSync!, ct);

    upload.Abort();
    await pump.WaitAsync(ct);
    await Task.Delay(5000, ct);
    using var replacement = await Upload();
    var nextPump = Pump(replacement);
    Check((int)await Read(movie.Token, "bytes=0-55", bytes[..56]) == 206, "media socket reconnect");
    var old = movie;
    await guest.StopAsync(ct);
    await Task.Delay(500, ct);
    await guest.StartAsync(ct);
    Check(await Join(guest, "g", resume) == null, "guest session resumed");
    movie = await movies.Reader.ReadAsync(ct);
    Check(movie.Token != old.Token && await Read(old.Token, null) == HttpStatusCode.Forbidden, "revoked old grant");
    Check((int)await Read(movie.Token, "bytes=0-19", bytes[..20]) == 206, "new media grant");
    var limited = false;
    for (int i = 0; i < 22; i++)
    {
        try { await fourth.InvokeAsync<string?>("RequestJoin", "missing", "g", Ticket(), ct); }
        catch (HubException e) when (e.Message.Contains("limit")) { limited = true; break; }
    }
    Check(limited, "admission rate limit");
    if (args.Contains("--expire"))
    {
        await expired.Task.WaitAsync(ct);
        Console.WriteLine("PASS automatic expiry");
    }
    else await host.StopAsync(ct);
    await closed.Task.WaitAsync(ct);
    Check(await Read(movie.Token, null) == HttpStatusCode.Forbidden, "room closure revokes access");
    await nextPump.WaitAsync(ct);
    var throttled = false;
    for (int i = 0; i < 245; i++)
    {
        using var result = await http.GetAsync("/", ct);
        if ((int)result.StatusCode == 429) { throttled = true; break; }
    }
    Check(throttled, "HTTP rate limit");
}
finally
{
    if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); }
    if (proxy != null && !proxy.HasExited) { proxy.Kill(); await proxy.WaitForExitAsync(); }
    temp.Delete(true);
}

Process? StartProxy()
{
    var binary = Environment.GetEnvironmentVariable("W2G_TEST_CADDY");
    if (string.IsNullOrEmpty(binary)) return null;
    using var local = new TcpListener(IPAddress.Loopback, 0);
    local.Start();
    var upstream = ((IPEndPoint)local.LocalEndpoint).Port;
    start.Environment["WATCH2GETHER_PROXY"] = "true";
    start.Environment["WATCH2GETHER_PORT"] = upstream.ToString();
    File.WriteAllText(Path.Combine(temp.FullName, "tls.key"), rsa.ExportPkcs8PrivateKeyPem());
    var config = File.ReadAllText("deployment/Caddyfile")
        .Replace("admin off", "admin off\n    auto_https off")
        .Replace("{$W2G_DOMAIN} {", $"https://127.0.0.1:{port} {{\n    bind 127.0.0.1\n    tls tls.pem tls.key")
        .Replace("127.0.0.1:5178", $"127.0.0.1:{upstream}");
    File.WriteAllText(Path.Combine(temp.FullName, "Caddyfile"), config);
    var info = new ProcessStartInfo(Path.GetFullPath(binary))
    {
        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = temp.FullName,
        ArgumentList = { "run", "--config", "Caddyfile" }
    };
    info.Environment["APPDATA"] = temp.FullName;
    info.Environment["XDG_DATA_HOME"] = temp.FullName;
    return Process.Start(info);
}
