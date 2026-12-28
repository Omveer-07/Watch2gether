param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][string]$Destination
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$folder = Get-Item -LiteralPath $Directory
# Windows PowerShell can emit backslashes with CreateFromDirectory.
# ZIP entry paths must use forward slashes for WinGet archive validation.
$archive = [IO.Compression.ZipFile]::Open($Destination, 'Create')
try {
    foreach ($file in Get-ChildItem -LiteralPath $folder.FullName -File -Recurse -Force) {
        $entry = $file.FullName.Substring($folder.Parent.FullName.Length + 1).Replace('\', '/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry) | Out-Null
    }
} finally {
    $archive.Dispose()
}
