#Requires -Version 7.4
using namespace System.Security.Cryptography
param([Parameter(Mandatory)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Tag)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$version = $Tag.Substring(1)
if ("v$([version]$version)" -cne $Tag) { throw 'Expected a stable vX.Y.Z tag.' }
$file = Get-Item -LiteralPath "artifacts/DanmakuLite-$version-win-x64-Setup.exe"
if ($file.VersionInfo.FileVersion -cne "$version.0" -or $file.Length -lt 1 -or $file.Length -gt 32MB) {
    throw 'Installer does not match the release tag or size limits.'
}
$hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$payload = [Text.Encoding]::UTF8.GetBytes("DanmakuLite/win-x64`n$version`n$($file.Length)`n$hash`n")
$key = [ECDsa]::Create()
try {
    if ($env:UPDATE_SIGNING_KEY) {
        $private = [Convert]::FromBase64String($env:UPDATE_SIGNING_KEY)
    } else {
        $keyFile = Join-Path $env:LOCALAPPDATA 'DanmakuLite.Publish/updates-p256.dpapi'
        $private = [ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyFile), $null, [DataProtectionScope]::CurrentUser)
    }
    $key.ImportPkcs8PrivateKey($private, [ref]$null)
    $public = (Get-Content src/DanmakuLite/Updates/UpdateKey.txt -Raw).Trim()
    if ([Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) -cne $public) {
        throw 'The signing key does not match the public key embedded in the client.'
    }
    $signature = $key.SignData($payload, [HashAlgorithmName]::SHA256, [DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
    [ordered]@{
        version = $version
        size = $file.Length
        sha256 = $hash
        signature = [Convert]::ToBase64String($signature)
    } | ConvertTo-Json | Set-Content -LiteralPath 'artifacts/latest.json' -Encoding utf8NoBOM
} finally {
    if ($private) { [Array]::Clear($private, 0, $private.Length) }
    $key.Dispose()
}
