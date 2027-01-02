# Archived relay tests for 0.3.0

These checks ran on Windows on 2026-12-28 against revision `951bc34`.
They describe a local candidate, not the current room limit or installer.
See the [0.5.0 measurements](RESULTS-0.5.0.md) for the nine-guest test.

## What ran locally

- The client and server built, exchanged SignalR messages and streamed
  authorized HTTP ranges. Tests covered malformed ranges, missing grants,
  invalid host credentials, guest control attempts and request limits.
- The relay admitted three guests and rejected a fourth under the limit
  used by that revision. The tests also covered host refusal, upload socket
  replacement, guest resume, token rotation, room closure and expiry.
- Two headless mpv processes played a generated clip. The guest followed
  pause, seek, buffering and resume operations over loopback.
- The Windows installer ran in isolation. Tests covered a simulated update,
  rejection of a damaged archive, playback, command resolution in CMD and
  PowerShell, and removal with PATH restored.
- A local WinGet install registered both aliases. Windows showed a security
  prompt when starting the server alias. The tester cancelled the prompt,
  so that launch remained unverified. The test package was removed.

## What the run didn't cover

The Linux archive was built and the proxy and Compose configuration checked.
Docker Engine and WSL were unavailable. This run didn't exercise Linux
hosting, public certificate issuance, physical LAN or internet playback.
No public relay or WinGet package was published as part of these checks.
