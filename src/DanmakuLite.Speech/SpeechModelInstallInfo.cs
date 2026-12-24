using System.Text;

namespace DanmakuLite.Speech;

public sealed class SpeechModelInstallInfo
{
    private readonly SpeechFiles _files;

    internal SpeechModelInstallInfo(SpeechFiles files, string folder)
    {
        _files = files;
        Folder = folder;
        DownloadBytes = SpeechFiles.RuntimePackage.Size + files.Models.Sum(file => (long)file.Size);
        InstalledBytes = files.Installed.Sum(file => (long)file.Size);
    }

    public string Folder { get; }
    public long DownloadBytes { get; }
    public long InstalledBytes { get; }
    public string DownloadSize => $"约 {DownloadBytes / 1_000_000d:0} MB";
    public string InstalledSize => $"约 {InstalledBytes / 1_000_000d:0} MB";

    public string ManualInstructions
    {
        get
        {
            var text = new StringBuilder();
            text.AppendLine("1. 下载 Windows x64 识别组件")
                .AppendLine("从 NuGet 下载下面的压缩包。用 7-Zip 打开，或将 .nupkg 扩展名改为 .zip 后解压。")
                .AppendLine();
            AppendFile(SpeechFiles.RuntimePackage, SpeechFiles.RuntimeBase);
            text.AppendLine("2. 取出两个 DLL")
                .AppendLine("打开压缩包中的 runtimes/win-x64/native/，将下列两个文件直接复制到上方安装目录。无需复制整个文件夹。")
                .AppendLine();
            foreach (var file in SpeechFiles.Libraries) AppendFile(file);

            text.AppendLine("3. 下载模型和词表")
                .AppendLine("从 Hugging Face 逐个下载以下文件，与两个 DLL 放在同一层。请使用本模型对应的 tokens.txt，不要混用其他模型的词表。")
                .AppendLine();
            foreach (var file in _files.Models) AppendFile(file, _files.ModelBase);

            text.AppendLine("4. 校验并重新检测")
                .AppendLine($"安装目录中应有上述 {_files.Installed.Length} 个文件。可在 PowerShell 中用以下命令核对 SHA-256。")
                .AppendLine("Get-FileHash -LiteralPath '文件完整路径' -Algorithm SHA256")
                .AppendLine()
                .Append("回到设置，若仍显示「下载安装」，再点击一次即可重新校验。文件完整时不会重复下载。若显示「已安装」或「开启字幕」，进入开播的房间开启字幕即可。浮幕会在转写前再次校验文件。");
            return text.ToString();

            void AppendFile(SpeechFile file, string? source = null)
            {
                text.AppendLine(file.Name);
                if (source != null) text.AppendLine(source + file.Name);
                text.AppendLine($"{file.Size:N0} 字节 · SHA-256").AppendLine(file.Sha256).AppendLine();
            }
        }
    }
}
