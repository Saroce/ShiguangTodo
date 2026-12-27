[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'bin'
$release = Join-Path $root '发布'
$stage = Join-Path $bin ('wifi-' + [Guid]::NewGuid().ToString('N'))
$bundle = Join-Path $stage '拾光Todo'
$server = Join-Path $bundle '同步服务'
$zip = Join-Path $stage 'ShiguangTodo-Windows-Android-WiFi.zip'
$keepStage = $false
$null = [IO.Directory]::CreateDirectory($server)
try {
    & "$root\build.ps1" -Output "$bundle\拾光Todo.exe"
    & "$PSScriptRoot\build-android.ps1"

    # Package from an allowlist, never from the user's live release or signing directory.
    Copy-Item -LiteralPath "$bin\mobile-android\ShiguangTodo-Android.apk" -Destination "$bundle\拾光Todo-Android.apk"
    Copy-Item -LiteralPath "$root\LICENSE","$release\使用说明.md" -Destination $bundle
    Get-Content -LiteralPath "$PSScriptRoot\手机使用说明.md" -Raw -Encoding UTF8 |
        Set-Content -LiteralPath "$bundle\手机使用说明.txt" -Encoding UTF8
    foreach ($name in @('启动同步服务.cmd','start.ps1','connect.js','server.js','README.md')) {
        Copy-Item -LiteralPath "$root\sync-server\$name" -Destination $server
    }
    Copy-Item -LiteralPath "$PSScriptRoot\web\merge.js" -Destination $server
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle,$zip,[IO.Compression.CompressionLevel]::Optimal,$true,[Text.Encoding]::UTF8)

    # Publish only the daily-use files. The optional manual server stays in the ZIP.
    $published = @()
    try {
        foreach ($source in @("$bundle\拾光Todo.exe","$bundle\拾光Todo-Android.apk","$bundle\手机使用说明.txt",$zip)) {
            $name = Split-Path -Leaf $source
            $target = Join-Path $release $name
            if ([IO.File]::Exists($target)) {
                [IO.File]::Replace($source,$target,"$stage\$name.old")
            } else {
                [IO.File]::Move($source,$target)
            }
            $published += $name
        }
    } catch {
        # A locked file must not leave a mix of two releases.
        $keepStage = $true
        foreach ($name in $published) {
            if ([IO.File]::Exists("$stage\$name.old")) {
                [IO.File]::Replace("$stage\$name.old","$release\$name","$stage\$name.new")
            } else {
                [IO.File]::Move("$release\$name","$stage\$name.new")
            }
        }
        $keepStage = $false
        throw
    }
    Write-Host "电脑端和手机端已更新到 $release"
} finally {
    $stagePath = (Resolve-Path -LiteralPath $stage).Path
    if (!$keepStage -and (Split-Path -Parent $stagePath) -eq (Resolve-Path -LiteralPath $bin).Path -and
        (Split-Path -Leaf $stagePath) -match '^wifi-[a-f0-9]{32}$' -and !(Get-Item -LiteralPath $stagePath).LinkType) {
        Remove-Item -LiteralPath $stagePath -Recurse -Force
    }
}
