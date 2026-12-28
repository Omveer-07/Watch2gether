# New package: Omveer.Watch2Gether version 0.3.0

Target [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) on master.
Copy only the three YAML files from this directory's
`manifests/o/Omveer/Watch2Gether/0.3.0/` into the same path at the upstream root.
Review the [contributor checklist](https://github.com/microsoft/winget-pkgs/blob/master/doc/FirstContribution.md)
and complete any Microsoft CLA prompt personally. The 0.3.0 candidate includes the project MIT license.

## Publication hold

The older public 0.2.0 archive used Windows separators, which WinGet refused.
The new packager writes forward-slash ZIP names, checks them before manifest
generation, and keeps Windows paths in NestedInstallerFiles. The 0.3.0 URL
is pending publication. Do not submit a PR until the public download has
been tested. Rebuild the ZIP with the deployed HTTPS origin before release
for guest setup by code alone. Regenerate and revalidate the manifests after
any change to the ZIP. Confirm there is no existing PR or package version.

## Local verification

Run from the Watch2Gether root. Use a clean Windows test environment with
local manifests already enabled for the installation test.

```powershell
$dir = 'winget/manifests/o/Omveer/Watch2Gether/0.3.0'
winget validate --manifest $dir
winget show --id shinchiro.mpv --exact --source winget
winget install --manifest $dir
# Open a new shell outside the repository
watch2gether --version
watch2gether --find-mpv
watch2gether-server
# Stop the server with Ctrl+C
winget list Watch2Gether
# For the local manifest use the exact ID shown by winget list.
winget uninstall --id 'ARP\User\X64\Omveer.Watch2Gether__DefaultSource' --exact
```

## Proposed PR description

Adds Watch2Gether 0.3.0 for Windows x64 using the
[official release](https://github.com/Omveer-07/Watch2gether/releases/tag/v0.3.0).
The portable ZIP contains a self-contained .NET client and server.
WinGet provides the two command aliases and resolves shinchiro.mpv separately.

- [x] Checked for duplicate packages and pull requests.
- [x] One package version with three manifest files.
- [x] Passed winget validate and all three 1.28.0 JSON schemas.
- [ ] Verify the published SHA-256 and install from the public URL.
- [ ] Confirm both command aliases and native uninstall after publication.
- [ ] Confirm contributor agreement status and request approval before submission.
