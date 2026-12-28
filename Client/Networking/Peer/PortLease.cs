using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Watch2Gether.Shared;

namespace Watch2Gether.Client.Networking.Peer;

// RFC 6887 PCP and RFC 6886 NAT-PMP TCP mapping. Only the explicit internet hosting option contacts
// the local gateway. A short lease expires even if the app is terminated.
internal sealed class PortLease : IAsyncDisposable
{
    private readonly UdpClient udp;
    private readonly int localPort;
    private readonly CancellationTokenSource stop = new();
    private Task? refresh;
    private readonly byte[] nonce = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
    private bool pcp;
    private IPAddress? assigned;
    public IPEndPoint External { get; private set; } = null!;
    public bool Lost => refresh?.IsCompleted == true;

    private PortLease(UdpClient udp, int port)
    {
        this.udp = udp;
        localPort = port;
    }

    public static bool PublicAddress(IPAddress ip) => !LanAddress.IsPrivate(ip) &&
        ip.GetAddressBytes() switch
        {
            [0 or 127 or >= 224, _, _, _] or [169, 254, _, _] or [100, >= 64 and <= 127, _, _] or
            [192, 0, 0 or 2, _] or [198, 18 or 19, _, _] or [198, 51, 100, _] or [203, 0, 113, _] => false,
            [_, _, _, _] => true,
            [32, 1, 13, 184, ..] => false,
            [>= 32 and <= 63, ..] => true,
            _ => false
        };

    public static async Task<PortLease?> TryOpenAsync(IPEndPoint gateway, int port)
    {
        var socket = new UdpClient(AddressFamily.InterNetwork);
        var lease = new PortLease(socket, port);
        try
        {
            socket.Connect(gateway);
            (int Port, uint Lifetime) mapped;
            try
            {
                lease.pcp = true;
                mapped = await lease.MapAsync(0, 120, CancellationToken.None);
            }
            catch (IOException) when (lease.assigned == null)
            {
                lease.pcp = false;
                var address = await lease.ExchangeAsync([0, 0], 12, CancellationToken.None);
                lease.assigned = new IPAddress(address.AsSpan(8, 4));
                if (!PublicAddress(lease.assigned)) throw new IOException("Upstream NAT.");
                mapped = await lease.MapAsync(0, 120, CancellationToken.None);
            }
            lease.External = new IPEndPoint(lease.assigned!, mapped.Port);
            if (!PublicAddress(lease.External.Address))
            {
                await lease.MapAsync(0, 0, CancellationToken.None);
                throw new IOException("The router is behind another NAT.");
            }
            lease.refresh = lease.RefreshAsync(mapped.Lifetime);
            return lease;
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
        {
            await lease.DisposeAsync();
            return null;
        }
    }

    private async Task<byte[]> ExchangeAsync(byte[] message, int size, CancellationToken token)
    {
        foreach (int milliseconds in new[] { 250, 500, 1000 })
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(milliseconds);
            try
            {
                await udp.SendAsync(message, wait.Token);
                var bytes = (await udp.ReceiveAsync(wait.Token)).Buffer;
                if (bytes.Length != size || bytes[0] != message[0] || bytes[1] != 128 + message[1] ||
                    BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(2)) != 0)
                    throw new IOException("Router rejected mapping.");
                return bytes;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        }
        throw new IOException("Gateway unavailable.");
    }

    private async Task<(int Port, uint Lifetime)> MapAsync(int suggested, uint lifetime, CancellationToken token)
    {
        if (pcp) return await PcpAsync(suggested, lifetime, token);
        var message = new byte[12];
        message[1] = 2;
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(4), checked((ushort)localPort));
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(6), checked((ushort)suggested));
        BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(8), lifetime);
        var reply = await ExchangeAsync(message, 16, token);
        var port = BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(10));
        var ttl = BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(12));
        if (BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(8)) != localPort ||
            (lifetime > 0 && (port == 0 || ttl < 2))) throw new IOException("Invalid mapping.");
        return (port, ttl);
    }

    private async Task<(int Port, uint Lifetime)> PcpAsync(int suggested, uint lifetime, CancellationToken token)
    {
        byte[] request = new byte[60];
        request[0] = 2;
        request[1] = 1; // MAP
        BinaryPrimitives.WriteUInt32BigEndian(request.AsSpan(4), lifetime);
        var source = (IPEndPoint)udp.Client.LocalEndPoint!;
        source.Address.MapToIPv6().GetAddressBytes().CopyTo(request, 8);
        nonce.CopyTo(request, 24);
        request[36] = 6; // TCP
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(40), checked((ushort)localPort));
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(42), checked((ushort)suggested));
        assigned?.MapToIPv6().GetAddressBytes().CopyTo(request, 44);

        var reply = await ExchangeAsync(request, 60, token);
        var ttl = BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(4));
        int port = BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(42));
        var address = new IPAddress(reply.AsSpan(44, 16));
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (!reply.AsSpan(24, 12).SequenceEqual(nonce) || reply[36] != 6 ||
            BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(40)) != localPort ||
            (lifetime > 0 && (ttl < 2 || port == 0 || (assigned != null && !assigned.Equals(address)))))
            throw new IOException("Invalid PCP response.");
        assigned = address;
        return (port, ttl);
    }

    private async Task RefreshAsync(uint ttl)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(ttl, 120) / 2d), stop.Token);
                var result = await MapAsync(External.Port, 120, stop.Token);
                if (result.Port != External.Port) return;
                ttl = result.Lifetime;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException) { }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        if (refresh != null)
        {
            await refresh;
            try { await MapAsync(0, 0, CancellationToken.None); }
            catch (Exception e) when (e is IOException or SocketException) { }
        }
        stop.Dispose();
        udp.Dispose();
    }
}
