# 浮幕的构建与发布

## 版本与打包环境

[MinVer](https://github.com/adamralph/minver) 从 Git 历史和 `vX.Y.Z` 标签读取稳定版号，普通开发提交带预发布后缀。
使用有完整历史和标签的仓库。NSIS 从客户端 EXE 读取文件版本，发布工具核对安装包版本和通道标识。

在 Windows x64 上安装 .NET 10 SDK、PowerShell 7.4 或以上版本、Visual C++ x64 构建工具、Windows SDK、
NSIS 3、7-Zip、Python 3 和 GitHub CLI。发布机须能找到 `7z.exe`。安装程序使用 NSIS 的整包 LZMA 压缩。

## 本地验证

在仓库根目录执行以下命令。安装测试使用临时目录和独立的测试注册表项。

```powershell
./scripts/check.ps1
```

在已检出稳定版标签的干净工作区运行以下命令。输出目录为 `artifacts/`，每次打包使用全新的输出目录。

```powershell
$tag = git describe --tags --exact-match HEAD
./scripts/pack.ps1 -Tag $tag
```

工作区内试打包可直接调用 `build-packages.ps1`，通过 `-Version` 和 `-Revision` 明确指定测试版号和提交号。
测试包不要上传到稳定通道。语音模型、FFmpeg 和 Ollama 单独安装。

| 通道 | Windows x64 文件名 | 客户端 |
| --- | --- | --- |
| `wpf-fdd` | `DanmakuLite-X.Y.Z-win-x64-Setup.exe` | WPF，依赖 .NET 10 桌面运行时 |
| `wpf-scd` | `DanmakuLite-X.Y.Z-wpf-scd-win-x64-Setup.exe` | WPF，自包含 |
| `avalonia-fdd` | `DanmakuLite-X.Y.Z-avalonia-fdd-win-x64-Setup.exe` | Avalonia，依赖 .NET 10 运行时 |
| `avalonia-scd` | `DanmakuLite-X.Y.Z-avalonia-scd-win-x64-Setup.exe` | Avalonia，自包含 |

## 正式发布

在 `docs/releases/vX.Y.Z.md` 编写两款客户端共用的更新日志，核对四个安装包的下载链接。缺少该文件时使用 GitHub 自动生成的日志。
维护者确认待发布提交、工作流和依赖后，推送一个全新的稳定版标签。[发布工作流](../.github/workflows/release.yml)
核对版本、提交和是否存在更高版本，构建四个安装包，再从最近三个较低的正式版中选择可用基准。
旧版没有四通道清单时直接跳过。首次上线四通道的版本只需提供完整包。

1. [基准准备脚本](../scripts/prepare-deltas.ps1) 下载历史清单和安装包，验签并核对大小、SHA-256 和通道。
   它只提取[清单](../installer/PackageFiles.txt)内的程序文件，不执行历史安装包。
2. [打包工具](../tools/DanmakuLite.Packaging) 为相同通道生成从指定旧版本直接到目标版本的补丁。
   文件名为 `DanmakuLite-X.Y.Z-通道-from-旧版本-win-x64.dldelta`。
   启动器、安装与卸载脚本、图标或目录协议变更时，`update-layout.txt` 的内容会变化，此时仅提供完整包。
3. [差分库](../src/DanmakuLite.Delta) 按 4 MiB 块处理程序文件。相同的内容直接复制，变化的块引用旧文件附近的数据，
   通过 ZstdSharp.Port 编码。只有补丁体积小于完整包的 70% 才会发布。生成后与签名前分别还原并核对每个文件。
4. 发布工具对每个文件的元数据分别签名，最后再次读取清单、检查签名和文件。只有校验通过的文件和
   `latest.json` 会上传 GitHub Releases。四个通道共用一份更新日志。
5. 配置 OSS 时，先上传所有带版本号的不可变文件，逐个公开回读。全部通过后才替换清单并回读。
   已有同名文件但内容不一致会停止，已发布的同版本清单不可改写。

## 客户端选择与回滚

[客户端](../src/DanmakuLite.Core/Updates) 默认读取
[GitHub 清单](https://github.com/gehongyan/DanmakuLite/releases/latest/download/latest.json)。
用户在「更新设置」选择国内镜像后，客户端只读取
[OSS 清单](https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/latest.json)。
版本检查和文件下载都使用同一来源。OSS 要求直连，GitHub 可跳转到官方发布附件域名。
用户确认切源后，客户端才向另一来源请求清单并重新验签。下载重试保留原通道，不接受比原目标更旧的版本或同版不同内容的完整包。
重试成功后再保存新来源。取消或两边均失败时保留原来源，不循环重试。

清单最多 16 KiB。根字段沿用 WPF 依赖框架版的签名格式，`variants` 放另外三个通道。
每个通道有独立的签名范围，补丁签名同时绑定来源版本和目标安装包摘要。下载地址和文件名由客户端推导。
清单验签和 Windows Authenticode 代码签名各自独立。

正常检查仅接受当前通道的更高版本。用户显式切换通道时允许同版，始终安装完整包。
只有实际运行路径、注册信息、通道和基准全部匹配的安装版才使用增量包。
补丁不可用或还原失败时从同一来源下载已验签的完整包。用户取消、关窗或完整包校验失败时停止当前安装。

快捷方式指向安装目录中的[原生启动器](../src/DanmakuLite.Updater/Launcher.cpp)。
安装版使用 A、B 两个程序目录，当前版本由用户卸载项中的 `ActiveSlot` 决定。
客户端还原和安装器写入时共享 `update.lock`，新程序只写备用目录。
`PendingSlot` 表示已准备好，`TrialSlot` 表示正在试启动。新主窗应在 45 秒内报告就绪，
并继续运行至少 750 毫秒。启动器随后提交版本和通道，再清理旧程序文件。
若试启动失败，启动器会重新打开旧程序。异常中断后，下次从原快捷方式启动会按活动目录恢复。
旧版本迁移先保留原程序的副本。登录、设置、缓存和语音模型始终在用户数据目录，回滚仅恢复程序文件。

## 凭据及分支项目

正式发布工作流在 GitHub Actions 的 Secrets 中读取以下凭据。普通用户无需配置。

| 名称 | 用途 |
| --- | --- |
| `UPDATE_SIGNING_KEY` | Base64 编码的 ECDSA P-256 PKCS#8 私钥，与[客户端公钥](../src/DanmakuLite.Core/Updates/UpdateKey.txt)配对。私钥另行离线备份。 |
| `OSS_ACCESS_KEY_ID`、`OSS_ACCESS_KEY_SECRET` [可选] | 成对设置，仅授予专用目录内的 GetObject 和 PutObject 权限。两项都不设置时只发布 GitHub。 |

分支项目发布前需替换更新源、仓库地址、OSS 存储桶和路径，并使用自己的密钥对。
公钥文件使用 Base64 编码的 SubjectPublicKeyInfo。私钥、访问凭据和个人配置不得进入源码、产物或日志。
更换客户端信任的公钥需要提前规划过渡版本。

## 验证与重试

在包含对应公钥的源码仓库中，下载待验证版本的完整发布文件，再执行以下命令。

```powershell
$tag = git describe --tags --exact-match HEAD
dotnet build tools/DanmakuLite.Packaging -c Release -warnaserror
gh release download $tag --dir artifacts/check
./scripts/verify-release.ps1 -Tag $tag -Directory artifacts/check
python -B -m unittest discover -s tests/release
```

如 GitHub Release 已成功而 OSS 同步失败，请修复凭据或网络问题后运行
`gh workflow run release.yml --ref $tag`。重试会下载和校验已发布的同一批文件，无需重新签名。
如有残缺草稿、同版本内容冲突或已有更高版本，先检查发布记录。不要移动已公开的标签。
