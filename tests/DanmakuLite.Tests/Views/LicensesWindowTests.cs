using DanmakuLite.Models;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class LicensesWindowTests(WpfTestHost host)
{
    [Fact]
    public void EmbeddedNoticesIdentifyTheProgramLibrariesAndSeparateModelTerms()
    {
        IReadOnlyList<LicenseNotice> notices = LicenseNotice.Load();
        Dictionary<string, LicenseNotice> byName = notices.ToDictionary(item => item.Name);
        Assert.Equal("MIT", notices[0].License);
        Assert.Equal("MIT", byName["ZstdSharp.Port"].License);
        Assert.Equal("增量更新", byName["ZstdSharp.Port"].Scope);
        Assert.Contains("DanmakuLite Developers and Contributors", notices[0].Text);
        Assert.Contains("Copyright © .NET Foundation", byName["CommunityToolkit.Mvvm"].Text);
        Assert.Contains("Raffael Herrmann", byName["QRCoder"].Text);
        Assert.Contains("END OF TERMS AND CONDITIONS", byName["protobuf-net / Core"].Text);
        Assert.Contains("Xiaomi Corporation", byName["sherpa-onnx 与 Zipformer"].Text);
        Assert.Contains("Copyright (c) Microsoft Corporation", byName["ONNX Runtime"].Text);
        Assert.Contains("THIRD PARTY SOFTWARE NOTICES", byName["ONNX Runtime 依赖"].Text);
        Assert.Equal("可选下载", byName["SenseVoiceSmall"].Scope);
        Assert.Contains("FunASR Model Open Source License Agreement", byName["SenseVoiceSmall"].Text);
        Assert.Contains("SPECIAL EXCEPTION FOR LZMA", byName["NSIS"].Text);
        Assert.Equal("外部程序", byName["FFmpeg"].Scope);
        Assert.Equal("协议参考", byName["@laplace.live/ws"].Scope);
        Assert.Contains("MinVer", byName["构建与测试"].Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("安装包附加公示\n\n")]
    public void PackageNoticesCanStartWithAHeading(string introduction)
    {
        string text = introduction + "### .NET 10 | MIT | 自包含运行时\n运行时许可\n\n### 组件 | MIT | 测试\n附加许可\n";
        LicenseNotice[] items = [.. LicenseNotice.Parse(text, "test")];
        Assert.Equal(2, items.Length);
        Assert.Equal(new LicenseNotice(".NET 10", "MIT", "自包含运行时", "运行时许可"), items[0]);
        Assert.Equal("组件", items[1].Name);
    }

    [Fact]
    public Task SelectingComponentsSwitchesTheReadOnlyTextWithoutOpeningABrowser() => host.RunAsync(() =>
    {
        LicensesWindow window = new();
        try
        {
            Assert.True(window.NoticeText.IsReadOnly);
            Assert.StartsWith("MIT License", window.NoticeText.Text);
            foreach (LicenseNotice item in window.Components.Items.Cast<LicenseNotice>())
            {
                window.Components.SelectedItem = item;
                Assert.False(string.IsNullOrWhiteSpace(item.Text));
                Assert.Equal(item.Text, window.NoticeText.Text.ReplaceLineEndings("\n"));
            }
        }
        finally
        {
            window.Close();
        }
    });
}
