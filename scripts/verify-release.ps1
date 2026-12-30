#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Tag,
    [string]$Directory = (Join-Path $PSScriptRoot '../artifacts')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$version = $Tag.Substring(1)
if ("v$([version]$version)" -cne $Tag) { throw 'Expected a stable vX.Y.Z tag.' }
$tool = Join-Path $PSScriptRoot '../tools/DanmakuLite.Packaging/bin/Release/net10.0-windows/DanmakuLite.Packaging.dll'
if (!(Test-Path -LiteralPath $tool)) { throw 'Build DanmakuLite.Packaging in Release configuration first.' }
dotnet $tool verify $version ([IO.Path]::GetFullPath($Directory, $PWD.Path))
