param(
    [string]$ClientDirectory = "$PSScriptRoot/../Client/bin/Release/net10.0-windows",
    [string]$ServerDirectory = "$PSScriptRoot/../Server/bin/Release/net10.0"
)

$ErrorActionPreference = 'Stop'
$client = (Resolve-Path -LiteralPath (Join-Path $ClientDirectory 'Watch2Gether.exe')).Path
$server = (Resolve-Path -LiteralPath (Join-Path $ServerDirectory 'Watch2Gether.Server.exe')).Path
$oldPort = $env:WATCH2GETHER_PORT
$oldAddress = $env:WATCH2GETHER_SERVER
$oldLan = $env:WATCH2GETHER_LAN
$process = $null

try {
    # Isolate the test from running rooms and the developer's LAN settings.
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $env:WATCH2GETHER_PORT = $listener.LocalEndpoint.Port
    $listener.Stop()
    $env:WATCH2GETHER_LAN = $null
    $env:WATCH2GETHER_SERVER = "http://127.0.0.1:$env:WATCH2GETHER_PORT"
    $process = Start-Process -FilePath $server -WorkingDirectory $ServerDirectory -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    do {
        if ($process.HasExited) { throw 'The test server exited during startup.' }
        if ([DateTime]::UtcNow -gt $deadline) { throw 'The test server did not become ready.' }
        try {
            $response = Invoke-RestMethod -Uri $env:WATCH2GETHER_SERVER -TimeoutSec 2
        } catch {
            Start-Sleep -Milliseconds 250
        }
    } until ($response -eq 'Watch2Gether server is running.')

    & $client --check-server
    if ($LASTEXITCODE -ne 0) { throw 'SignalR Ping/Pong failed.' }
} finally {
    if ($process -and !$process.HasExited) {
        $process.Kill()
        $process.WaitForExit()
    }
    $env:WATCH2GETHER_PORT = $oldPort
    $env:WATCH2GETHER_SERVER = $oldAddress
    $env:WATCH2GETHER_LAN = $oldLan
}
