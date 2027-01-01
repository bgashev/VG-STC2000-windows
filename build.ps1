# Сборка компилятором, который уже есть в Windows. -Preview: снимки экранов без прав администратора
param([switch]$Preview, [string]$Out = "$PSScriptRoot\release\VG-STC2000-Cam-Driver.exe")
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"; $src = "$PSScriptRoot\src"
$opt = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/target:winexe','/warn:4',"/win32icon:$src\app.ico",
  '/r:System.ServiceProcess.dll',"/r:$net\System.Xaml.dll","/r:$net\WPF\WindowsBase.dll","/r:$net\WPF\PresentationCore.dll","/r:$net\WPF\PresentationFramework.dll",
  "/resource:$src\SetupWindow.xaml,SetupWindow.xaml","/resource:$src\camera.png,camera.png","/resource:$src\firmware.patch,firmware.patch","/out:$Out")
if ($Preview) { $opt += '/define:PREVIEW' } else { $opt += "/win32manifest:$src\app.manifest" }
& "$net\csc.exe" @opt (Get-ChildItem "$src\*.cs").FullName
exit $LASTEXITCODE
