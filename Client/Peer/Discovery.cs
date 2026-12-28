using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Peer;

// Multiple independent hosts can listen on the same local multicast group.
// A query contains a fresh challenge, never the room code.
internal sealed class Discovery : IAsyncDisposable
{
    private const int Port = 46178;
    private static readonly IPAddress Group = IPAddress.Parse("239.255.87.42");
    private readonly UdpClient listener = new(AddressFamily.InterNetwork);
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;

    public Discovery(string code, PeerAddress host, IPAddress? local = null)
    {
        try
        {
            listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            listener.JoinMulticastGroup(Group, local ?? LanAddress.Find("auto")?.Address ?? IPAddress.Any);
            worker = AnswerAsync(code, host, stop.Token);
        }
        catch { listener.Dispose(); throw; }
    }

    private static byte[] Proof(string code, string message) =>
        HMACSHA256.HashData(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(message));

    private async Task AnswerAsync(string code, PeerAddress host, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var packet = await listener.ReceiveAsync(token);
                var sender = packet.RemoteEndPoint;
                if (packet.Buffer.Length != 37 || !(LanAddress.IsPrivate(sender.Address) || IPAddress.IsLoopback(sender.Address)))
                    continue;
                var query = Encoding.ASCII.GetString(packet.Buffer);
                if (!query.StartsWith("W2G1?") || !query[5..].All(Uri.IsHexDigit)) continue;
                var body = $"{query}|{host.Endpoint.Port}|{host.Pin}";
                var answer = Encoding.ASCII.GetBytes($"{body}|{Convert.ToHexString(Proof(code, body))}");
                await listener.SendAsync(answer, sender, token);
                await Task.Delay(50, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException) { }
    }

    public static async Task<PeerAddress?> FindAsync(string code, IPAddress? local = null)
    {
        if (!PeerAddress.ValidCode(code)) return null;
        if (local != null) return await QueryAsync(code, local, CancellationToken.None);

        // A VPN or virtual switch may be listed before the actual Wi-Fi adapter.
        using var stop = new CancellationTokenSource();
        var queries = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && i.SupportsMulticast)
            .SelectMany(i => i.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address).Where(LanAddress.IsPrivate).Distinct()
            .Select(ip => QueryAsync(code, ip, stop.Token)).ToList();
        while (queries.Count > 0)
        {
            var completed = await Task.WhenAny(queries);
            queries.Remove(completed);
            if (await completed is { } match)
            {
                stop.Cancel();
                await Task.WhenAll(queries);
                return match;
            }
        }
        return null;
    }

    private static async Task<PeerAddress?> QueryAsync(string code, IPAddress ip, CancellationToken token)
    {
        try { return await ProbeAsync(code, ip, token); }
        catch (SocketException) { return null; }
        catch (OperationCanceledException) { return null; }
    }

    private static async Task<PeerAddress?> ProbeAsync(string code, IPAddress ip, CancellationToken token)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        if (ip != null)
        {
            udp.Client.Bind(new IPEndPoint(ip, 0));
            udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
        }
        udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);
        var query = "W2G1?" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(850);
            await udp.SendAsync(Encoding.ASCII.GetBytes(query), new IPEndPoint(Group, Port));
            try
            {
                while (true)
                {
                    var response = await udp.ReceiveAsync(timeout.Token);
                    if (response.Buffer.Length > 180) continue;
                    var parts = Encoding.ASCII.GetString(response.Buffer).Split('|');
                    if (parts.Length != 4 || parts[0] != query || !ushort.TryParse(parts[1], out var port) || port == 0 ||
                        parts[2].Length != 64 || !parts[2].All(Uri.IsHexDigit) || parts[3].Length != 64 || !parts[3].All(Uri.IsHexDigit)) continue;
                    var proof = Proof(code, $"{query}|{parts[1]}|{parts[2]}");
                    if (CryptographicOperations.FixedTimeEquals(proof, Convert.FromHexString(parts[3])))
                        return new PeerAddress(new IPEndPoint(response.RemoteEndPoint.Address, port), parts[2]);
                }
            }
            catch (OperationCanceledException) { }
        }
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        await worker;
        listener.Dispose();
        stop.Dispose();
    }
}
