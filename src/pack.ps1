param([string]$OutputPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path $PSScriptRoot -Parent
if (!$OutputPath) { $OutputPath = Join-Path $root 'dist\BoneUp-source.zip' }
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Path (Split-Path $OutputPath -Parent) -Force | Out-Null
$files = @('LICENSE','README.md','CONTRIBUTING.md','.gitignore','.gitattributes','install.bat','uninstall.bat','src\BoneUp.cs','src\CatWidget.cs','src\build.bat','src\pack.ps1','scripts\install.ps1','scripts\uninstall.ps1','scripts\release.ps1')
foreach ($asset in (Get-ChildItem -LiteralPath (Join-Path $root 'assets') -File -Recurse)) {
    $files += $asset.FullName.Substring($root.Length + 1)
}
foreach ($image in (Get-ChildItem -LiteralPath (Join-Path $root 'docs') -File -Recurse)) {
    $files += $image.FullName.Substring($root.Length + 1)
}
foreach ($file in $files) { if (!(Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf)) { throw "Missing package file: $file" } }
$stream = [IO.File]::Open($OutputPath, [IO.FileMode]::Create)
$zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create, $false)
try {
    foreach ($file in $files) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $root $file), ('BoneUp/' + $file.Replace('\','/')))
    }
} finally { $zip.Dispose(); $stream.Dispose() }
Write-Output "Source package: $OutputPath ($($files.Count) files)"
