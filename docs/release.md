# 浮幕的构建与发布

## 版本来源

[MinVer](https://github.com/adamralph/minver) 从 Git 历史和 `vX.Y.Z` 标签读取版本号。第一个公开版本是 `v0.2.0`。普通开发提交带预发布后缀。设置页读取应用程序集版本，NSIS 从发布后的 EXE 读取文件版本。请使用完整克隆并获取标签。

## 本机构建

使用 Windows x64、.NET 10 SDK、PowerShell 7.4 或以上版本。打包需要 NSIS 3，工作流使用 3.12.0。测试不会调用付费翻译服务。以下命令在已检出对应标签的干净工作区执行。

```powershell
git fetch --tags
git switch --detach v0.2.0
pwsh -NoProfile -File scripts/pack.ps1 -Tag v0.2.0
```

打包脚本执行还原、编译、测试、发布、NSIS 打包和版本检查。输出目录是 `artifacts/`。单文件程序依赖 .NET 10 Desktop Runtime x64。语音模型、FFmpeg 和 Ollama 独立安装。

## 发布下一个稳定版

维护者先确认待发布的提交、工作流和依赖可信，再为该提交推送全新的稳定版标签。例如发布下一个补丁版本时，在已验证的 main 分支执行以下命令。

```powershell
git push origin main
git tag -a v0.2.1 -m "浮幕 v0.2.1"
git push origin refs/tags/v0.2.1
```

[发布工作流](../.github/workflows/release.yml) 只处理稳定版标签。它检查版本递增，在 Windows 上打包，生成并验证签名清单，将安装包和 `latest.json` 发布到 GitHub Releases。配置了 OSS 时，先上传带版本号的完整安装包并公开回读校验，最后替换清单并回读。没有增量包。已发布的安装包不能用不同内容覆盖。

客户端优先读取 [OSS 清单](https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/latest.json)，失败时读取 [GitHub 清单](https://github.com/gehongyan/DanmakuLite/releases/latest/download/latest.json)。客户端仅接受版本更高、签名有效的清单，使用固定来源和文件名下载，验证大小及 SHA-256。签名用于浮幕的更新校验。Windows Authenticode 是单独的代码签名机制。

## 凭据及分支项目

发布所需的密钥仅在 GitHub Actions 的加密 Secrets 中配置。普通用户无需配置。

| 名称 | 用途 |
| --- | --- |
| `UPDATE_SIGNING_KEY` | Base64 编码的 ECDSA P-256 PKCS#8 私钥，与 [客户端公钥](../src/DanmakuLite/Updates/UpdateKey.txt) 配对。私钥应另行离线备份。 |
| `OSS_ACCESS_KEY_ID`、`OSS_ACCESS_KEY_SECRET` [可选] | 成对设置。仅授予专用目录内的 GetObject 和 PutObject 权限。两项都不设置时只发布到 GitHub。 |

分支项目发布前需替换更新源、仓库地址、OSS 存储桶和路径，使用自己的密钥对。公钥文件使用 Base64 编码的 SubjectPublicKeyInfo。不要把私钥、访问凭据或个人配置放进代码、构建产物或日志。更换已发布客户端信任的公钥需要提前规划过渡版本。

## 验证及重试

从同一版本下载两个文件后，在包含源码和对应公钥的仓库里执行校验。以下示例使用 GitHub CLI。

```powershell
gh release download v0.2.0 --dir artifacts/check
pwsh -NoProfile -File scripts/verify-release.ps1 -Tag v0.2.0 -Directory artifacts/check
python -B -m unittest discover -s tests/release
```

如 GitHub Release 已成功而 OSS 同步失败，请修复凭据或网络问题，再运行 `gh workflow run release.yml --ref v0.2.0`，将示例标签换成实际版本。流程会复用已发布的两个文件并重新校验。如有残缺草稿、同版本内容冲突或已发布更高版本，先检查发布记录。不要移动已公开的标签。
