$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = @("System.dll","System.Core.dll","System.Xaml.dll","System.Drawing.dll","System.Windows.Forms.dll","System.Web.Extensions.dll","WPF\WindowsBase.dll","WPF\PresentationCore.dll","WPF\PresentationFramework.dll") | ForEach-Object { "/r:$fx\$_" }
$files = Get-ChildItem -LiteralPath src -Filter *.cs | ForEach-Object { $_.FullName }
$refs += @("/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd","/r:$env:WINDIR\System32\WinMetadata\Windows.Globalization.winmd")
& "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /target:winexe /win32icon:src\app.ico /win32manifest:src\app.manifest /resource:src\skin.xaml,skin /out:Shiguang.exe @refs @files
if ($LASTEXITCODE -ne 0) {throw "Build failed"}
