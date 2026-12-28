# Watch2Gether 0.3.0 candidate verification

Local Windows checks on 2026-12-28. Build revision `951bc34`. No relay was
deployed, no tag created and no upstream submission made. The client ZIP has
no preset service origin. The original v0.2.0 release and tag are unchanged.

## Passed locally

- .NET 10 Release builds of client and server, SignalR smoke test on loopback.
- `scripts/Test-Relay.ps1` with synthetic random bytes. Direct Kestrel TLS
  and WSS with an ephemeral test certificate. The server refused browser
  origins, unauthenticated connections to the uploader, bad host credentials,
  legacy admission, unauthorized guest controls, host path input, access
  without a media grant, and access with an uploader token.
- Host denial and approval, eight-character code, three approved guests and
  rejection of a fourth. HTTPS HEAD, full file byte equality, ranged content,
  suffix requests, invalid ranges, pacing and IP request limits.
- Forced upload socket failure and replacement. Guest disconnect, fresh
  SignalR connection, resume ticket, previous grant rejection, new grant
  acceptance. Room closure and one-minute server expiration revoked grants.
- Two headless mpv processes using a generated video with host file playback
  and guest HTTPS playback. Observed pause, 18 s seek, simulated buffering
  state, resume, deliberate drift correction and stop. The local Caddy run
  used the deployment proxy directives with temporary loopback TLS settings.
  After correction the host and guest reported 19.90 and 19.95 seconds.
- Separate local regression with the legacy six-character room flow,
  Downloads selection, authenticated HTTP 206, guest reconnection and
  synchronized playback. No physical second computer participated.
- Caddy config adapted, Compose config validated, Linux x64 framework-dependent
  server published. Docker Engine and WSL were unavailable. Linux runtime
  and public ACME issuance were not tested.
- Isolated PowerShell installation, mocked online update, rejection of a
  damaged archive, CMD and PowerShell client execution, external mpv decode,
  packaged server Ping/Pong and removal with user PATH restored.
- WinGet validation and three Microsoft 1.28 JSON schemas passed. Local
  WinGet with an ephemeral loopback installer URL verified the hash and
  archive, installed 0.3.0, detected existing shinchiro.mpv and registered
  both aliases. A separate 0.2.0 installation already existed. The test
  shell prioritized WinGet links to check the client version in both shells.
  Server alias launch produced a Windows Open File security prompt. The
  prompt was canceled and the test package successfully removed. The
  original client remained installed. No scanner was disabled.
- The public microsoft/winget-pkgs search returned no Watch2Gether PR or
  package directory. Repeat that check at submission.

## Candidate files

The local directory `artifacts/releases/v0.3.0/` includes the six files listed
in SHA256SUMS.txt and the generated WinGet manifests. All six hashes matched.

| Archive | Bytes | SHA-256 |
| --- | ---: | --- |
| Watch2Gether-win-x64.zip | 77917092 | d92be44e6cfddf7d24da5fb5ce99b55f0e937c864711e0499301b292196a163f |
| Watch2Gether.Server-linux-x64.tar.gz | 43373 | 40ff1739fc2d986d61d286994b509f73796f7f8c33e9dd71288d5eb1a72b5d7c |

## Pending

Use [the deployment guide](../deployment/README.md), [internet test
checklist](../INTERNET.md) and [LAN checklist](../LAN-TEST.md).
Verify Linux containers, real TLS and DNS, interactive terminal behavior,
simultaneous multi-guest throughput, two physical LAN PCs, separate internet
networks including CGNAT, and WinGet server alias launch. Repackage with an
approved public HTTPS origin and regenerate the WinGet hashes before public
testing. The manifest URL refers to an unpublished version. Do not submit
until installation from the final public URL is confirmed and approved.
