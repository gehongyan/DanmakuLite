# 更新两端共用的官方消费等级图片索引。常规构建和应用启动都不执行此脚本。
[CmdletBinding()]
param(
    [string] $InputFile
)

$ErrorActionPreference = 'Stop'
$endpoint = 'https://api.live.bilibili.com/xlive/general-interface/v1/content/get?key=wealth'
if ($InputFile) {
    $entries = Get-Content -LiteralPath $InputFile -Raw | ConvertFrom-Json
}
else {
    $response = Invoke-RestMethod -Uri $endpoint -TimeoutSec 20 -MaximumRedirection 0
    if ($response.code -ne 0) {
        throw "无法获取等级资源表，返回码 $($response.code)"
    }
    $entries = ($response.data.content | ConvertFrom-Json).wealth_level_medal
}

$medals = @{}
foreach ($item in $entries) {
    $id = [int] $item.id
    if ($id -lt 1 -or $id -gt 999 -or $medals.ContainsKey($id)) {
        throw "等级编号无效或重复 $id"
    }
    if ($item.url -cnotmatch '^https://(?:i[0-2]|s[12])\.hdslb\.com/bfs/live/([a-f0-9]{40}\.(?:png|webp))\z') {
        throw "等级 $id 的图片不是预期的公开 CDN 资源"
    }

    $file = $Matches[1]
    # 动态勋章请求 CDN 输出对应静态帧，避免依赖系统 WebP 扩展和常驻动画。
    if ($file.EndsWith('.webp')) {
        $file += '@108w_48h.png'
    }
    $medals[$id] = $file
}
if ($medals.Count -lt 80 -or $medals.Count -ne ($medals.Keys | Measure-Object -Maximum).Maximum) {
    throw '资源表不完整，保留现有索引。'
}

$lines = @(
    '// 由 scripts/sync-wealth-medals.ps1 从 B 站公开的 wealth_level_medal 表生成。'
    'namespace DanmakuLite.Presentation;'
    ''
    'internal static class WealthMedalCatalog'
    '{'
    '    private const string BaseUrl = "https://i0.hdslb.com/bfs/live/";'
    ''
    '    internal static string? Url(int level) => level switch'
    '    {'
    foreach ($id in $medals.Keys | Sort-Object) {
        '        {0} => BaseUrl + "{1}",' -f $id, $medals[$id]
    }
    '        _ => null'
    '    };'
    '}'
)
$target = Join-Path $PSScriptRoot '../src/DanmakuLite.Core/Presentation/WealthMedalCatalog.cs'
[IO.File]::WriteAllLines($target, [string[]] $lines, [Text.UTF8Encoding]::new($false))
Write-Output "已同步 $($medals.Count) 个等级的图片地址。"
