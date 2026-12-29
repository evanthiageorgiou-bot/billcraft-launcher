# Builds BillCraft Launcher.exe with the C# compiler that comes with Windows.
$ErrorActionPreference = 'Stop'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$net\csc.exe" /nologo /target:winexe /optimize+ "/win32icon:$PSScriptRoot\src\icon.ico" "/out:$PSScriptRoot\BillCraft Launcher.exe" `
    "/resource:$PSScriptRoot\src\Window.xaml,Window.xaml" `
    "/r:$net\WPF\PresentationFramework.dll" "/r:$net\WPF\PresentationCore.dll" "/r:$net\WPF\WindowsBase.dll" "/r:$net\System.Xaml.dll" "/r:$net\System.Web.Extensions.dll" "/r:$net\System.IO.Compression.dll" "/r:$net\System.IO.Compression.FileSystem.dll" "/r:$net\Microsoft.VisualBasic.dll" `
    (Get-ChildItem "$PSScriptRoot\src\*.cs").FullName
if ($LASTEXITCODE) { throw "Build failed" }
"Built BillCraft Launcher.exe"
