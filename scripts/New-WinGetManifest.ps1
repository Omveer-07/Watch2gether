param(
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts'),
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Archive
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
# Inspect raw ZIP names before WinGet metadata is generated.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName.Contains('\')) {
            throw "WinGet requires forward slashes in ZIP entries: $($entry.FullName)"
        }
    }
} finally {
    $zip.Dispose()
}
$fileName = Split-Path -Leaf $Archive
if ($fileName -notin 'Watch2Gether-win-x64.zip','Watch2Gether-win-x64-winget.zip') {
    throw "Unexpected release archive name: $fileName"
}
$hash = (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash
$directory = "$OutputDirectory/winget/manifests/o/Omveer/Watch2Gether/$Version"
New-Item -ItemType Directory -Force -Path $directory | Out-Null

foreach ($type in 'version','installer','locale.en-US') {
    $template = Get-Content -LiteralPath "$root/winget/$type.yaml.in" -Raw
    $suffix = if ($type -eq 'version') { '' } else { ".$type" }
    $template.Replace('Watch2Gether-win-x64.zip', $fileName).Replace('@VERSION@', $Version).Replace('@SHA256@', $hash) |
        Set-Content -LiteralPath "$directory/Omveer.Watch2Gether$suffix.yaml" -NoNewline -Encoding Ascii
}
