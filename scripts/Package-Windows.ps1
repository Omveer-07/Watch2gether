param(
    [string]$CloudUrl = $env:WATCH2GETHER_CLOUD_URL,
    [string]$OutputDirectory = 'artifacts',
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.4.1'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Get-ReleaseInput([string]$Name, [string]$Url) {
    $file = Join-Path $cache $Name
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $file
    }
    return $file
}

$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    if ($CloudUrl) {
        $endpoint = [Uri]$CloudUrl
        if (!$endpoint.IsAbsoluteUri -or $endpoint.Scheme -ne 'https' -or $endpoint.UserInfo -or
            $endpoint.PathAndQuery -ne '/' -or $endpoint.Fragment -or $endpoint.Port -le 0) {
            throw 'CloudUrl must be an HTTPS origin without credentials, path, query or fragment.'
        }
    }
    $cache = New-Item -ItemType Directory -Force -Path obj/portable-inputs
    $build = New-Item -ItemType Directory -Path ("obj/release-" + [guid]::NewGuid().ToString('N'))
    $stage = New-Item -ItemType Directory -Path "$build/Watch2Gether"
    $licenses = New-Item -ItemType Directory -Path "$stage/licenses"
    $out = New-Item -ItemType Directory -Force -Path $OutputDirectory
    $zip = "$out/Watch2Gether-win-x64.zip"

    $projects = [ordered]@{
        'Client/Watch2Gether.Client.csproj' = 'Watch2Gether.exe'
        'Server/Watch2Gether.Server.csproj' = 'Watch2Gether.Server.exe'
    }
    foreach ($project in $projects.Keys) {
        $publish = Join-Path $build (Split-Path $project -Parent)
        dotnet publish $project -r win-x64 -c Release --tl:off -o $publish -p:PublishProfile=Windows "-p:Version=$Version"
        if ($LASTEXITCODE) { throw "Publish failed for $project" }
        Copy-Item -LiteralPath (Join-Path $publish $projects[$project]) -Destination $stage
    }

    $license = Get-ReleaseInput 'Spectre-MIT.txt' 'https://raw.githubusercontent.com/spectreconsole/spectre.console/bbbb5729dde27b58deee44f447a788eea46ee451/LICENSE.md'
    Copy-Item -LiteralPath $license -Destination $licenses

    $assets = Get-Content Client/obj/project.assets.json -Raw | ConvertFrom-Json
    $packages = $assets.packageFolders.PSObject.Properties.Name | Select-Object -First 1
    $runtime = $assets.project.frameworks.'net10.0-windows'.downloadDependencies
    foreach ($dependency in $runtime) {
        if ($dependency.name -notin 'Microsoft.NETCore.App.Runtime.win-x64','Microsoft.AspNetCore.App.Runtime.win-x64','Microsoft.WindowsDesktop.App.Runtime.win-x64') { continue }
        $runtimeVersion = $dependency.version.Split(',')[0].TrimStart('[')
        $id = $dependency.name
        if ($id -eq 'Microsoft.WindowsDesktop.App.Runtime.win-x64') {
            Copy-Item -LiteralPath "$packages/$id/$runtimeVersion/LICENSE" -Destination "$licenses/$id-$runtimeVersion-LICENSE.txt"
            continue
        }
        foreach ($name in 'LICENSE.txt','THIRD-PARTY-NOTICES.txt') {
            Copy-Item -LiteralPath "$packages/$id/$runtimeVersion/$name" -Destination "$licenses/$id-$runtimeVersion-$name"
        }
    }
    if (@(Get-ChildItem "$licenses/Microsoft*.txt").Count -ne 5) { throw 'Missing runtime notices.' }
    $assets.libraries.PSObject.Properties.Name | Where-Object { $_ -notmatch 'ILLink' } |
        Sort-Object | Set-Content "$licenses/NuGet-packages.txt" -Encoding UTF8
    Copy-Item -LiteralPath README.md,START-HERE.txt,THIRD-PARTY-NOTICES.txt,LICENSE,install.ps1,INTERNET.md,LAN-TEST.md -Destination $stage
    if ($CloudUrl) {
        $endpoint.GetLeftPart([UriPartial]::Authority) | Set-Content "$stage/cloud-url.txt" -Encoding Ascii
    }
    $Version | Set-Content "$stage/VERSION.txt" -Encoding Ascii
    & "$PSScriptRoot/New-PortableZip.ps1" -Directory $stage.FullName -Destination "$build/package.zip"
    Copy-Item -LiteralPath "$build/package.zip" -Destination $zip -Force
    Copy-Item -LiteralPath install.ps1 -Destination $out -Force
    $hash = (Get-FileHash $zip).Hash.ToLowerInvariant()
    "$hash  Watch2Gether-win-x64.zip" | Set-Content "$zip.sha256" -Encoding Ascii
    Copy-Item -LiteralPath THIRD-PARTY-NOTICES.txt -Destination $out -Force
    $checksums = foreach ($name in 'install.ps1','THIRD-PARTY-NOTICES.txt','Watch2Gether-win-x64.zip','Watch2Gether-win-x64.zip.sha256') {
        $digest = (Get-FileHash -LiteralPath "$out/$name").Hash.ToLowerInvariant()
        "$digest  $name"
    }
    $checksums | Set-Content "$out/SHA256SUMS.txt" -Encoding Ascii
    # Keep the WinGet installer metadata tied to the exact release asset.
    & "$PSScriptRoot/New-WinGetManifest.ps1" -Version $Version -Archive $zip -OutputDirectory $out.FullName
    Get-Item $zip | Select-Object FullName, Length
} finally {
    Pop-Location
}
