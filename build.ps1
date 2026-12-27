param([string]$Output = "发布\拾光Todo.exe")
$ErrorActionPreference = "Stop"
if (![IO.Path]::IsPathRooted($Output)) { $Output = Join-Path $PSScriptRoot $Output }
$null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output))
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = @("System.dll","System.Core.dll","System.Xaml.dll","System.Drawing.dll","System.Windows.Forms.dll","System.Web.Extensions.dll","WPF\WindowsBase.dll","WPF\PresentationCore.dll","WPF\PresentationFramework.dll") | ForEach-Object { "/r:$fx\$_" }
$files = Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter *.cs | ForEach-Object { $_.FullName }
$refs += @("/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd","/r:$env:WINDIR\System32\WinMetadata\Windows.Globalization.winmd")
$refs += "/r:$fx\System.Security.dll"
$refs += @("/resource:sync-server\server.js,mobile.server.js","/resource:sync-server\connect.js,mobile.connect.js","/resource:mobile\web\merge.js,mobile.merge.js")
Push-Location -LiteralPath $PSScriptRoot
try {
    & "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /target:winexe /win32icon:src\app.ico /win32manifest:src\app.manifest /resource:src\skin.xaml,skin "/out:$Output" @refs @files
    if ($LASTEXITCODE -ne 0) {throw "Build failed"}
    Write-Host "Windows: $Output"
} finally {
    Pop-Location
}
