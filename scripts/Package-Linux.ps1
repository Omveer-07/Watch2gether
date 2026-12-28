param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$OutputDirectory = 'artifacts'
)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $out = New-Item -ItemType Directory -Path $OutputDirectory -Force
    $stage = New-Item -ItemType Directory -Path ("obj/linux-" + [guid]::NewGuid())
    dotnet publish Server/Watch2Gether.Server.csproj -r linux-x64 --self-contained false -p:UseAppHost=false -p:DebugType=None "-p:Version=$Version" -c Release --tl:off -o $stage.FullName
    if ($LASTEXITCODE) { throw 'Linux publish failed.' }
    Copy-Item -LiteralPath LICENSE,INTERNET.md -Destination $stage
    New-Item -ItemType Directory -Path "$stage/deployment" | Out-Null
    Copy-Item -LiteralPath deployment/watch2gether.service,deployment/.env.example,deployment/Caddyfile,deployment/README.md -Destination "$stage/deployment"
    $name = 'Watch2Gether.Server-linux-x64.tar.gz'
    tar -czf "$out/$name" -C $stage.FullName .
    if ($LASTEXITCODE) { throw 'Archive creation failed.' }
    $hash = (Get-FileHash "$out/$name").Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content "$out/$name.sha256" -Encoding Ascii
    $manifest = "$out/SHA256SUMS.txt"
    $sums = @()
    if (Test-Path -LiteralPath $manifest) {
        $sums = @(Get-Content $manifest | Where-Object { $_ -notmatch '  Watch2Gether\.Server-linux-x64\.tar\.gz' })
    }
    foreach ($asset in $name, "$name.sha256") {
        $digest = (Get-FileHash -LiteralPath "$out/$asset").Hash.ToLowerInvariant()
        $sums += "$digest  $asset"
    }
    $sums | Set-Content $manifest -Encoding Ascii
    Get-Item "$out/$name" | Select-Object FullName, Length
} finally { Pop-Location }
