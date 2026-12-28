# New package: Omveer.Watch2Gether version 0.2.0

Target [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) on master.
Copy only the three YAML files from this directory's
`manifests/o/Omveer/Watch2Gether/0.2.0/` into the same path at the upstream root.
Review the [contributor checklist](https://github.com/microsoft/winget-pkgs/blob/master/doc/FirstContribution.md)
and complete any Microsoft CLA prompt personally. Confirm the project license
before submission. The repository has no declared license, so the manifest uses
`Unknown`. The third-party notices cover dependencies only.

## Local verification

Run from the Watch2Gether root. Use a clean Windows test environment with
local manifests already enabled for the installation test.

```powershell
$dir = 'winget/manifests/o/Omveer/Watch2Gether/0.2.0'
winget validate --manifest $dir
winget show --id shinchiro.mpv --exact --source winget
winget install --manifest $dir
# Open a new shell outside the repository
watch2gether --version
watch2gether --find-mpv
watch2gether-server
# Stop the server with Ctrl+C
winget uninstall --id Omveer.Watch2Gether --exact
```

## Proposed PR description

Adds Watch2Gether 0.2.0 for Windows x64 using the
[official release](https://github.com/Omveer-07/Watch2gether/releases/tag/v0.2.0).
The portable ZIP contains a self-contained .NET client and server.
WinGet provides the two command aliases and resolves shinchiro.mpv separately.

- [x] Checked for duplicate packages and pull requests.
- [x] One package version with three manifest files.
- [x] Passed winget validate and all three 1.28.0 JSON schemas.
- [x] Verified the public ZIP SHA-256, both nested paths, client version in CMD
  and PowerShell with temporary aliases, external mpv detection and SignalR Ping/Pong.
- [ ] Native local manifest install and uninstall. LocalManifestFiles was disabled on the test PC.
- [ ] Confirm contributor agreement status.
