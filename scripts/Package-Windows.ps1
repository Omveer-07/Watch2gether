param([string]$VulkanLoader = "$env:SystemRoot\System32\vulkan-1.dll")

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem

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
    $cache = New-Item -ItemType Directory -Force -Path obj/portable-inputs
    $build = New-Item -ItemType Directory -Path ("obj/release-" + [guid]::NewGuid().ToString('N'))
    $stage = New-Item -ItemType Directory -Path "$build/Watch2Gether"
    $licenses = New-Item -ItemType Directory -Path "$stage/licenses"
    $player = New-Item -ItemType Directory -Path "$stage/mpv"
    $out = New-Item -ItemType Directory -Force -Path artifacts
    $zip = "$out/Watch2Gether-win-x64.zip"

    $projects = [ordered]@{
        'Client/Watch2Gether.Client.csproj' = 'Watch2Gether.exe'
        'Server/Watch2Gether.Server.csproj' = 'Watch2Gether.Server.exe'
    }
    foreach ($project in $projects.Keys) {
        $publish = Join-Path $build (Split-Path $project -Parent)
        dotnet publish $project -r win-x64 -c Release --tl:off -o $publish -p:PublishProfile=Windows
        if ($LASTEXITCODE) { throw "Publish failed for $project" }
        Copy-Item -LiteralPath (Join-Path $publish $projects[$project]) -Destination $stage
    }

    $archive = Get-ReleaseInput 'mpv.7z' 'https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261106/mpv-x86_64-20261106-git-9028187538.7z'
    if ((Get-FileHash $archive).Hash -ne 'ed887972d3f575d46d48feb469b4f5ff9a65d142749ab8ebff13b64c7210eb64') {
        throw 'mpv archive SHA-256 mismatch.'
    }
    tar.exe -xf $archive -C $player.FullName mpv.exe mpv/fonts.conf
    if ($LASTEXITCODE) { throw 'Could not extract mpv with Windows tar.' }
    if ((Get-FileHash $VulkanLoader).Hash -ne '32787E00AC6844481812428C496556B9DDBED5E6DBBC93AEFF66350A441F04BB') {
        throw 'Supply the verified x64 Vulkan loader 1.4.341.0 or review its hash and license before updating.'
    }
    Copy-Item -LiteralPath $VulkanLoader -Destination "$player/vulkan-1.dll"
    New-Item -ItemType Directory -Path "$player/portable_config" | Out-Null
    '# Watch2Gether portable player settings' | Set-Content "$player/portable_config/mpv.conf" -Encoding Ascii

    $texts = @{
        'mpv-Copyright.txt' = 'mpv-player/mpv/9028187538/Copyright'
        'mpv-GPL-2.txt' = 'mpv-player/mpv/9028187538/LICENSE.GPL'
        'mpv-LGPL-2.1.txt' = 'mpv-player/mpv/9028187538/LICENSE.LGPL'
        'Spectre-MIT.txt' = 'spectreconsole/spectre.console/bbbb5729dde27b58deee44f447a788eea46ee451/LICENSE.md'
        'FFmpeg-LICENSE.txt' = 'FFmpeg/FFmpeg/9f690c6a4/LICENSE.md'
        'GPL-3.txt' = 'FFmpeg/FFmpeg/9f690c6a4/COPYING.GPLv3'
        'LGPL-3.txt' = 'FFmpeg/FFmpeg/9f690c6a4/COPYING.LGPLv3'
        'libplacebo-LICENSE.txt' = 'haasn/libplacebo/9fabf6d/LICENSE'
        'Vulkan-Loader.txt' = 'KhronosGroup/Vulkan-Loader/vulkan-sdk-1.4.341.0/LICENSE.txt'
    }
    foreach ($name in $texts.Keys) {
        $file = Get-ReleaseInput $name ("https://raw.githubusercontent.com/" + $texts[$name])
        Copy-Item -LiteralPath $file -Destination $licenses
    }

    $assets = Get-Content Client/obj/project.assets.json -Raw | ConvertFrom-Json
    $packages = $assets.packageFolders.PSObject.Properties.Name | Select-Object -First 1
    $runtime = $assets.project.frameworks.'net10.0'.downloadDependencies
    foreach ($dependency in $runtime) {
        if ($dependency.name -notin 'Microsoft.NETCore.App.Runtime.win-x64','Microsoft.AspNetCore.App.Runtime.win-x64') { continue }
        $version = $dependency.version.Split(',')[0].TrimStart('[')
        $id = $dependency.name
        foreach ($name in 'LICENSE.txt','THIRD-PARTY-NOTICES.txt') {
            Copy-Item -LiteralPath "$packages/$id/$version/$name" -Destination "$licenses/$id-$version-$name"
        }
    }
    if (@(Get-ChildItem "$licenses/Microsoft*.txt").Count -ne 4) { throw 'Missing runtime notices.' }
    $assets.libraries.PSObject.Properties.Name | Where-Object { $_ -notmatch 'ILLink' } |
        Sort-Object | Set-Content "$licenses/NuGet-packages.txt" -Encoding UTF8
    Copy-Item -LiteralPath README.md,START-HERE.txt,THIRD-PARTY-NOTICES.txt -Destination $stage
    [IO.Compression.ZipFile]::CreateFromDirectory($stage.FullName, "$build/package.zip", [IO.Compression.CompressionLevel]::Optimal, $true)
    Copy-Item -LiteralPath "$build/package.zip" -Destination $zip -Force
    $hash = (Get-FileHash $zip).Hash.ToLowerInvariant()
    "$hash  Watch2Gether-win-x64.zip" | Set-Content "$zip.sha256" -Encoding Ascii
    Get-Item $zip | Select-Object FullName, Length
} finally {
    Pop-Location
}
