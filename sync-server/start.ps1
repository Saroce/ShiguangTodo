[CmdletBinding()]
param(
    [ValidateRange(1,65535)][int]$Port = 43861,
    [string]$HostAddress = '0.0.0.0',
    [string]$DataDir = (Join-Path $env:LOCALAPPDATA 'ShiguangSync'),
    [switch]$InitOnly
)
$ErrorActionPreference = 'Stop'

# CertificateRequest + an ephemeral key never touches Windows' certificate stores.
function Initialize-ShiguangTls {
    param([string]$File)
    if (Test-Path -LiteralPath $File) { return }
    $rsa = [Security.Cryptography.RSACng]::new(2048)
    $cert = $null
    try {
        $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
            'CN=Shiguang Todo Sync', $rsa, [Security.Cryptography.HashAlgorithmName]::SHA256,
            [Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $now = [DateTimeOffset]::UtcNow
        $cert = $request.CreateSelfSigned($now.AddDays(-1), $now.AddYears(5))
        $key = $rsa.Key.Export([Security.Cryptography.CngKeyBlobFormat]::Pkcs8PrivateBlob)
        $pem = @(
            '-----BEGIN PRIVATE KEY-----'
            [Convert]::ToBase64String($key, [Base64FormattingOptions]::InsertLineBreaks)
            '-----END PRIVATE KEY-----'
            '-----BEGIN CERTIFICATE-----'
            [Convert]::ToBase64String($cert.RawData, [Base64FormattingOptions]::InsertLineBreaks)
            '-----END CERTIFICATE-----'
            ''
        ) -join [Environment]::NewLine
        $stream = [IO.File]::Open($File, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = [Text.Encoding]::ASCII.GetBytes($pem)
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
    } finally {
        if ($cert) { $cert.Dispose() }
        $rsa.Dispose()
    }
}

$DataDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DataDir)
[void][IO.Directory]::CreateDirectory($DataDir)
if (-not $env:SG_CERT -and -not $env:SG_KEY) {
    Initialize-ShiguangTls (Join-Path $DataDir 'local.pem')
}
if ($InitOnly) { return }

$node = Join-Path $PSScriptRoot 'node.exe'
if (-not (Test-Path -LiteralPath $node -PathType Leaf)) {
    $node = (Get-Command node.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $node) { throw '未找到 Node.js。请安装 22.13 或更高版本的 Node.js 后重试。' }
}
$version = [version](& $node -p 'process.versions.node')
if ($version -lt [version]'22.13.0' -or ($version.Major -eq 23 -and $version.Minor -lt 4)) {
    throw '此版本的 Node.js 不支持内置 SQLite。请更新至 Node.js 22.13 或 24 及以上版本。'
}
& $node (Join-Path $PSScriptRoot 'server.js') $DataDir $HostAddress $Port
if ($LASTEXITCODE -ne 0) { throw '同步服务已停止，请查看上方提示。' }
