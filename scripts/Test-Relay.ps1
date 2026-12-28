param([switch]$Playback, [switch]$Expiry)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet build Server -c Release --tl:off
    if ($LASTEXITCODE) { throw 'Server build failed.' }
    $parameters = @('Server/bin/Release/net10.0/Watch2Gether.Server.dll')
    if ($Playback) {
        $mpv = (Get-Command mpv.exe -CommandType Application).Source
        $sample = Join-Path $env:TEMP ("w2g-" + [guid]::NewGuid() + ".mkv")
        & $mpv --no-config --no-terminal "--o=$sample" --ovc=mpeg4 --of=matroska 'av://lavfi:testsrc=size=160x90:rate=20:duration=60' | Out-Null
        if ($LASTEXITCODE -or !(Test-Path $sample)) { throw 'Cannot create sample with this mpv build.' }
        $parameters += $sample, $mpv
    }
    if ($Expiry) { $parameters += '--expire' }
    dotnet run --project tests/Relay -c Release -- @parameters
    if ($LASTEXITCODE) { throw 'Relay tests failed.' }
} finally {
    if ($Playback -and $sample -and (Test-Path -LiteralPath $sample)) { Remove-Item -LiteralPath $sample }
    Pop-Location
}
