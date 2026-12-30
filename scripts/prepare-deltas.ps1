#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Tag,
    [string]$Directory = (Join-Path $PSScriptRoot '../artifacts'),
    [string[]]$PreviousTags = @(),
    [string]$ArchiveRoot
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$tool = Join-Path $PSScriptRoot '../tools/DanmakuLite.Packaging/bin/Release/net10.0-windows/DanmakuLite.Packaging.dll'
$root = [IO.Path]::GetFullPath($Directory, $PWD.Path)
$version = $Tag.Substring(1)
$include = Get-Content -LiteralPath "$PSScriptRoot/../installer/PackageFiles.txt" | ForEach-Object { "-i!$_" }
foreach ($baseTag in ($PreviousTags | Where-Object { $_ } | Select-Object -First 3)) {
    if ($baseTag -cnotmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Invalid baseline tag.' }
    $from = $baseTag.Substring(1)
    if ("v$([version]$from)" -cne $baseTag -or [version]$from -ge [version]$version) { throw 'Invalid baseline version.' }
    if ($ArchiveRoot) {
        $archive = Join-Path $ArchiveRoot $baseTag
    } else {
        $archive = Join-Path $root "archives/$baseTag"
        gh release download $baseTag --dir $archive --pattern latest.json
    }
    $manifest = Get-Content -LiteralPath "$archive/latest.json" -Raw | ConvertFrom-Json -AsHashtable
    # The original single-file client has no slot protocol or incremental decoder.
    if (!$manifest.ContainsKey('variants')) { continue }
    if (!$ArchiveRoot) {
        gh release download $baseTag --dir $archive --pattern 'DanmakuLite-*-win-x64-Setup.exe'
    }
    # Authenticate all four installers before extracting only known payload names. Never run old code.
    dotnet $tool verify-base $from $archive | Out-Host
    foreach ($id in 'wpf-fdd', 'wpf-scd', 'avalonia-fdd', 'avalonia-scd') {
        $suffix = if ($id -eq 'wpf-fdd') { '' } else { "-$id" }
        $setup = Join-Path $archive "DanmakuLite-$from$suffix-win-x64-Setup.exe"
        $target = Join-Path $root "bases/$from/$id"
        if (Test-Path -LiteralPath $target) { throw 'Use an empty extraction directory.' }
        & 7z.exe e $setup "-o$target" -r -y @include | Out-Null
    }
}
dotnet $tool deltas $version $root
