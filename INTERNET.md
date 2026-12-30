# Optional relay rooms

Direct hosting needs none of the configuration below.

## Availability and participant controls

No public Watch2Gether relay has been provisioned. The software works with a
trusted operator's configured relay. Do not share copyrighted media without
authorization. The operator can see the stream and room membership.

1. Configure the trusted relay origin on both PCs using WATCH2GETHER_CLOUD_URL.
2. Choose **Settings > Optional cloud relay**. Check the displayed
   HTTPS origin before entering any secret. The mode applies to this process.
3. **Host Room** asks for your display name and the operator's host key.
   Alternatively set WATCH2GETHER_HOST_KEY only in the host process.
   Share the eight-character room code privately. Never send the key.
4. The guest chooses **Join Room**, enters a name and the code. The host
   confirms the request with **Y** or refuses with **N**, including during
   playback. Display names are self-asserted. Verify the guest separately.
5. Host **M** selects a movie, **P** starts it. In the terminal, **Space**
   pauses or resumes, **Left/Right** seek, **Up/Down** adjust local volume.
   Guest **Q** returns to the room and **P** rejoins. Host **Q** stops the
   shared session. **L** leaves the room. Losing the host closes the room.

For an operator-managed build, set the public relay origin when packaging
to avoid client configuration. The origin is public information.

```powershell
.\scripts\Package-Windows.ps1 -Version 0.3.0 -CloudUrl https://relay.example.org -OutputDirectory artifacts/configured
```

Use your own domain. Never embed credentials. A test operator can also set
WATCH2GETHER_CLOUD_URL to that HTTPS origin before launching the client,
or put it alone on the first line of cloud-url.txt beside the executable.
For a noninteractive connection check set WATCH2GETHER_SERVER to the HTTPS
origin and run `watch2gether --check-server`. Do not include /watch or /relay.
If no service is configured, local and LAN functionality remains available.

## How it works

A single ASP.NET Core relay owns one global room namespace. Both endpoints
connect outward over TCP 443, including on typical NAT and CGNAT connections.
Networks that block WebSocket upgrades can prevent access. No direct peer
connection or inbound connection to a participant is required.

SignalR handles room events and authoritative playback state. The host opens
only the selected file and plays it locally. It sends the filename and size
and waits on a separate authenticated WSS connection. For each requested
range the server sends a 12-byte binary offset/count header in network byte
order and the host returns at most 256 KiB of unchanged media. Zero count
is a heartbeat. Guests receive authenticated HTTPS 200, 206 or HEAD responses.
Single open-ended and suffix ranges work. Invalid or multiple ranges return
416. The relay never writes media to disk and never accepts a client file path.
It keeps a bounded request queue per movie. Each guest generates separate
upstream traffic. High latency reduces throughput because each movie has one
outstanding block at a time. The host may pre-encode the selected quality.
The relay reuses up to eight recent identical blocks per connected movie
(2 MiB maximum) in RAM. Guest authorization and bandwidth limits still apply.
The relay performs no encoding.

TLS terminates at the trusted server. This is not end-to-end encryption.
Range access permits an approved guest to save received bytes. Closing a room
cannot retract delivered media. Do not distribute media without permission.

## Limits and recovery

- The private host key is an operator capability shared with trusted hosts.
  There are no persistent user accounts. The key is checked for room creation.
  Only the creating connection controls selection and playback.
- One host and nine approved guests per room. Approval times out after 45 s.
  Membership is bound to the SignalR connection. A random 256-bit guest ticket
  allows a 60-second resume window after disconnect. Explicit leave invalidates
  it. Media grants are distinct per participant and rotate on rejoin or change.
- Interrupted guest transports retry after delays of 0, 2, 5, 10, 10 and 10 s.
  Rejoin obtains a fresh grant and a playback snapshot. Host buffering holds
  the guest. A lagging player seeks toward the host state. Long failures can
  require P or a manual rejoin. Host signaling loss closes the room. The
  separate media socket reconnects while the room remains active.
- Defaults are 10 rooms, 240 minutes per room, expiration checks every 5 s,
  40 Mbps aggregate media pacing, 240 HTTP requests per minute per IP,
  20 admissions per minute per IP and 600 other hub calls per minute per IP.
  Guests behind a shared NAT may share limits. A throughput cap does not
  replace monitoring total monthly transfer. The relay needs enough egress
  and the host needs enough upload for all guests.
- Rooms and tickets are in memory. Restarting the service clears all rooms.
  Scaling beyond one instance requires shared routing and state.

## Operator and test instructions

The source repository contains `deployment/README.md`, Dockerfile, Compose,
Caddyfile, a systemd unit and .env.example. Use the deployment guide on a
dedicated Linux host after approval. Use a public relay only after a staged
test and restrict access to trusted hosts. Keep port 5178 private.

From the source root on Windows run:

```powershell
dotnet build Watch2Gether.slnx -c Release
.\scripts\Test-Connection.ps1
.\scripts\Test-Relay.ps1
.\scripts\Test-Relay.ps1 -Playback -Expiry
```

Playback tests need mpv with lavfi and MPEG-4 encoding. To exercise the
reverse proxy set W2G_TEST_CADDY to an absolute Caddy executable path before
running the test. The test uses loopback, a temporary certificate pinned in
the test client, and no permanent certificate trust changes.

## Physical checks still pending

Use LAN-TEST.md for the separate LAN checklist. For internet testing use a
trusted staged relay and two PCs on different networks, ideally a mobile
hotspot behind CGNAT for one. Disable any VPN. Do not open participant ports.

- [ ] Test server connectivity from both clients over HTTPS.
- [ ] Create a room and reject one request. Rejoin with approval. Verify only
      the code is needed in addition to a display name on the configured guest.
- [ ] Play a host-only file. Confirm no local guest movie is needed. Verify
      seeking, independent volume, pause, late join, buffering and drift.
- [ ] Add up to nine guests and check that a tenth guest is refused.
- [ ] Interrupt guest networking for 25 seconds and verify fresh playback.
- [ ] Close the host and check the old code and HTTP grants stop working.
- [ ] Measure upload, relay egress and buffering under realistic load.
