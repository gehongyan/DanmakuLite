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

$compiler = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = (Get-Command makensis.exe).Source }
dotnet restore DanmakuLite.slnx
dotnet build DanmakuLite.slnx -c Release --no-restore --no-incremental -m:1
dotnet test DanmakuLite.slnx -c Release --no-build --no-restore
dotnet publish src/DanmakuLite/DanmakuLite.csproj -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false --no-restore -m:1 -o artifacts/win-x64
$app = Get-Item -LiteralPath 'artifacts/win-x64/DanmakuLite.exe'
if ($app.VersionInfo.ProductVersion.Split('+')[0] -cne $version -or $app.VersionInfo.FileVersion -cne "$version.0") {
    throw "MinVer produced $($app.VersionInfo.ProductVersion) instead of $Tag. Fetch history and tags."
}
& $compiler /WX /INPUTCHARSET UTF8 /V2 installer\DanmakuLite.nsi
$package = Get-Item -LiteralPath "artifacts/DanmakuLite-$version-win-x64-Setup.exe"
if ($package.VersionInfo.FileVersion -cne "$version.0") { throw 'Unexpected NSIS installer version.' }
Write-Output "$($package.Name)  $($package.Length) bytes"
