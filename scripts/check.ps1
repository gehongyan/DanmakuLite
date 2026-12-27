#Requires -Version 7.4

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$solution = 'DanmakuLite.slnx'

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    if (-not $NoRestore) {
        dotnet restore $solution
    }

    dotnet build $solution -c $Configuration --no-restore --no-incremental -m:1 -warnaserror
    dotnet format $solution --no-restore --verify-no-changes
    dotnet test $solution -c $Configuration --no-restore --no-build
    python -B -m unittest discover -s tests/release
}
finally {
    Pop-Location
}
