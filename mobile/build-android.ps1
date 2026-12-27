# Works offline with the standard Android SDK and JDK, including Unity's bundled tools.
[CmdletBinding()]
param(
    [string]$Sdk = $env:ANDROID_SDK_ROOT,
    [string]$Jdk = $env:JAVA_HOME
)
$ErrorActionPreference = 'Stop'
if (!$Sdk) { $Sdk = $env:ANDROID_HOME }
$candidates = @("$env:LOCALAPPDATA\Android\Sdk")
foreach ($drive in ([IO.DriveInfo]::GetDrives() | Where-Object { $_.DriveType -eq 'Fixed' -and $_.IsReady })) {
    if ($Sdk) { break }
    $unity = Join-Path $drive.Name 'Program Files\Unity*\*\*\Editor\Data\PlaybackEngines\AndroidPlayer'
    $other = Join-Path $drive.Name 'Program Files\Unity*\Editor\Data\PlaybackEngines\AndroidPlayer'
    foreach ($folder in (Get-Item -Path $unity,$other -ErrorAction SilentlyContinue)) {
        $candidates += Join-Path $folder.FullName 'SDK'
    }
}
if (!$Sdk) {
    $Sdk = $candidates | Where-Object { Test-Path -LiteralPath "$_\build-tools" } | Select-Object -First 1
}
if (!$Jdk -and $Sdk -and (Test-Path -LiteralPath "$Sdk\..\OpenJDK\bin\javac.exe")) {
    $Jdk = (Resolve-Path -LiteralPath "$Sdk\..\OpenJDK").Path
}
if (!$Jdk -and (Get-Command javac.exe -ErrorAction SilentlyContinue)) {
    $Jdk = Split-Path -Parent (Split-Path -Parent (Get-Command javac.exe).Source)
}
if (!$Jdk -or !(Test-Path -LiteralPath "$Jdk\bin\javac.exe")) { throw 'Set -Jdk to a JDK 8+ directory.' }
if (!$Sdk -or !(Test-Path -LiteralPath "$Sdk\build-tools")) { throw 'Set -Sdk to an Android SDK directory.' }
$platform = Get-ChildItem -Directory -LiteralPath "$Sdk\platforms" |
    Where-Object { $_.Name -match '^android-(\d+)$' -and [int]$Matches[1] -ge 30 } |
    Sort-Object { [int]($_.Name -replace 'android-','') } -Descending | Select-Object -First 1
$tools = Get-ChildItem -Directory -LiteralPath "$Sdk\build-tools" |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' -and [version]$_.Name -ge [version]'30.0.2' } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$platform -or !$tools) { throw 'Requires platform android-30+ and build-tools 30.0.2+.' }
$androidJar = Join-Path $platform.FullName 'android.jar'
$bt = $tools.FullName
$src = Join-Path $PSScriptRoot 'android'
$web = Join-Path $PSScriptRoot 'web'
if (!(Test-Path -LiteralPath "$web\index.html")) { throw 'Missing mobile/web/index.html.' }
$html = Get-Content -LiteralPath "$web\index.html" -Raw -Encoding UTF8
foreach ($asset in [regex]::Matches($html, '(?:href|src)="([^"]+\.(js|css))"')) {
    $name = $asset.Groups[1].Value
    if (!(Test-Path -LiteralPath "$web\$name" -PathType Leaf)) { throw "Missing mobile/web/$name." }
}
$out = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\mobile-android'
$signing = Join-Path $out 'signing'
$store = Join-Path $signing 'shiguang.p12'
$secret = Join-Path $signing 'password.dpapi'
$apk = Join-Path $out 'ShiguangTodo-Android.apk'
$work = Join-Path $out ("work-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $signing,"$work\classes","$work\dex"
function Invoke-ShiguangBuildTool([string]$Path, [string[]]$Arguments) {
    & $Path @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Android build failed at $(Split-Path $Path -Leaf) ($LASTEXITCODE)." }
}
Push-Location -LiteralPath $work
try {
    # Older AAPT2 and zipalign cannot open absolute paths with Chinese characters.
    $mobile = Resolve-Path -LiteralPath $PSScriptRoot -Relative
    Invoke-ShiguangBuildTool "$bt\aapt2.exe" @('compile','--dir',"$mobile\android\res",'-o','resources.zip')
    Invoke-ShiguangBuildTool "$bt\aapt2.exe" @('link','-I',$androidJar,'--manifest',"$mobile\android\AndroidManifest.xml",
        '-A',"$mobile\web",'--java','generated','-o','base.apk','resources.zip')
    $sources = @(Get-ChildItem -LiteralPath "$src\src","$work\generated" -Recurse -Filter '*.java' -File | ForEach-Object FullName)
    Invoke-ShiguangBuildTool "$Jdk\bin\javac.exe" (@('-encoding','UTF-8','-source','8','-target','8','-bootclasspath',
        "$androidJar;$bt\core-lambda-stubs.jar",'-d',"$work\classes") + $sources)
    $classes = @(Get-ChildItem -LiteralPath "$work\classes" -Recurse -Filter '*.class' -File | ForEach-Object FullName)
    Invoke-ShiguangBuildTool "$Jdk\bin\java.exe" (@('-cp',"$bt\lib\d8.jar",'com.android.tools.r8.D8',
        '--release','--min-api','26','--lib',$androidJar,'--output',"$work\dex") + $classes)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $package = [IO.Compression.ZipFile]::Open("$work\base.apk",'Update')
    try { $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($package,"$work\dex\classes.dex",'classes.dex') }
    finally { $package.Dispose() }
    Invoke-ShiguangBuildTool "$bt\zipalign.exe" @('-f','4','base.apk','aligned.apk')

    # Keep a stable, private signing identity across local builds. Never package these files.
    if ((Test-Path -LiteralPath $store) -ne (Test-Path -LiteralPath $secret)) {
        throw 'Incomplete signing identity. Restore both shiguang.p12 and password.dpapi from backup.'
    }
    if (!(Test-Path -LiteralPath $store)) {
        $bytes = New-Object byte[] 32
        $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
        try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
        $env:SHIGUANG_LOCAL_APK_SECRET = [Convert]::ToBase64String($bytes)
        $protected = ConvertTo-SecureString $env:SHIGUANG_LOCAL_APK_SECRET -AsPlainText -Force | ConvertFrom-SecureString
        Invoke-ShiguangBuildTool "$Jdk\bin\keytool.exe" @('-genkeypair','-keystore',"$work\shiguang.p12",
            '-storetype','PKCS12','-alias','shiguang','-keyalg','RSA','-keysize','3072','-validity','10000',
            '-dname','CN=Shiguang Todo local build','-storepass:env','SHIGUANG_LOCAL_APK_SECRET',
            '-keypass:env','SHIGUANG_LOCAL_APK_SECRET','-noprompt')
        Set-Content -LiteralPath $secret -Value $protected -Encoding Ascii
        Move-Item -LiteralPath "$work\shiguang.p12" -Destination $store
    } else {
        $protected = Get-Content -LiteralPath $secret | ConvertTo-SecureString
        $env:SHIGUANG_LOCAL_APK_SECRET = [Net.NetworkCredential]::new('signing', $protected).Password
    }
    Invoke-ShiguangBuildTool "$Jdk\bin\java.exe" @('-jar',"$bt\lib\apksigner.jar",'sign','--ks',$store,
        '--ks-pass','env:SHIGUANG_LOCAL_APK_SECRET','--ks-key-alias','shiguang','--v4-signing-enabled','false',
        '--out',"$work\signed.apk","$work\aligned.apk")
    Invoke-ShiguangBuildTool "$Jdk\bin\java.exe" @('-jar',"$bt\lib\apksigner.jar",'verify','--verbose',"$work\signed.apk")
    Invoke-ShiguangBuildTool "$bt\zipalign.exe" @('-c','4','signed.apk')
    Copy-Item -LiteralPath "$work\signed.apk" -Destination $apk -Force
    Write-Host "APK: $apk"
} finally {
    Pop-Location
    Remove-Item -LiteralPath Env:SHIGUANG_LOCAL_APK_SECRET -ErrorAction SilentlyContinue
    $workPath = (Resolve-Path -LiteralPath $work).Path
    if ((Split-Path -Parent $workPath) -eq (Resolve-Path -LiteralPath $out).Path -and
        (Split-Path $workPath -Leaf) -match '^work-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $workPath -Recurse -Force
    }
}
