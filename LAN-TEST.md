# LAN verification | Windows x64 | 2026-12-28

**Two physical PCs still need verification.** The local test used two SignalR clients on
one Windows PC, a generated 60-second clip and headless mpv. The host used loopback
and the guest used the address selected by LAN auto detection. The test harness used
the live server, production playback synchronization and named pipe code. It did not
exercise the interactive menus or send packets through a second network adapter.

## Local results

- The server bound 127.0.0.1 and the active Wi-Fi IPv4 address 192.168.1.9/24
  on TCP 5178. The client received Pong on the LAN address.
- Host creation, six-character code, invalid code rejection, join and movie selection passed.
  The LAN client could neither host nor update shared playback.
- A request without a credential returned HTTP 403. An authorized request for
  bytes 200000 through 200255 returned HTTP 206 and 256 bytes.
- Guest mpv reported the LAN HTTP media URL and decoded the generated clip.
  Its working directory stayed empty. It had no separate movie copy, but the same
  Windows account could access the host file. Physical guest isolation remains untested.
- Sample host/guest positions in seconds were 0.85/0.60 playing, 0.85/0.85 paused,
  18.00/18.00 after seeking, 18.80/18.70 after resume, and 19.65/19.70 after
  deliberately introducing drift. These are individual samples.
- After a guest WebSocket interruption SignalR reconnected. The harness rejoined,
  received a new credential, verified the old one returned 403 and resumed at
  20.65/20.65. Stop, host disconnection, room closure and access revocation passed.
- A separate loopback relay rejected guest traffic for 25 seconds. Production
  ServerConnection previously exhausted its retries after 17.1 seconds. With the
  two additional retries it reconnected after 27.1 seconds and the harness joined
  the existing room again. The published v0.2.0 client predates this change.
- Firewall profiles were enabled. Wi-Fi was Public. Public application exceptions
  existed for old and current source builds. No dedicated Private TCP 5178 rule
  was found. A local request cannot prove remote inbound access. No firewall
  commands or network profile changes were applied by the test harness.

## Two-PC checklist

Extract the **LAN test ZIP** on both PCs. Open PowerShell inside the extracted
Watch2Gether folder. Both machines need mpv. Run the following on each PC.

```powershell
.\Watch2Gether.exe --find-mpv
# Only if missing
# winget install --id shinchiro.mpv --exact --source winget
Get-NetConnectionProfile | Format-Table InterfaceAlias, NetworkCategory
```

Use the same trusted home network. HTTP carries media and room credentials
unencrypted. Keep router port forwarding off. If the host connection is Public,
stop and confirm it is a trusted network before selecting Private in Windows
network settings. Do not allow a Windows firewall prompt for public networks.
Review existing Watch2Gether.Server Public allowances in Windows Defender
Firewall with Advanced Security. A narrower rule does not revoke older rules.

### Host PC, Administrator PowerShell in the extracted folder

This example uses the observed host IP. Check it again after changing networks.
For an Ethernet host use the correct adapter instead of Wi-Fi.

```powershell
$nic = 'Wi-Fi'
$hostIP = '192.168.1.9'
if ((Get-NetConnectionProfile -InterfaceAlias $nic).NetworkCategory -ne 'Private') { throw 'Use a trusted Private network first.' }
if (!(Get-NetIPAddress -InterfaceAlias $nic -AddressFamily IPv4 -IPAddress $hostIP -ErrorAction SilentlyContinue)) { throw 'Check the host IP with ipconfig.' }
$guestIP = Read-Host 'Enter the guest IPv4 address from ipconfig on PC 2'
New-NetFirewallRule -Name 'Watch2Gether-LAN-Test' -DisplayName 'Watch2Gether LAN Test' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5178 -LocalAddress $hostIP -RemoteAddress $guestIP -Profile Private -Program (Resolve-Path .\Watch2Gether.Server.exe).Path
Get-NetFirewallRule -Name 'Watch2Gether-LAN-Test' | Get-NetFirewallPortFilter
```

### Host PC, normal PowerShell window 1

```powershell
$env:WATCH2GETHER_LAN = 'auto'
$env:WATCH2GETHER_PORT = '5178'
.\Watch2Gether.Server.exe
```

Check that Guest address matches the host IP used in the rule. If necessary
stop with Ctrl+C, set the LAN variable to the host IPv4 address and restart.

### Host PC, normal PowerShell window 2

```powershell
$env:WATCH2GETHER_SERVER = 'http://127.0.0.1:5178'
.\Watch2Gether.exe --check-server
.\Watch2Gether.exe
```

Choose Host Room, enter a name, note the code and press M. Pick an authorized
movie from the host Downloads folder that does not exist on PC 2.

### Guest PC, normal PowerShell

```powershell
$ip = '192.168.1.9'
$env:WATCH2GETHER_SERVER = "http://${ip}:5178"
Test-NetConnection $ip -Port 5178
Invoke-RestMethod $env:WATCH2GETHER_SERVER
.\Watch2Gether.exe --check-server
.\Watch2Gether.exe
```

Use the actual host IP. Expect TcpTestSucceeded True, the server greeting
and Received Pong. If TCP fails, check both addresses, the host rule, network
profiles and router client isolation. Choose Join Room and enter another name
and the code. Confirm all of the following before marking physical testing complete.

- [ ] Both names appear. Host P starts guest playback without copying a file.
- [ ] Host Space pauses and resumes, arrow keys seek, guest volume stays independent.
- [ ] Disconnect only guest Wi-Fi for 25 seconds. Restore it and check rejoin
      and playback position. If DHCP changes the guest IP, update the firewall rule.
- [ ] Host Q then L stops playback and closes the room. The old code fails.

Stop the server with Ctrl+C. Remove only the test rule in Administrator PowerShell.

```powershell
Remove-NetFirewallRule -Name 'Watch2Gether-LAN-Test'
```
