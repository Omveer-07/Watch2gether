param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Archive
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$hash = (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash
$directory = "$root/artifacts/winget/manifests/o/Omveer/Watch2Gether/$Version"
New-Item -ItemType Directory -Force -Path $directory | Out-Null

foreach ($type in 'version','installer','locale.en-US') {
    $template = Get-Content -LiteralPath "$root/winget/$type.yaml.in" -Raw
    $suffix = if ($type -eq 'version') { '' } else { ".$type" }
    $template.Replace('@VERSION@', $Version).Replace('@SHA256@', $hash) |
        Set-Content -LiteralPath "$directory/Omveer.Watch2Gether$suffix.yaml" -NoNewline -Encoding Ascii
}
