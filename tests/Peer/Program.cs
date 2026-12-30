using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR.Client;
using Watch2Gether.Client.Networking.Peer;
using Watch2Gether.Client.Services;
using Watch2Gether.Client.UI;
using Watch2Gether.Client.Models;
using Watch2Gether.Client.Networking;
using Watch2Gether.Shared;

static void Check(bool value, string label)
{
    if (!value) throw new InvalidOperationException(label);
    Console.WriteLine("PASS " + label);
}

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(150));
var ct = deadline.Token;
await using var first = await PeerHost.StartAsync(false, true);
await using var second = await PeerHost.StartAsync(false, true);
await using var host = first.Local.Connect(false);
await using var other = second.Local.Connect(false);
async Task<string> Create(HubConnection connection, PeerHost server)
{
    var code = new TaskCompletionSource<string>();
    connection.On<string, string, string[]>("RoomUpdated", (id, _, _) => { code.TrySetResult(id); });
    await connection.StartAsync(ct);
    Check(await connection.InvokeAsync<string?>("CreateInternetRoom", "Host", server.HostKey, ct) == null, "independent host");
    return await code.Task.WaitAsync(ct);
}
var room = await Create(host, first);
var room2 = await Create(other, second);
Check(first.Local.Endpoint.Port != second.Local.Endpoint.Port && room != room2, "two rooms");
Check(PeerAddress.Parse(first.Local.Invite(room), out var parsed, out var peer) &&
    parsed == room && peer == first.Local, "self-contained invitation");
var ipv6 = first.Local with { Endpoint = new IPEndPoint(IPAddress.Parse("2606:4700::1111"), 5000) };
Check(PeerAddress.Parse(ipv6.Invite(room).Insert(50, "\r\n"), out _, out var parsed6) && parsed6 == ipv6,
    "wrapped IPv6 invitation");
first.Addresses.Add(first.Local);
first.Addresses.Add(ipv6);
Check(first.RemoteAddresses.Single() == ipv6, "never advertise loopback for remote guests");
string? copied = null;
var panel = new HostInvitations(first, text => { copied = text; return true; });
string Screen() => string.Join("\n", panel.Lines(room));
Check(Screen().Contains("LAN Code") && Screen().Contains("Internet Invitation") &&
    !Screen().Contains("W2G1|") && !Screen().Contains(first.Local.Pin), "invitations hidden by default");
Check(panel.Handle(ConsoleKey.K, room, out _) && copied == room, "copy LAN code");
Check(panel.Handle(ConsoleKey.A, room, out _) && copied == first.Local.Invite(room), "copy LAN invitation");
Check(panel.Handle(ConsoleKey.C, room, out _) && copied == ipv6.Invite(room), "copy internet invitation");
Check(panel.Handle(ConsoleKey.V, room, out _) && Screen().Contains(ipv6.Invite(room)) &&
    Screen().Contains(first.Local.Invite(room)), "show invitations");
Check(panel.Handle(ConsoleKey.V, room, out _) && !Screen().Contains("W2G1|"), "hide invitations again");
Check(!panel.Handle(ConsoleKey.L, room, out _), "leave shortcut preserved");
var offline = new HostInvitations(second, _ => throw new Exception("unexpected clipboard write"));
Check(offline.Handle(ConsoleKey.C, room2, out var warning) && warning!.Contains("No internet"), "offline copy blocked");
Check(!PeerAddress.Parse("W2G1|ABCD1234|file:///bad|bad", out _, out _), "invalid invitation rejected");
await using (var bad = (first.Local with { Pin = second.Local.Pin }).Connect(true))
{
    try { await bad.StartAsync(ct); throw new Exception("accepted wrong certificate"); }
    catch (Exception e) when (e is HttpRequestException or System.Net.WebSockets.WebSocketException)
    { Console.WriteLine("PASS wrong certificate rejected"); }
}
await using (var discover = new Discovery(room, first.Local, IPAddress.Loopback))
await using (var another = new Discovery(room2, second.Local, IPAddress.Loopback))
{
    Check(await Discovery.FindAsync(room, IPAddress.Loopback) == first.Local, "multicast discovery");
    Check(await Discovery.FindAsync(room2, IPAddress.Loopback) == second.Local, "independent discovery");
}

Check(!PortLease.PublicAddress(IPAddress.Parse("100.72.1.4")) &&
    !PortLease.PublicAddress(IPAddress.Parse("192.168.1.2")) &&
    PortLease.PublicAddress(IPAddress.Parse("2606:4700:4700::1111")), "CGNAT, private IPv4 and global IPv6 classification");
using var gateway = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
async Task Gateway()
{
    var probe = await gateway.ReceiveAsync(ct);
    Check(probe.Buffer[0] == 2, "PCP first");
    await gateway.SendAsync(new byte[8], probe.RemoteEndPoint, ct);
    foreach (int opcode in new[] { 0, 2, 2, 2 })
    {
        var packet = await gateway.ReceiveAsync(ct);
        Check(packet.Buffer[1] == opcode, "gateway opcode " + opcode);
        var response = new byte[opcode == 0 ? 12 : 16];
        response[1] = (byte)(128 + opcode);
        if (opcode == 0) IPAddress.Parse("8.8.8.8").GetAddressBytes().CopyTo(response, 8);
        else
        {
            packet.Buffer.AsSpan(4, 2).CopyTo(response.AsSpan(8));
            var ttl = BinaryPrimitives.ReadUInt32BigEndian(packet.Buffer.AsSpan(8));
            if (ttl > 0)
            {
                BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(10), 48888);
                BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(12), 2);
            }
            else Console.WriteLine("PASS lease deletion requested");
        }
        await gateway.SendAsync(response, packet.RemoteEndPoint, ct);
    }
}
var simulate = Gateway();
await using (var lease = await PortLease.TryOpenAsync((IPEndPoint)gateway.Client.LocalEndPoint!, first.Local.Endpoint.Port))
{
    Check(lease?.External.Port == 48888, "simulated TCP NAT traversal");
    await Task.Delay(1350, ct);
}
await simulate.WaitAsync(ct);
async Task PcpGateway()
{
    for (int i = 0; i < 2; i++)
    {
        var packet = await gateway.ReceiveAsync(ct);
        var reply = packet.Buffer;
        Check(reply.Length == 60 && reply[0] == 2 && reply[1] == 1 && reply[36] == 6, "PCP MAP TCP");
        Check(BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(4)) == (i == 0 ? 120u : 0u), "PCP lifetime");
        reply[1] = 129;
        BinaryPrimitives.WriteUInt16BigEndian(reply.AsSpan(42), 55001);
        IPAddress.Parse("8.8.8.8").MapToIPv6().GetAddressBytes().CopyTo(reply, 44);
        await gateway.SendAsync(reply, packet.RemoteEndPoint, ct);
    }
}
var router = PcpGateway();
await using (var mapping = await PortLease.TryOpenAsync((IPEndPoint)gateway.Client.LocalEndPoint!, first.Local.Endpoint.Port))
    Check(mapping?.External.Port == 55001, "PCP address and port");
await router.WaitAsync(ct);
await using var guest = peer!.Connect(true);
await guest.StartAsync(ct);
var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
Check(await guest.InvokeAsync<string?>("RequestJoin", room2, "Guest", secret, ct) != null, "cross-room denial");
var approval = new TaskCompletionSource<string>();
var media = new TaskCompletionSource<(string Route, string Token)>();
var state = new TaskCompletionSource<PlaybackState>();
host.On<string, string>("JoinRequested", (id, _) => { approval.TrySetResult(id); });
guest.On<string, string, string>("MovieAvailable", (_, route, token) => { media.TrySetResult((route, token)); });
guest.On<PlaybackState>("PlaybackChanged", update => { state.TrySetResult(update); });
var joining = guest.InvokeAsync<string?>("RequestJoin", room, "Guest", secret, ct);
await host.InvokeAsync("Decide", await approval.Task.WaitAsync(ct), true, ct);
Check(await joining == null, "approval");
var temp = Directory.CreateTempSubdirectory("w2g-peer-");
try
{
    var data = RandomNumberGenerator.GetBytes(800000);
    var path = Path.Combine(temp.FullName, "test movie.mp4");
    await File.WriteAllBytesAsync(path, data, ct);
    await first.SelectAsync(room, path);
    var movie = await media.Task.WaitAsync(ct);
    using var http = new HttpClient(peer.Handler()) { BaseAddress = new Uri(peer.Origin) };
    Check((await http.GetAsync(movie.Route, ct)).StatusCode == HttpStatusCode.Forbidden, "no anonymous stream");
    http.DefaultRequestHeaders.Authorization = new("Bearer", movie.Token);
    http.DefaultRequestHeaders.Range = new(201, 510000);
    var bytes = await http.GetByteArrayAsync(movie.Route, ct);
    Check(bytes.SequenceEqual(data[201..510001]), "direct encrypted range byte equality");
    await host.InvokeAsync("UpdatePlayback", movie.Route, 1L, 33d, true, false, true, ct);
    var snapshot = await state.Task.WaitAsync(ct);
    Check(snapshot.Paused && snapshot.Position == 33, "playback synchronization");
    var sync = new PlaybackSync(guest, movie.Route, false);
    await using (var bridge = await PlayerBridge.StartAsync("", peer, new Movie("sample.mp4", movie.Route, movie.Token, sync), ct))
    {
        using var player = new HttpClient();
        player.DefaultRequestHeaders.Range = new(201, 510000);
        var bridged = await player.GetByteArrayAsync(bridge.Url, ct);
        Check(bridged.SequenceEqual(bytes), "loopback player proxy preserves ranges");
        Check((await player.GetAsync(new Uri(new Uri(bridge.Url), "/other"), ct)).StatusCode == HttpStatusCode.NotFound, "no arbitrary proxy");
    }
    if (args.Length > 0)
    {
        var selected = new TaskCompletionSource<(string Route, string Token)>();
        guest.On<string, string, string>("MovieAvailable", (_, route, token) => { selected.TrySetResult((route, token)); });
        await first.SelectAsync(room, Path.GetFullPath(args[0]));
        var clip = await selected.Task.WaitAsync(ct);
        var follower = new PlaybackSync(guest, clip.Route, false);
        guest.On<PlaybackState>("PlaybackChanged", follower.Receive);
        await using var player = await PlayerBridge.StartAsync("", peer, new Movie("clip.mp4", clip.Route, clip.Token, follower), ct);
        using var duration = CancellationTokenSource.CreateLinkedTokenSource(ct);
        duration.CancelAfter(TimeSpan.FromSeconds(18));
        var reached = new TaskCompletionSource();
        var play = WindowsPlayer.PlayAsync(player.Url, follower, null, duration.Token, position =>
        {
            if (position >= 3.0) reached.TrySetResult();
        });
        await host.InvokeAsync("UpdatePlayback", clip.Route, 1L, 3d, true, false, true, ct);
        await Task.WhenAny(reached.Task, play).WaitAsync(ct);
        duration.Cancel();
        var error = await play.WaitAsync(ct);
        Check(error == null && reached.Task.IsCompleted, "Windows guest playback and synchronized seek " + error);
    }
    await GroupTest.Run(second, other, room2, path, args.ElementAtOrDefault(1), ct);
    await host.InvokeAsync("LeaveRoom", ct);
    Check((await http.GetAsync(movie.Route, ct)).StatusCode == HttpStatusCode.Forbidden, "room revocation");
    Check(await other.InvokeAsync<string>("Ping", ct) == "Pong", "second room unaffected");
}
finally
{
    await first.DisposeAsync();
    temp.Delete(true);
}
