param([string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts'))
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $OutputDirectory).Path
$installer = Join-Path $root 'install.ps1'
$zip = Join-Path $root 'Watch2Gether-win-x64.zip'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$work = Join-Path $temp ("w2g-test-" + [Guid]::NewGuid().ToString('N'))
$originalLocal = $env:LOCALAPPDATA
$originalPath = $env:Path
$originalUserPath = [Environment]::GetEnvironmentVariable('Path','User')
$target = Join-Path $work 'Programs\Watch2Gether'

function Test-PlayerConsent {
    # Exercise the packaged installer function without invoking real WinGet.
    $ast = [scriptblock]::Create((Get-Content -LiteralPath $installer -Raw)).Ast
    $fn = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Install-ExternalPlayer' }, $true)
    $check = [scriptblock]::Create($fn.Extent.Text + "`nInstall-ExternalPlayer Invoke-TestClient")
    $state = @{ answer = 'n'; calls = 0; found = $false }
    function Read-Host { return $state.answer }
    function Get-Command { return @{ Source = 'Invoke-TestWinget' } }
    function Invoke-TestWinget {
        if (($args -join ' ') -ne 'install --id shinchiro.mpv --exact --source winget') { throw 'Wrong WinGet arguments.' }
        $state.calls++
        $state.found = $true
    }
    function Invoke-TestClient {
        if ($state.found) { return 'C:\Program Files\MPV Player\mpv.exe' }
    }
    $LASTEXITCODE = 0
    & $check
    if ($state.calls) { throw 'WinGet ran without consent.' }
    $state.answer = 'yes'
    & $check
    & $check
    if ($state.calls -ne 1) { throw 'Expected one approved WinGet install.' }
}

Test-PlayerConsent
function Test-ReleaseUpdate {
    # Exercise the release URL, digest and tag checks before publishing anything.
    $releaseTag = 'v' + $expected.Split(' ')[1]
    $releaseUrl = "https://github.com/Omveer-07/Watch2gether/releases/download/$releaseTag"
    function Invoke-RestMethod($Uri, $TimeoutSec) {
        if ($Uri -ne 'https://api.github.com/repos/Omveer-07/Watch2gether/releases?per_page=100') {
            throw "Unexpected API URL $Uri"
        }
        [pscustomobject]@{ tag_name = 'v0.2.0'; prerelease = $false }
        [pscustomobject]@{ tag_name = 'v99.0.0'; draft = $true }
        [pscustomobject]@{
            prerelease = $true
            tag_name = $releaseTag
            assets = @([pscustomobject]@{
                name = 'Watch2Gether-win-x64.zip'
                digest = 'sha256:' + (Get-FileHash -LiteralPath $zip).Hash
            }, [pscustomobject]@{ name = 'Watch2Gether-win-x64.zip.sha256' })
        }
    }
    function Invoke-WebRequest([switch]$UseBasicParsing, $Uri, $OutFile, $TimeoutSec) {
        if ($Uri -eq "$releaseUrl/Watch2Gether-win-x64.zip.sha256") {
            return @{ Content = [IO.File]::ReadAllBytes("$zip.sha256") }
        }
        if ($Uri -ne "$releaseUrl/Watch2Gether-win-x64.zip") { throw "Unexpected asset URL $Uri" }
        Copy-Item -LiteralPath $zip -Destination $OutFile
    }
    & ([scriptblock]::Create((Get-Content -LiteralPath $installer -Raw))) -Update
}

New-Item -ItemType Directory -Path $work | Out-Null
Push-Location $work
try {
    $env:LOCALAPPDATA = $work
    $env:Path = "$env:SystemRoot\System32;$env:SystemRoot"
    & $installer -PackagePath $zip
    $exe = Join-Path $target 'Watch2Gether.exe'
    if ((Get-Command watch2gether -CommandType Application).Source -ne $exe) {
        throw 'Incorrect PowerShell command resolution.'
    }
    $expected = 'Watch2Gether ' + (Get-Content -LiteralPath "$target\VERSION.txt" -Raw).Trim()
    $psResult = watch2gether --version
    $cmdResult = & $env:ComSpec /d /c 'watch2gether --version'
    if ($psResult -ne $expected -or $cmdResult -ne $expected) { throw "Expected $expected, got PowerShell '$psResult' and CMD '$cmdResult'." }
    Write-Host "PowerShell and CMD launched $expected from $work"
    if (Get-ChildItem -LiteralPath $target -File -Recurse | Where-Object { $_.Name -match '^(mpv.*\.exe|vulkan.*\.dll)$' }) {
        throw 'Unexpected player files in release.'
    }
    watch2gether --check-peer
    if ($LASTEXITCODE) { throw 'Packaged direct peer startup failed.' }
    $playerPath = watch2gether --find-mpv
    if ($playerPath) {
        & $playerPath --no-config --no-terminal --vo=null --ao=null --frames=1 av://lavfi:testsrc=size=160x90:duration=1
        if ($LASTEXITCODE) { throw 'External mpv failed to decode.' }
        Write-Host "External mpv decoded a test frame at $playerPath"
    } else {
        Write-Host 'No external player on this runner. Skipping decode.'
    }

    # A bad download must not disturb the working installation.
    Set-Content -LiteralPath "$work\bad.zip" -Value 'corrupt'
    Copy-Item -LiteralPath "$zip.sha256" -Destination "$work\bad.zip.sha256"
    try {
        & $installer -Update -PackagePath "$work\bad.zip"
        throw 'Accepted a corrupt archive.'
    } catch {
        if ($_.Exception.Message -notlike '*SHA-256 mismatch*') { throw }
    }
    if ((watch2gether --version) -ne $expected) { throw 'Failed update damaged the installation.' }
    New-Item -ItemType Directory -Path "$target\mpv\portable_config" -Force | Out-Null
    Set-Content -LiteralPath "$target\mpv\portable_config\test.txt" -Value 'keep'
    $legacy = Join-Path $PSScriptRoot '..\artifacts\releases\v0.2.0\assets\Watch2Gether-win-x64.zip'
    if (Test-Path -LiteralPath $legacy) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $old = [IO.Compression.ZipFile]::OpenRead($legacy)
        try {
            foreach ($file in 'Watch2Gether.exe','VERSION.txt') {
                $entry = $old.Entries | Where-Object { $_.FullName.Replace('\','/') -eq "Watch2Gether/$file" }
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, "$target\$file", $true)
            }
        } finally { $old.Dispose() }
        if ((Get-Content "$target\VERSION.txt") -ne '0.2.0') { throw 'Incorrect legacy fixture.' }
        Write-Host 'Testing upgrade over v0.2.0 executable.'
    } else {
        Set-Content -LiteralPath "$target\VERSION.txt" -Value '0.2.0'
    }
    Test-ReleaseUpdate
    if ((watch2gether --version) -ne $expected) { throw 'Upgrade left an outdated executable.' }
    watch2gether --check-peer
    if ($LASTEXITCODE) { throw 'Failed to host after upgrade.' }
    if ('Watch2Gether ' + (Get-Content -LiteralPath "$target\VERSION.txt" -Raw).Trim() -ne $expected) {
        throw 'Update did not replace the previous version.'
    }
    if (!(Test-Path -LiteralPath "$target\mpv\portable_config\test.txt")) { throw 'Lost local player settings.' }
    $entries = [Environment]::GetEnvironmentVariable('Path','User').Split(';')
    if (@($entries | Where-Object { $_ -eq $target }).Count -ne 1) { throw 'Incorrect user PATH.' }
    & "$PSScriptRoot\Test-Connection.ps1" -ClientDirectory $target -ServerDirectory $target
} finally {
    try {
        if (Test-Path -LiteralPath "$target\.watch2gether-install") { & "$target\install.ps1" -Uninstall }
        if (Test-Path -LiteralPath $target) { throw 'Uninstall left the application folder behind.' }
    } finally {
        Pop-Location
        $env:LOCALAPPDATA = $originalLocal
        $env:Path = $originalPath
        if ([IO.Path]::GetDirectoryName($work) -eq $temp.TrimEnd('\') -and
            (Split-Path $work -Leaf) -match '^w2g-test-[0-9a-f]{32}$' -and
            !(Get-Item -LiteralPath $work).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            Remove-Item -LiteralPath $work -Recurse -Force
        }
    }
}
if ([string][Environment]::GetEnvironmentVariable('Path','User') -cne [string]$originalUserPath) {
    throw 'User PATH was not restored.'
}
Write-Host 'Installer tests passed. User PATH restored.'
