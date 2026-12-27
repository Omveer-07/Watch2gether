using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Watch2Gether.Shared;

static class LanAddress
{
    public static UnicastIPAddressInformation? Find(string requested)
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
            .Select(adapter => adapter.GetIPProperties())
            .OrderByDescending(properties => properties.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(properties => properties.UnicastAddresses)
            .Where(info => IsPrivate(info.Address));

        return addresses.FirstOrDefault(info =>
            requested.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
            info.Address.ToString() == requested);
    }

    public static IPNetwork Subnet(UnicastIPAddressInformation info)
    {
        var network = info.Address.GetAddressBytes();
        var mask = info.IPv4Mask.GetAddressBytes();
        for (var i = 0; i < network.Length; i++)
            network[i] &= mask[i];
        return new IPNetwork(new IPAddress(network), info.PrefixLength);
    }

    public static bool IsPrivate(IPAddress ip) => ip.GetAddressBytes() switch
    {
        [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _] => true,
        _ => false
    };
}
