#Requires -Version 7.4
# Also used by local builds. Only pack.ps1 enforces the production tag and runs release checks.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Directory,
    [ValidatePattern('^[a-f0-9]{40}$')][string]$Revision
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path -Parent $PSScriptRoot
$root = [IO.Path]::GetFullPath($Directory, $PWD.Path)
$compiler = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = (Get-Command makensis.exe).Source }
$names = Get-Content -LiteralPath "$repo/installer/PackageFiles.txt"
$bootstrap = Join-Path $root 'bootstrap'
if (Test-Path -LiteralPath "$root/payload") { throw 'Use a fresh output directory for the four payloads.' }

function Copy-PackageNotices([string]$Project, [string]$Output, [bool]$Standalone) {
    Copy-Item -LiteralPath "$repo/LICENSE" -Destination $Output
    $files = [Collections.Generic.List[string]]::new()
    $files.Add("$repo/THIRD-PARTY-NOTICES.txt")
    $files.Add("$repo/src/DanmakuLite.Speech/THIRD-PARTY-NOTICES.txt")
    if ($Project -eq 'DanmakuLite.Avalonia') {
        $files.Add("$repo/src/$Project/THIRD-PARTY-NOTICES.txt")
    }
    $assets = Get-Content -LiteralPath "$repo/src/$Project/obj/project.assets.json" -Raw |
        ConvertFrom-Json -AsHashtable -Depth 100
    foreach ($entry in ($assets.libraries.Keys | Sort-Object)) {
        $item = $assets.libraries[$entry]
        if ($item.type -ne 'package' -or $entry -match '^(MinVer|Avalonia\.BuildServices|Microsoft\.NET\.ILLink\.Tasks)/' -or
            $entry -match '\.NativeAssets\.(?!Win32/)') { continue }
        foreach ($cache in $assets.packageFolders.Keys) {
            $package = Join-Path $cache $item.path
            if (Test-Path -LiteralPath $package) {
                foreach ($file in Get-ChildItem -LiteralPath $package -File) {
                    if ($file.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$') { $files.Add($file.FullName) }
                }
                break
            }
        }
    }
    if ($Standalone) {
        $packs = @('Microsoft.NETCore.App.Runtime.win-x64')
        if ($Project -eq 'DanmakuLite') { $packs += 'Microsoft.WindowsDesktop.App.Runtime.win-x64' }
        foreach ($pack in $packs) {
            $resolved = $assets.project.frameworks.Values.downloadDependencies |
                Where-Object name -eq $pack | Select-Object -First 1
            if (!$resolved) { throw "Missing runtime pack: $pack" }
            $patch = ($resolved.version.Trim('[', ']') -split ',')[0]
            $runtime = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ "$pack/$patch" } |
                Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if (!$runtime) { throw "Missing runtime notices for $pack $patch" }
            $files.Add((Get-ChildItem -LiteralPath $runtime -File | Where-Object Name -Match '^LICENSE(\.txt)?$')[0].FullName)
            if ($pack.StartsWith('Microsoft.NETCore')) { $files.Add("$runtime/THIRD-PARTY-NOTICES.TXT") }
        }
    }
    $seen = [Collections.Generic.HashSet[string]]::new()
    $notices = foreach ($file in $files) {
        if ($seen.Add((Get-FileHash -LiteralPath $file).Hash)) {
            (Get-Content -LiteralPath $file -Raw).TrimEnd()
        }
    }
    ($notices -join "`r`n`r`n") | Set-Content -LiteralPath "$Output/THIRD-PARTY-NOTICES.txt" -Encoding utf8NoBOM
}

Push-Location -LiteralPath $repo
try {
    & "$PSScriptRoot/build-launcher.ps1" -Output $bootstrap
    # Deltas can only replace a slot. Any change to the shared bootstrap or uninstaller
    # must travel through the full installer even if the client itself barely changed.
    $layoutFiles = @('installer/DanmakuLite.nsi', 'installer/UninstallData.nsh', 'installer/UpdateSlots.nsh',
        'installer/PackageFiles.txt', 'scripts/build-launcher.ps1', 'src/DanmakuLite.Updater/Launcher.cpp',
        'src/DanmakuLite/Assets/Floating.ico')
    $layout = foreach ($file in $layoutFiles) { (Get-FileHash -LiteralPath "$repo/$file" -Algorithm SHA256).Hash }
    $fingerprint = [Convert]::ToHexStringLower([Security.Cryptography.SHA256]::HashData(
        [Text.Encoding]::ASCII.GetBytes($layout -join '')))
    $runtimeNotice = Join-Path $bootstrap 'self-contained.txt'
    @(
        '### .NET 10 | MIT | 自包含运行时'
        '此安装包自带运行时。运行时许可和第三方声明见程序目录的 THIRD-PARTY-NOTICES.txt。'
        'https://github.com/dotnet/runtime'
    ) | Set-Content -LiteralPath $runtimeNotice -Encoding utf8NoBOM

    foreach ($id in 'wpf-fdd', 'wpf-scd', 'avalonia-fdd', 'avalonia-scd') {
        $wpf = $id.StartsWith('wpf')
        $standalone = $id.EndsWith('scd')
        $project = if ($wpf) { 'DanmakuLite' } else { 'DanmakuLite.Avalonia' }
        $flavor = $(if ($wpf) { 'WPF' } else { 'Avalonia' }) + $(if ($standalone) { ' · 自包含' } else { ' · 依赖框架' })
        $suffix = if ($id -eq 'wpf-fdd') { '' } else { "-$id" }
        $path = Join-Path $root "payload/$id"
        $setup = Join-Path $root "DanmakuLite-$Version$suffix-win-x64-Setup.exe"
        $options = @('publish', "src/$project/$project.csproj", '-c', 'Release', '-r', 'win-x64',
            '--self-contained', $standalone.ToString().ToLowerInvariant(), '-m:1', '-warnaserror', '--nologo',
            '-p:PublishSingleFile=true', '-p:DebugType=None', '-p:DebugSymbols=false', '-o', $path)
        if ($Revision) { $options += "-p:MinVerVersionOverride=$Version", "-p:SourceRevisionId=$Revision" }
        if ($standalone) { $options += "-p:PackageNotices=$runtimeNotice" }
        dotnet @options
        $exe = Get-Item -LiteralPath "$path/$project.exe"
        if ($exe.VersionInfo.ProductVersion.Split('+')[0] -cne $Version -or $exe.VersionInfo.FileVersion -cne "$Version.0") {
            throw "Unexpected $id version $($exe.VersionInfo.ProductVersion)"
        }
        Copy-PackageNotices $project $path $standalone
        Set-Content -LiteralPath "$path/update-layout.txt" -Value $fingerprint -Encoding ascii -NoNewline
        foreach ($item in Get-ChildItem -LiteralPath $path -Force) {
            if ($item.PSIsContainer -or $names -cnotcontains $item.Name) { throw "Unknown payload: $item" }
        }
        & $compiler /WX /INPUTCHARSET UTF8 /V2 "/DBOOTSTRAP=$bootstrap" "/DPAYLOAD=$path" `
            "/DCLIENT=$project.exe" "/DCHANNEL=$id" "/DFLAVOR=$flavor" "/DOUTPUT=$setup" installer\DanmakuLite.nsi
        $file = Get-Item -LiteralPath $setup
        if ($file.VersionInfo.FileVersion -cne "$Version.0" -or $file.VersionInfo.Comments -cne $id) {
            throw "Unexpected installer metadata for $id"
        }
        Write-Output "$($file.Name)  $($file.Length) bytes"
    }
}
finally {
    Pop-Location
}
