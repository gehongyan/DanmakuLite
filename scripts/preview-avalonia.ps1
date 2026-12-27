#Requires -Version 7.4

[CmdletBinding()]
param(
    [string]$OutputRoot = (Join-Path $PSScriptRoot '../artifacts')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$destination = [IO.Path]::GetFullPath($OutputRoot, $PWD.Path)

function Copy-DependencyNotices {
    param([string]$Project, [string]$Target)

    $assetsFile = Join-Path $Project 'obj/project.assets.json'
    $assets = Get-Content -LiteralPath $assetsFile -Raw | ConvertFrom-Json -AsHashtable
    $seen = [Collections.Generic.HashSet[string]]::new()
    foreach ($entry in $assets.libraries.GetEnumerator()) {
        if ($entry.Value.type -ne 'package') { continue }
        $id = $entry.Key.Split('/')[0]
        if ($id -in 'Microsoft.NET.ILLink.Tasks', 'MinVer', 'Avalonia.BuildServices') { continue }
        if ($id -match '^.+\.NativeAssets\.(?!Win32$)') { continue }

        foreach ($folder in $assets.packageFolders.Keys) {
            $path = Join-Path $folder $entry.Value.path
            if (-not (Test-Path -LiteralPath $path -PathType Container)) { continue }
            foreach ($file in Get-ChildItem -LiteralPath $path -File) {
                if ($file.Name -notmatch '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$') { continue }
                # 多个依赖会带上完全相同的第三方声明。每份原文只保留一次。
                if ($seen.Add((Get-FileHash -LiteralPath $file.FullName).Hash)) {
                    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $Target "$id-$($file.Name)")
                }
            }
            break
        }
    }
}

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $project = 'src/DanmakuLite.Avalonia'
    $revision = git rev-parse --short HEAD
    $name = "DanmakuLite-Avalonia-$revision-win-x64"
    $out = Join-Path $destination $name
    $archive = "$out.zip"
    if ((Test-Path -LiteralPath $out) -or (Test-Path -LiteralPath $archive)) {
        throw '预览包已存在，请使用 -OutputRoot 指定新的输出位置。'
    }

    # 原生图形库随程序分发，启动时无需向临时目录解压。
    dotnet publish "$project/DanmakuLite.Avalonia.csproj" -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -m:1 -warnaserror -o $out
    foreach ($file in 'DanmakuLite.Avalonia.exe', 'av_libglesv2.dll', 'libSkiaSharp.dll', 'libHarfBuzzSharp.dll') {
        if (-not (Test-Path -LiteralPath (Join-Path $out $file) -PathType Leaf)) {
            throw "预览包缺少 $file"
        }
    }

    $notices = New-Item -Path (Join-Path $out 'licenses') -ItemType Directory
    Copy-Item -LiteralPath 'LICENSE', 'THIRD-PARTY-NOTICES.txt' -Destination $notices.FullName
    foreach ($module in 'Avalonia', 'Speech') {
        Copy-Item -LiteralPath "src/DanmakuLite.$module/THIRD-PARTY-NOTICES.txt" `
            -Destination (Join-Path $notices.FullName "$module-THIRD-PARTY-NOTICES.txt")
    }
    Copy-DependencyNotices -Project $project -Target $notices.FullName

    $demo = '@echo off', 'start "" "%~dp0DanmakuLite.Avalonia.exe" --demo'
    Set-Content -LiteralPath (Join-Path $out '离线演示.cmd') -Value $demo -Encoding ascii
    [IO.Compression.ZipFile]::CreateFromDirectory($out, $archive)
    Get-Item -LiteralPath $archive | Select-Object FullName, Length
}
finally {
    Pop-Location
}
