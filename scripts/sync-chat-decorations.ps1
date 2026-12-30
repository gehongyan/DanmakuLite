# 只在维护资源表时运行。安装包包含公开静态资源索引，不包含图片、房间或用户数据。
[CmdletBinding()]
param(
    [string] $TitleFile,
    [string] $WealthFile
)

$ErrorActionPreference = 'Stop'
$directory = Join-Path $PSScriptRoot '../src/DanmakuLite.Core/Presentation/Decorations'

function Read-LiveConfig([string] $Path, [string] $Endpoint) {
    if ($Path) {
        $response = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    }
    else {
        $url = "https://api.live.bilibili.com/xlive/$Endpoint"
        $response = Invoke-RestMethod -Uri $url -TimeoutSec 20 -MaximumRedirection 0
    }
    if ($response.code -ne 0 -or !$response.data) {
        throw "直播资源表读取失败，返回码 $($response.code)"
    }
    return $response.data
}

function Get-LiveImage([string] $Url) {
    $cdn = '^https?://(?:i[0-2]|s[12])\.hdslb\.com/bfs/'
    $image = '((?:vc|live|live/mlive)/[a-f0-9]{40}\.(?:png|jpg|webp|vnd\.mozilla\.apng))\z'
    if ($Url -cnotmatch ($cdn + $image)) {
        throw "图片地址格式异常 $Url"
    }
    return $Matches[1]
}

$titles = (Read-LiveConfig $TitleFile 'web-ucenter/v1/user_title/GetTitles').list
$wealth = Read-LiveConfig $WealthFile 'general-interface/v1/content/get?key=wealth'
$bubbles = ($wealth.content | ConvertFrom-Json).danmu_bubble_bg
if ($titles.Count -lt 1200 -or $bubbles.Count -lt 170) {
    throw '头衔或气泡表不完整，已保留现有索引。'
}

$keys = @{}
$titleRows = foreach ($title in $titles | Sort-Object tid, grade) {
    $id = $title.identification
    $alias = $title.identification_old
    if ($id -eq $alias) { $alias = '' }
    $name = ([string]$title.name).Trim()
    if ($id -cnotmatch '^title-\d+-\d+\z' -or $keys[$id] -or $alias -cnotmatch '^[a-z0-9-]{0,48}\z' -or
        ($alias -and $keys[$alias]) -or !$name -or $name -match '[\r\n\t]' -or
        $title.height -le 0 -or $title.width -le 0) {
        throw "头衔数据异常 $id"
    }
    $keys[$id] = $true
    if ($alias) { $keys[$alias] = $true }
    $width = [int][Math]::Round(20 * $title.width / $title.height)
    if ($width -lt 16 -or $width -gt 100) { throw "头衔尺寸异常 $id" }
    $image = Get-LiveImage $title.web_pic_url
    if ($image.StartsWith('live/')) {
        # 原图可能是大图或动态格式，取官方 CDN 静态缩略图。
        $image += '@' + (3 * $width) + 'w.png'
    }
    $id, $alias, $width, $name, $image -join [char]9
}

$keys = @{}
$bubbleRows = foreach ($bubble in $bubbles | Sort-Object id) {
    $id = [int]$bubble.id
    $web = $bubble.web
    if ($id -le 0 -or $keys[$id] -or $web.width -ne 114 -or $web.height -ne 84 -or $web.animated) {
        throw "气泡编号或切片尺寸异常 $id"
    }
    $keys[$id] = $true
    $image = Get-LiveImage $web.url
    $id, $image -join [char]9
}

$null = [IO.Directory]::CreateDirectory($directory)
$encoding = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllLines((Join-Path $directory 'Titles.tsv'), [string[]]$titleRows, $encoding)
[IO.File]::WriteAllLines((Join-Path $directory 'Bubbles.tsv'), [string[]]$bubbleRows, $encoding)
Write-Output "已生成 $($titleRows.Count) 个头衔和 $($bubbleRows.Count) 个气泡的公开资源索引。"
