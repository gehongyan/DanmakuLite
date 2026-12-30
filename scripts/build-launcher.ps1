#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [ValidatePattern('^[0-9a-f]{32}$')][string]$TestId
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path -Parent $PSScriptRoot
$root = [IO.Path]::GetFullPath($Output, $PWD.Path)
$null = [IO.Directory]::CreateDirectory($root)

if (!(Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $finder = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $finder -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Install the Visual C++ x64 build tools and Windows SDK.' }
    $vc = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
    # Import only the MSVC tool paths into this build process.
    & $env:ComSpec /d /c "call `"$vc`" >nul && set" | ForEach-Object {
        if ($_ -match '^(PATH|LIB|LIBPATH|INCLUDE)=(.*)$') {
            [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process')
        }
    }
}

$reg = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\DanmakuLite'
$timeout = 45000
if ($TestId) {
    $reg = "Software\DanmakuLite-Test-$TestId"
    $timeout = 3000
}
$names = Get-Content -LiteralPath "$repo/installer/PackageFiles.txt"
if (($names | Sort-Object -Unique).Count -ne $names.Count) { throw 'Duplicate installed path.' }
foreach ($name in $names) {
    if ($name -cnotmatch '^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,99}$') { throw 'Invalid installed name.' }
}

@(
    'constexpr wchar_t Registration[] = LR"(' + $reg + ')";'
    "constexpr DWORD ReadyTimeout = $timeout;"
    'constexpr const wchar_t* PackageFiles[] = {'
    foreach ($name in $names) { '    L"' + $name + '",' }
    '};'
) | Set-Content -LiteralPath "$root/PackageSettings.h" -Encoding utf8NoBOM
@(
    '!define UNINST_KEY "' + $reg + '"'
    if ($TestId) {
        '!define ISOLATED_BOOTSTRAP'
        '!define EXIT_EVENT "Local\DanmakuLite-Test-' + $TestId + '.RequestExit"'
    } else {
        '!define EXIT_EVENT "Local\DanmakuLite.RequestExit"'
    }
    '!macro CleanSlot Folder'
    foreach ($name in $names) { '  Delete "${Folder}\' + $name + '"' }
    '  RMDir "${Folder}"'
    '!macroend'
) | Set-Content -LiteralPath "$root/PackageFiles.nsh" -Encoding utf8NoBOM

Push-Location -LiteralPath $root
try {
    '1 ICON "' + "$repo/src/DanmakuLite/Assets/Floating.ico".Replace('\', '/') + '"' |
        Set-Content -LiteralPath 'Launcher.rc' -Encoding utf8NoBOM
    & rc.exe /nologo /c65001 Launcher.rc
    & cl.exe /nologo /std:c++17 /EHsc /W4 /WX /O1 /MT /utf-8 /guard:cf /I. `
        "$repo/src/DanmakuLite.Updater/Launcher.cpp" Launcher.res /Fe:DanmakuLite.exe `
        /link /SUBSYSTEM:WINDOWS /DYNAMICBASE /HIGHENTROPYVA /NXCOMPAT /guard:cf user32.lib advapi32.lib ole32.lib
}
finally {
    Pop-Location
}
