param([string]$Version = '1.2.5')
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a version such as 1.2.0.' }
$root = Split-Path $PSScriptRoot -Parent
$sourceCommit = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $sourceCommit -notmatch '^[0-9a-f]{40}$') { throw 'Release packaging requires a Git checkout.' }
$changes = & git -C $root status --porcelain --untracked-files=no
if ($LASTEXITCODE -ne 0 -or $changes) { throw 'Commit tracked changes before packaging a release.' }
$stage = Join-Path $root ('build\release-' + $Version + '\BoneUp-fork')
New-Item -ItemType Directory -Path $stage -Force | Out-Null
& (Join-Path $root 'src\build.bat') (Join-Path $stage 'BoneUp.exe')
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
$exe = Join-Path $stage 'BoneUp.exe'
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -ne $Version) { throw 'Requested release version must match the executable version.' }
$buildInfo = [ordered]@{
    version = $Version
    source_commit = $sourceCommit
    source_url = "https://github.com/tb20171017-bit/BoneUp-fork/tree/$sourceCommit"
    executable_sha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
}
[IO.File]::WriteAllText((Join-Path $stage 'BUILD-INFO.json'), ($buildInfo | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $root 'assets') -Destination $stage -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stage -Force
$instructions = @"
BoneUp-fork $Version - Windows ready-to-run edition
Source commit: $sourceCommit

1. Extract the entire ZIP to a folder you want to keep.
2. Double-click BoneUp.exe. No compiler or installation script is needed.
3. Keep the assets folder beside BoneUp.exe (sounds, icon and videos).
4. Right-click the cat or tray icon to open Settings, statistics or Quit.

Requires Windows 10/11 with .NET Framework 4.8.
Settings and activity history are stored in %APPDATA%\BoneUp.
You can configure startup in Settings. Disable it before moving this folder.
To remove this edition, quit BoneUp and delete the extracted folder.
Personal data is kept in %APPDATA%\BoneUp until you remove it yourself.

Source and license: https://github.com/tb20171017-bit/BoneUp-fork
MIT licensed. This build is not digitally signed.
"@
[IO.File]::WriteAllText((Join-Path $stage 'START-HERE.txt'), $instructions, [Text.UTF8Encoding]::new($false))
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$zip = Join-Path $dist 'BoneUp-fork-Windows.zip'
# Explicit file list keeps old build output and personal data out of releases.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stream = [IO.File]::Open($zip, [IO.FileMode]::Create)
$archive = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create, $false)
try {
    foreach ($name in @('BoneUp.exe','LICENSE','START-HERE.txt','BUILD-INFO.json')) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $stage $name),('BoneUp-fork/'+$name))
    }
    foreach ($asset in (Get-ChildItem -LiteralPath (Join-Path $root 'assets') -File -Recurse)) {
        $relative = $asset.FullName.Substring($root.Length+1).Replace('\','/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$asset.FullName,('BoneUp-fork/'+$relative))
    }
} finally { $archive.Dispose(); $stream.Dispose() }
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), "$hash  BoneUp-fork-Windows.zip`n", [Text.Encoding]::ASCII)
Write-Output "Release $Version ready: $zip"
