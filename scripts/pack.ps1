#Requires -Version 7.4
param([Parameter(Mandatory)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Tag)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Join-Path $PSScriptRoot '..')
$version = $Tag.Substring(1)
if ("v$([version]$version)" -cne $Tag) { throw 'Expected a stable vX.Y.Z tag.' }
$commit = git rev-parse --verify "refs/tags/$Tag^{commit}"
if ($commit -cne (git rev-parse HEAD)) { throw 'Check out the release tag before packaging.' }
if (git status --porcelain --untracked-files=normal) { throw 'Release builds require a clean worktree.' }

dotnet restore DanmakuLite.slnx
dotnet build DanmakuLite.slnx -c Release --no-restore --no-incremental -m:1 -warnaserror
dotnet test DanmakuLite.slnx -c Release --no-build --no-restore
& "$PSScriptRoot/build-packages.ps1" -Version $version -Directory 'artifacts'
