#Requires -Version 7.4
using namespace System.Security.Cryptography
using namespace System.Text.Json

param(
    [Parameter(Mandatory)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Tag,
    [string]$Directory = (Join-Path $PSScriptRoot '../artifacts')
)

$ErrorActionPreference = 'Stop'
$version = $Tag.Substring(1)
if ("v$([version]$version)" -cne $Tag) { throw 'Expected a stable vX.Y.Z tag.' }
$file = Get-Item -LiteralPath (Join-Path $Directory "DanmakuLite-$version-win-x64-Setup.exe")
if ($file.VersionInfo.FileVersion -cne "$version.0" -or $file.Length -lt 1 -or $file.Length -gt 32MB) {
    throw 'Installer does not match the release tag or size limits.'
}
$hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$manifest = Get-Item -LiteralPath (Join-Path $Directory 'latest.json')
if ($manifest.Length -lt 1 -or $manifest.Length -gt 16KB) { throw 'Invalid manifest size.' }

$json = [Text.UTF8Encoding]::new($false, $true).GetString([IO.File]::ReadAllBytes($manifest.FullName))
$document = [JsonDocument]::Parse($json, [JsonDocumentOptions]@{ MaxDepth = 8 })
try {
    $data = $document.RootElement
    # GetProperty is case-sensitive. Requiring exactly four entries also rules out duplicate fields.
    if (@($data.EnumerateObject()).Count -ne 4 -or
        !$version.Equals($data.GetProperty('version').GetString(), [StringComparison]::Ordinal) -or
        $data.GetProperty('size').GetInt64() -ne $file.Length -or
        !$hash.Equals($data.GetProperty('sha256').GetString(), [StringComparison]::Ordinal)) {
        throw 'Manifest does not match the release tag, installer size or SHA-256.'
    }
    $signature = [Convert]::FromBase64String($data.GetProperty('signature').GetString())
} finally {
    $document.Dispose()
}

$payload = [Text.Encoding]::UTF8.GetBytes("DanmakuLite/win-x64`n$version`n$($file.Length)`n$hash`n")
$path = Join-Path $PSScriptRoot '../src/DanmakuLite/Updates/UpdateKey.txt'
$public = [Convert]::FromBase64String((Get-Content -LiteralPath $path -Raw).Trim())
$key = [ECDsa]::Create()
try {
    $read = 0
    $key.ImportSubjectPublicKeyInfo($public, [ref]$read)
    if ($read -ne $public.Length -or $key.ExportParameters($false).Curve.Oid.Value -ne [ECCurve+NamedCurves]::nistP256.Oid.Value -or
        !$key.VerifyData($payload, $signature, [HashAlgorithmName]::SHA256, [DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)) {
        throw 'Manifest signature does not match the public key embedded in the client.'
    }
} finally {
    $key.Dispose()
}
Write-Output "Verified $($file.Name)  $($file.Length) bytes  SHA-256 $hash"
