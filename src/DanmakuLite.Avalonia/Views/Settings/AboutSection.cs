using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class AboutSection(DesktopShell shell)
{
    private const string Repository = "https://github.com/gehongyan/DanmakuLite";

    internal Control Build()
    {
        Button source = Ui.Button("代码仓库", () => shell.Desktop.Open(Repository), "link");
        Button versions = Ui.Button("发布记录", () => shell.Desktop.Open($"{Repository}/releases"), "link");
        Button licenses = Ui.Button("开源许可", () => _ = ShowLicenses(), "link");
        source.IsEnabled = versions.IsEnabled = !shell.Context.Demo;
        return Fields.Section("关于浮幕", Ui.Text("Avalonia 客户端 · 本地预览版", "subtle"),
            Ui.Inline(3, source, versions, licenses));
    }

    private async Task ShowLicenses()
    {
        IReadOnlyList<LicenseNotice> items = LicenseNotice.Load();
        TextBlock text = Ui.Text("", null, true);
        TextBlock scope = Ui.Text("", "subtle", true);
        ScrollViewer content = Ui.Scroll(text);
        content.Height = 290;
        ComboBox names = Fields.Choose(items.Select(x => x.Name).ToArray(), 0, Select);
        Select(0);
        Sheet sheet = new("开源许可", Ui.Stack(8, names, scope, content), "完成", 532);
        await sheet.ShowInfo(shell.Window);

        void Select(int index)
        {
            LicenseNotice entry = items[index];
            scope.Text = $"{entry.License} · {entry.Scope}";
            text.Text = entry.Text;
            content.ScrollToHome();
        }
    }
}
