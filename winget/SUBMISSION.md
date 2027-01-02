# Checking the WinGet package

The repository contains manifests for `Omveer.Watch2Gether`. Generating
or validating them locally doesn't publish a package. For the P2P
prerelease, use the [PowerShell installer](../README.md#install-on-each-pc).

## Check the public source first

```powershell
winget source update --name winget
winget search --id Omveer.Watch2Gether --exact --source winget
winget show --id Omveer.Watch2Gether --exact --source winget --versions
```

Check [existing pull requests](https://github.com/microsoft/winget-pkgs/pulls?q=is%3Apr+Watch2Gether)
and the upstream manifest tree before preparing a submission. Search open
and closed requests. If an existing request covers the same version, follow
that request.

## Verify the archive

Run from the repository root in PowerShell. The example uses the 0.5.0
testing prerelease. For a stable release, use the matching tag and manifest
directory. Always verify the actual download.

```powershell
$version = '0.5.0'
$dir = "winget/manifests/o/Omveer/Watch2Gether/$version"
$url = "https://github.com/Omveer-07/Watch2gether/releases/download/v$version/Watch2Gether-win-x64.zip"
$zip = Join-Path $env:TEMP "Watch2Gether-$version-win-x64.zip"
Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zip
Get-FileHash -Algorithm SHA256 -LiteralPath $zip
Select-String -Path "$dir/Omveer.Watch2Gether.installer.yaml" -Pattern 'InstallerUrl|InstallerSha256'
winget validate --manifest $dir
```

Compare both the URL and hash. Stop if either differs. Rebuilding a ZIP
can change its hash even when the source version stays the same.
`scripts/Package-Windows.ps1` generates matching manifests under its
output directory. ZIP entry names use forward slashes. The nested Windows
executable paths in the installer manifest use backslashes.

## Test the local manifests

Use a clean Windows test environment with local manifest installation
enabled. An older PowerShell install can take precedence on PATH.

```powershell
winget install --manifest $dir
```

Open a new terminal outside the repository.

```powershell
where.exe watch2gether
where.exe watch2gether-server
watch2gether --version
watch2gether --check-peer
watch2gether-server
```

Stop the server with Ctrl+C. Run `winget list Watch2Gether` and remove
only the test installation using the exact ID the list shows.

```powershell
$id = Read-Host 'Test installation ID'
winget uninstall --id $id --exact
```

The server alias belongs to the WinGet manifest. The PowerShell installer
uses the executable name `Watch2Gether.Server.exe`.

## Submission files

For a stable build, copy the version, installer and English locale YAML
files into `manifests/o/Omveer/Watch2Gether/<version>/` in a checkout of
[microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs). Leave
the local `winget/` prefix out. Review the
[contributor guide](https://github.com/microsoft/winget-pkgs/blob/master/doc/FirstContribution.md)
and record the validation and install results with the proposed change.
