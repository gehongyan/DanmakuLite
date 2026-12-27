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
    # WPF 的 XAML 设计时编译需要读取本轮构建的共享程序集。
    $previousConfiguration = $env:Configuration
    try {
        $env:Configuration = $Configuration
        dotnet format $solution --no-restore --verify-no-changes
    }
    finally {
        $env:Configuration = $previousConfiguration
    }
    dotnet test $solution -c $Configuration --no-restore --no-build
    python -B -m unittest discover -s tests/release
}
finally {
    Pop-Location
}
