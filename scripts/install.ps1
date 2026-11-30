param(
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'BoneUp'),
    [switch]$NoLaunch,
    [switch]$NoShortcuts
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$destinationPath = [IO.Path]::GetFullPath($Destination)
$buildDir = Join-Path $root 'build'
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
$builtExe = Join-Path $buildDir 'BoneUp.exe'
& (Join-Path $root 'src\build.bat') $builtExe
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $builtExe)) { throw 'Build failed. Existing installation was not changed.' }
$installedExe = Join-Path $destinationPath 'BoneUp.exe'
if ($builtExe -eq $installedExe) { throw 'Choose an installation directory other than the build directory.' }
Get-Process BoneUp -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $installedExe } | ForEach-Object {
    Stop-Process -Id $_.Id
    if (!$_.WaitForExit(5000)) { throw 'Close BoneUp and run the installer again.' }
}
New-Item -ItemType Directory -Path $destinationPath -Force | Out-Null
Copy-Item -LiteralPath $builtExe -Destination $installedExe -Force
Copy-Item -LiteralPath (Join-Path $root 'assets') -Destination $destinationPath -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $destinationPath -Force
if (!$NoShortcuts) {
    $shell = New-Object -ComObject WScript.Shell
    foreach ($dir in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop'))) {
        $shortcut = $shell.CreateShortcut((Join-Path $dir 'BoneUp.lnk'))
        $shortcut.TargetPath = $installedExe
        $shortcut.WorkingDirectory = $destinationPath
        $shortcut.IconLocation = Join-Path $destinationPath 'assets\app.ico'
        $shortcut.Save()
    }
}
if (!$NoLaunch) { Start-Process -FilePath $installedExe -WorkingDirectory $destinationPath -WindowStyle Hidden }
Write-Output "BoneUp installed: $destinationPath"
