using Watch2Gether.Client.Networking.Peer;

namespace Watch2Gether.Client.UI;

internal sealed class HostInvitations(PeerHost host, Func<string, bool>? copy = null)
{
    private bool visible;
    private int next;
    private PeerAddress? Lan => host.Addresses.FirstOrDefault(a => !PortLease.PublicAddress(a.Endpoint.Address));

    public IEnumerable<string> Lines(string code)
    {
        var lan = Lan;
        yield return $"LAN Code              {code}   [K] Copy code";
        yield return lan == null ? "                      [A] Copy same-PC invitation"
                                 : "                      [A] Copy LAN invitation";
        if (visible) yield return (lan ?? host.Local).Invite(code);

        var remote = host.RemoteAddresses.ToArray();
        if (host.Internet || remote.Length > 0)
        {
            yield return "";
            yield return "Internet Invitation   " + (remote.Length switch
            {
                0 => "Unavailable",
                1 => "[C] Copy invitation",
                _ => "[C] Copy invitation (press again for another address)"
            });
            if (visible)
                foreach (var address in remote) yield return address.Invite(code);
        }

        yield return "";
        yield return visible ? "[V] Hide invitations" : "[V] Show invitations";
        yield return "Share privately. Check the fingerprint and verify guests before approval.";
    }

    public bool Handle(ConsoleKey key, string code, out string? message)
    {
        message = null;
        string value;
        switch (key)
        {
            case ConsoleKey.V:
                visible = !visible;
                return true;
            case ConsoleKey.K:
                value = code;
                message = "LAN code copied.";
                break;
            case ConsoleKey.A:
                var lan = Lan;
                value = (lan ?? host.Local).Invite(code);
                message = lan == null ? "Same-PC invitation copied." : "LAN invitation copied.";
                break;
            case ConsoleKey.C:
                var remote = host.RemoteAddresses.ToArray();
                if (remote.Length == 0)
                {
                    message = "No internet invitation available.";
                    return true;
                }
                next %= remote.Length;
                value = remote[next].Invite(code);
                message = remote.Length == 1 ? "Internet invitation copied."
                    : $"Internet invitation {next + 1} of {remote.Length} copied.";
                next++;
                break;
            default:
                return false;
        }
        if (!(copy ?? CopyInvitation)(value)) message = "Clipboard unavailable. Press V to view invitations.";
        return true;
    }

    private static bool CopyInvitation(string invitation)
    {
        bool copied = false;
        var thread = new Thread(() =>
        {
            try { System.Windows.Clipboard.SetText(invitation); copied = true; }
            catch (System.Runtime.InteropServices.ExternalException) { }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return copied;
    }
}
