# Installs BillCraft Launcher for the current user and adds it to the Start menu.
$ErrorActionPreference = 'Stop'
$folder = "$env:LOCALAPPDATA\Programs\BillCraft Launcher"
$exe = "$folder\BillCraft Launcher.exe"
New-Item -ItemType Directory -Force $folder | Out-Null
Copy-Item "$PSScriptRoot\BillCraft Launcher.exe" $exe -Force
$link = (New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Programs') + '\BillCraft Launcher.lnk')
$link.TargetPath = $exe
$link.WorkingDirectory = $folder
$link.Description = 'BillCraft Launcher'
$link.Save()
"Installed to $folder"
"Start menu shortcut: $(Test-Path $link.FullName)"
