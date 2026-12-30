# Installs BillCraft Launcher for the current user and adds it to the Start menu.
# Give it a downloaded file, or it takes the one made by packaging/pack.sh.
param([string]$File = "$PSScriptRoot\dist\BillCraft-Launcher-Windows.exe")
$ErrorActionPreference = 'Stop'
$folder = "$env:LOCALAPPDATA\Programs\BillCraft Launcher"
$exe = "$folder\BillCraft Launcher.exe"
New-Item -ItemType Directory -Force $folder | Out-Null
Copy-Item $File $exe -Force
$link = (New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Programs') + '\BillCraft Launcher.lnk')
$link.TargetPath = $exe
$link.WorkingDirectory = $folder
$link.Description = 'BillCraft Launcher'
$link.Save()
"Installed to $folder"
"Start menu shortcut: $(Test-Path $link.FullName)"
