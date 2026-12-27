$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$installer = Join-Path $root 'artifacts/install.ps1'
$zip = Join-Path $root 'artifacts/Watch2Gether-win-x64.zip'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$work = Join-Path $temp ("w2g-test-" + [Guid]::NewGuid().ToString('N'))
$originalLocal = $env:LOCALAPPDATA
$originalPath = $env:Path
$originalUserPath = [Environment]::GetEnvironmentVariable('Path','User')
$target = Join-Path $work 'Programs\Watch2Gether'

function Test-ReleaseUpdate {
    # Exercise the release URL, digest and tag checks before publishing anything.
    $releaseTag = 'v' + $expected.Split(' ')[1]
    $releaseUrl = "https://github.com/Omveer-07/Watch2gether/releases/download/$releaseTag"
    function Invoke-RestMethod($Uri, $TimeoutSec) {
        if ($Uri -ne 'https://api.github.com/repos/Omveer-07/Watch2gether/releases/latest') {
            throw "Unexpected API URL $Uri"
        }
        return @{
            tag_name = $releaseTag
            assets = @([pscustomobject]@{
                name = 'Watch2Gether-win-x64.zip'
                digest = 'sha256:' + (Get-FileHash -LiteralPath $zip).Hash
            })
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
    # Match the application launch path, with no video or audio device required.
    $start = [Diagnostics.ProcessStartInfo]::new("$target\mpv\mpv.exe")
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.Arguments = '--no-terminal --no-idle --keep-open=no --no-osc --no-config --vo=null --ao=null --frames=1 av://lavfi:testsrc=size=160x90:duration=1'
    $player = [Diagnostics.Process]::Start($start)
    if (!$player.WaitForExit(15000)) {
        $player.Kill()
        $player.WaitForExit()
        throw 'Bundled mpv timed out.'
    }
    if ($player.ExitCode -ne 0) { throw "Bundled mpv failed with exit code $($player.ExitCode)." }
    Write-Host 'Bundled mpv decoded a generated test frame.'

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
    Set-Content -LiteralPath "$target\mpv\portable_config\test.txt" -Value 'keep'
    Set-Content -LiteralPath "$target\VERSION.txt" -Value '0.0.0'
    Test-ReleaseUpdate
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
