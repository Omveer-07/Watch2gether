# Requires Windows PowerShell 5.1 or PowerShell 7 on Windows.
[CmdletBinding(DefaultParameterSetName='Release')]
param(
    [Parameter(ParameterSetName='Release')]
    [ValidatePattern('^v?[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version,
    [Parameter(Mandatory,ParameterSetName='Local')][string]$PackagePath,
    [Parameter(ParameterSetName='Release')][Parameter(ParameterSetName='Local')][switch]$Update,
    [Parameter(ParameterSetName='Release')][Parameter(ParameterSetName='Local')][switch]$InstallMpv,
    [Parameter(Mandatory,ParameterSetName='Remove')][switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:OS -ne 'Windows_NT' -or ![Environment]::Is64BitOperatingSystem) {
    throw 'Watch2Gether requires 64-bit Windows.'
}

$repo = 'Omveer-07/Watch2gether'
$asset = 'Watch2Gether-win-x64.zip'
$parent = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs'))
$target = Join-Path $parent 'Watch2Gether'
$marker = '.watch2gether-install'
$owner = 'Watch2Gether.Windows.x64'

function Install-ExternalPlayer([string]$Client) {
    $player = & $Client --find-mpv
    if ($LASTEXITCODE -eq 0 -and $player) {
        Write-Host "Found mpv at $player"
        return
    }
    $winget = Get-Command winget.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($winget) {
        $answer = Read-Host 'Optional extended codec support. Install shinchiro.mpv with WinGet (may request elevation)? [y/N]'
        if ($answer -match '^(y|yes)$') {
            & $winget.Source install --id shinchiro.mpv --exact --source winget
            if ($LASTEXITCODE -eq 0) {
                $player = & $Client --find-mpv
                if ($LASTEXITCODE -eq 0 -and $player) {
                    Write-Host "Found mpv at $player"
                    return
                }
            } else {
                Write-Warning "WinGet exited with code $LASTEXITCODE."
            }
        }
    } else {
        Write-Warning 'WinGet is unavailable. Install App Installer or mpv separately.'
    }
    Write-Warning 'Windows playback remains available. Retry with winget install --id shinchiro.mpv --exact --source winget'
}

function Update-CommandPath([bool]$Remove) {
    # Read the unexpanded string to keep entries such as %USERPROFILE% intact.
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
    try {
        $old = $key.GetValue('Path', $null, 'DoNotExpandEnvironmentNames')
        $kind = if ($null -eq $old) { 'ExpandString' } else { $key.GetValueKind('Path') }
        foreach ($scope in 'User','Process') {
            $path = if ($scope -eq 'User') { $old } else { $env:Path }
            $entries = @()
            if ($path) { $entries = @($path.Split(';')) }
            $kept = @($entries | Where-Object { $_.Trim('"').TrimEnd('\') -ne $target })
            if (!$Remove) { $kept = @($target) + $kept }
            $new = $kept -join ';'
            if ($new -ceq [string]$path) { continue }
            if ($scope -eq 'Process') { $env:Path = $new }
            elseif ($new) { $key.SetValue('Path', $new, $kind) }
            else { $key.DeleteValue('Path', $false) }
        }
    } finally {
        $key.Dispose()
    }

    # Notify Explorer so newly launched CMD and PowerShell windows inherit PATH.
    try {
        if (!('Watch2Gether.EnvironmentChange' -as [type])) {
            Add-Type -Namespace Watch2Gether -Name EnvironmentChange -MemberDefinition @'
                [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
                public static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr param,
                    string setting, uint flags, uint timeout, out IntPtr result);
'@
        }
        $result = [IntPtr]::Zero
        [void][Watch2Gether.EnvironmentChange]::SendMessageTimeout(
            [IntPtr]65535, 26, [IntPtr]::Zero, 'Environment', 2, 1000, [ref]$result)
    } catch {
        Write-Warning 'Sign out and back in to refresh PATH for other applications.'
    }
}

function Get-VerifiedPackage([string]$Work) {
    if ($PackagePath) {
        $archive = (Get-Item -LiteralPath $PackagePath).FullName
        $checksum = Get-Content -LiteralPath "$archive.sha256" -Raw
    } else {
        # GitHub /latest omits prereleases. This installer follows P2P builds.
        $api = "https://api.github.com/repos/$repo/releases"
        if ($Version) { $api += '/tags/v' + $Version.TrimStart('v') }
        else { $api += '?per_page=100' }
        $available = Invoke-RestMethod -Uri $api -TimeoutSec 30
        $release = $available | Where-Object {
            !$_.draft -and $_.tag_name -cmatch '^v\d+\.\d+\.\d+$' -and
            [version]$_.tag_name.Substring(1) -ge [version]'0.4.1' -and
            (!$Version -or $_.tag_name -ceq ('v' + $Version.TrimStart('v'))) -and
            ($_.assets.name -contains $asset) -and ($_.assets.name -contains "$asset.sha256")
        } | Sort-Object { [version]$_.tag_name.Substring(1) } -Descending | Select-Object -First 1
        if (!$release) { throw 'No published P2P package found. Refusing to install a legacy build.' }
        $tag = $release.tag_name
        if ($release.prerelease) { Write-Host "Installing P2P testing prerelease $tag." }
        $base = "https://github.com/$repo/releases/download/$tag"
        $archive = Join-Path $Work $asset
        $checksum = (Invoke-WebRequest -UseBasicParsing -Uri "$base/$asset.sha256" -TimeoutSec 30).Content
        if ($checksum -is [byte[]]) { $checksum = [Text.Encoding]::ASCII.GetString($checksum) }
        Invoke-WebRequest -UseBasicParsing -Uri "$base/$asset" -OutFile $archive -TimeoutSec 600
    }
    if ($checksum.Trim() -notmatch '^([0-9a-f]{64})\s+Watch2Gether-win-x64\.zip$') {
        throw 'Invalid Watch2Gether checksum file.'
    }
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    if ($hash -ne $Matches[1]) { throw 'ZIP SHA-256 mismatch. Installation cancelled.' }
    if (!$PackagePath) {
        $metadata = @($release.assets | Where-Object name -eq $asset)
        if ($metadata.Count -ne 1 -or ($metadata[0].digest -and $metadata[0].digest -ne "sha256:$hash")) {
            throw 'ZIP does not match GitHub release metadata.'
        }
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $extract = Join-Path $Work 'extracted'
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $extract)
    $app = Join-Path $extract 'Watch2Gether'
    foreach ($file in 'Watch2Gether.exe','Watch2Gether.Server.exe',
        'install.ps1','VERSION.txt','THIRD-PARTY-NOTICES.txt','licenses\Spectre-MIT.txt') {
        if (!(Test-Path -LiteralPath (Join-Path $app $file) -PathType Leaf)) { throw "Missing $file in package." }
    }
    $number = (Get-Content -LiteralPath "$app\VERSION.txt" -Raw).Trim()
    if ($number -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$' -or (!$PackagePath -and "v$number" -ne $tag)) {
        throw 'Package version mismatch.'
    }
    if ([version]$number -lt [version]'0.4.1' -or
        (& "$app\Watch2Gether.exe" --version) -ne "Watch2Gether $number") {
        throw 'Expected a P2P executable matching VERSION.txt.'
    }
    Set-Content -LiteralPath "$app\$marker" -Value $owner -Encoding Ascii
    return $app
}

$installed = Test-Path -LiteralPath $target
if ($installed) {
    $existing = Get-Item -LiteralPath $target -Force
    if (!$existing.PSIsContainer -or $existing.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or
        !(Test-Path -LiteralPath "$target\$marker" -PathType Leaf) -or
        (Get-Content -LiteralPath "$target\$marker" -Raw).Trim() -cne $owner) {
        throw "Refusing to change an unmanaged installation at $target."
    }
    if (Get-Process -Name Watch2Gether,Watch2Gether.Server,mpv -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith("$target\", [StringComparison]::OrdinalIgnoreCase) }) {
        throw 'Close the installed Watch2Gether client, server and player before continuing.'
    }
    if (Get-ChildItem -LiteralPath $target -Recurse -Force -Attributes ReparsePoint) {
        throw 'Remove links or junctions from the installation folder first.'
    }
} elseif ($Uninstall) {
    Write-Host 'Watch2Gether is not installed.'
    return
} elseif ($Update) {
    throw 'Watch2Gether is not installed. Run install.ps1 without -Update first.'
}

[IO.Directory]::CreateDirectory($parent) | Out-Null
$work = Join-Path $parent ('.w2g-' + [Guid]::NewGuid().ToString('N'))
$backup = Join-Path $work 'previous'
$swapped = $false
$complete = $false
New-Item -ItemType Directory -Path $work | Out-Null
try {
    if (!$Uninstall) {
        $app = Get-VerifiedPackage $work
        $number = (Get-Content -LiteralPath "$app\VERSION.txt" -Raw).Trim()
        if ($installed) {
            $oldVersion = (Get-Content -LiteralPath "$target\VERSION.txt" -Raw).Trim()
            if ([version]$number -lt [version]$oldVersion) { throw 'Update would downgrade Watch2Gether.' }
            $config = Join-Path $target 'mpv\portable_config'
            if (Test-Path -LiteralPath $config -PathType Container) {
                New-Item -ItemType Directory -Path "$app\mpv\portable_config" -Force | Out-Null
                Get-ChildItem -LiteralPath $config -Force | Copy-Item -Destination "$app\mpv\portable_config" -Recurse -Force
            }
        }
        if ($InstallMpv) { Install-ExternalPlayer "$app\Watch2Gether.exe" }
    }
    if ($installed) { Move-Item -LiteralPath $target -Destination $backup }
    if (!$Uninstall) {
        Move-Item -LiteralPath $app -Destination $target
        $swapped = $true
    }
    Update-CommandPath $Uninstall.IsPresent
    $complete = $true
} finally {
    if (!$complete) {
        if ($swapped) { Move-Item -LiteralPath $target -Destination "$work\failed" }
        if (Test-Path -LiteralPath $backup) { Move-Item -LiteralPath $backup -Destination $target }
    }
    if ([IO.Path]::GetDirectoryName($work) -eq $parent -and
        (Split-Path $work -Leaf) -match '^\.w2g-[0-9a-f]{32}$' -and
        !(Get-Item -LiteralPath $work -Force).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
if ($Uninstall) { Write-Host 'Watch2Gether uninstalled.' }
else { Write-Host "Installed Watch2Gether $number in $target. Run watch2gether." }
