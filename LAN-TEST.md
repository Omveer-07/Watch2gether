# Watching on the same network

Use **Private LAN** for two PCs on the same home network. It starts an
encrypted room inside the host app. The separate server described below
has a different connection flow.

## Try a direct room

1. Put both PCs on the same trusted network. On each PC, open PowerShell
   and run `watch2gether --version` and `watch2gether --check-peer`.
   From an extracted ZIP, use `.\Watch2Gether.exe` in place of `watch2gether`.
2. Put a short H.264 MP4 in Downloads on the host PC only. Start the app
   on both PCs. If you changed modes, select **Settings > Direct P2P**.
3. On the host, choose **Host Room > Private LAN** and press **K**.
   On the guest, choose **Join Room** and paste the eight-character code.
4. Verify the request on the host and press **Y**. Both PCs should show
   the same people. Press **M**, select the clip, choose **Original** and
   press **P**. The guest should see the movie without a local copy.
5. Pause, seek and resume on the host. Change guest volume and check that
   host volume stays the same. Disconnect the guest briefly, reconnect
   and check that playback catches up. Leave on the host to close the room.

These are manual checks. Automated tests on one PC can't verify a physical
Wi-Fi network.

## When discovery fails

Press **A** on the host and send the full LAN invitation privately. If this
works, the guest can reach the host but multicast discovery failed. Discovery
uses IPv4 multicast to `239.255.87.42` on UDP 46178. Wi-Fi client isolation,
VPNs and multiple adapters can interfere.

If the app offers only a same-PC invitation, check `ipconfig` on the host.
Private LAN accepts loopback and the selected private IPv4 subnet. Check
the Windows network profile with `Get-NetConnectionProfile`. Allow the
host app on the intended private network. A local `--check-peer` success
doesn't test that firewall path.

The direct host normally chooses a free TCP port. To test a known port,
set `$env:WATCH2GETHER_PEER_PORT = '25178'` before launching the host.
While the room is open, run this on the guest.

```powershell
$hostIP = Read-Host 'Host private IPv4 address'
Test-NetConnection -ComputerName $hostIP -Port 25178
```

A successful TCP check confirms reachability. You still need the invitation
and host approval. Close the host shell to drop the temporary setting.

## Separate LAN server

Use this mode to test the standalone ASP.NET Core server or maintain an
existing setup. It uses HTTP on a trusted LAN and six-character room codes.
Keep it off the public internet. The server and host client must run on the
same PC, with access to the same Downloads folder.

Run the following commands from the extracted Windows package. In the first
host terminal, start the server and note the printed guest address.

```powershell
$env:WATCH2GETHER_LAN = 'auto'
$env:WATCH2GETHER_PORT = '5178'
.\Watch2Gether.Server.exe
```

For a specific adapter, replace `auto` with its private IPv4 address.
Without `WATCH2GETHER_LAN`, the server listens on loopback only.

In a second host terminal, run `.\Watch2Gether.exe` and choose
**Settings > Local / LAN host**, then **Host Room**. The menu uses
`127.0.0.1:5178` for this mode.

On the guest PC, test the printed address.

```powershell
$ip = Read-Host 'Server private IPv4 address'
$env:WATCH2GETHER_SERVER = "http://${ip}:5178"
Test-NetConnection -ComputerName $ip -Port 5178
.\Watch2Gether.exe --check-server
.\Watch2Gether.exe
```

Select **Settings > LAN guest**, enter the host address with port 5178
and choose **Join Room**. Enter the six-character code. The environment
variable configures the diagnostic command. Launching the menu still
starts in direct mode.

If Windows blocks this test, an administrator can allow just the guest PC
on the private profile. Run from the host's extracted folder.

```powershell
$guestIP = Read-Host 'Guest private IPv4 address'
New-NetFirewallRule -Name 'Watch2Gether-LAN-Test' -DisplayName 'Watch2Gether LAN Test' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5178 -RemoteAddress $guestIP -Profile Private -Program (Resolve-Path .\Watch2Gether.Server.exe).Path
```

Stop the server with Ctrl+C. If you created the test rule, remove it from
an administrator PowerShell window.

```powershell
Remove-NetFirewallRule -Name 'Watch2Gether-LAN-Test'
```
