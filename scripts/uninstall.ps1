$ErrorActionPreference = 'Stop'
$destinationPath = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'BoneUp'))
$parent = [IO.Path]::GetFullPath($env:LOCALAPPDATA).TrimEnd('\')
if ((Split-Path $destinationPath -Parent) -ne $parent -or (Split-Path $destinationPath -Leaf) -ne 'BoneUp') { throw 'Unexpected installation path.' }
$exe = Join-Path $destinationPath 'BoneUp.exe'
Get-Process BoneUp -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | ForEach-Object {
    Stop-Process -Id $_.Id
    if (!$_.WaitForExit(5000)) { throw 'Close BoneUp before uninstalling.' }
}
Remove-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name BoneUp -ErrorAction SilentlyContinue
foreach ($dir in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop'))) {
    $link = Join-Path $dir 'BoneUp.lnk'
    if (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link -Force }
}
if (Test-Path -LiteralPath $destinationPath) { Remove-Item -LiteralPath $destinationPath -Recurse -Force }
Write-Output 'BoneUp removed. Your settings and history in %APPDATA%\BoneUp were kept.'
