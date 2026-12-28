using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.Http.Connections;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Watch2Gether.Client.Peer;

// The invitation authenticates one ephemeral certificate, not the OS trust store.
internal sealed record PeerAddress(IPEndPoint Endpoint, string Pin)
{
    public string Origin => $"https://{Endpoint}";
    public string Invite(string code) => $"W2G1|{code}|{Endpoint}|{Pin}";

    public static bool Parse(string text, out string code, out PeerAddress? address)
    {
        code = "";
        address = null;
        var parts = string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Split('|');
        if (parts.Length != 4 || parts[0] != "W2G1" ||
            !ValidCode(parts[1]) || !IPEndPoint.TryParse(parts[2], out var endpoint) ||
            endpoint.Port == 0 || endpoint.Address.Equals(IPAddress.Any) ||
            endpoint.Address.Equals(IPAddress.IPv6Any) || endpoint.Address.IsIPv6Multicast ||
            endpoint.Address.IsIPv6LinkLocal || endpoint.Address.IsIPv4MappedToIPv6 ||
            endpoint.Address.GetAddressBytes() is [>= 224, _, _, _] ||
            parts[3].Length != 64 || !parts[3].All(Uri.IsHexDigit)) return false;
        address = new PeerAddress(endpoint, parts[3].ToUpperInvariant());
        code = parts[1];
        return true;
    }

    public static bool ValidCode(string code) => code.Length == 8 &&
        code.All(c => "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".Contains(c));

    private bool Matches(X509Certificate? certificate) =>
        certificate != null && certificate.GetCertHashString(HashAlgorithmName.SHA256) == Pin;

    public HttpClientHandler Handler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        ServerCertificateCustomValidationCallback = (_, cert, _, _) => Matches(cert)
    };

    public HubConnection Connect(bool guest)
    {
        var builder = new HubConnectionBuilder().WithUrl(Origin + "/watch", options =>
        {
            // No redirects or third-party signaling. Send credentials only after TLS pinning.
            options.Transports = HttpTransportType.WebSockets;
            options.SkipNegotiation = true;
            options.WebSocketConfiguration = socket =>
            {
                socket.Proxy = null;
                socket.RemoteCertificateValidationCallback = (_, cert, _, _) => Matches(cert);
            };
        }).WithKeepAliveInterval(TimeSpan.FromSeconds(5)).WithServerTimeout(TimeSpan.FromSeconds(20));
        if (guest) builder.WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)]);
        return builder.Build();
    }
}
