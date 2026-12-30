using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DanmakuLite.Effects;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Captions;
using DanmakuLite.Speech;
using DanmakuLite.Updates;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class SettingsViewTests(WpfTestHost host)
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public Task UpdateSourceSelectionAndRetryDoNotApplyAnInstallationChannel() => host.RunAsync(() =>
    {
        SettingsView view = new();
        view.Open(new AppSettings { UpdateSource = UpdateSource.Domestic }, null, true);
        List<UpdateSource> selected = [];
        int retry = 0;
        int dismiss = 0;
        view.SourceRequested += selected.Add;
        view.RetryRequested += () => retry++;
        view.RetryDismissed += () => dismiss++;
        view.ChannelRequested += _ => throw new InvalidOperationException("不应切换通道");
        view.UpdateRequested += () => throw new InvalidOperationException("不应自动联网");
        Click(view.ChannelAction);
        Assert.True(view.SourceDomestic.IsChecked);
        Assert.False(view.SourceGitHub.IsChecked);
        view.SourceGitHub.IsChecked = true;
        view.SourceGitHub.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(UpdateSource.GitHub, Assert.Single(selected));
        Assert.False(view.ApplyChannel.IsEnabled);
        view.ShowUpdate("检查中…", busy: true, source: UpdateSource.GitHub);
        Assert.False(view.SourceDomestic.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.SourceRetryPanel.Visibility);

        const string question = "切换到国内镜像重试？";
        view.ShowUpdate("检查更新", "故障", source: UpdateSource.GitHub, retryQuestion: question);
        Assert.True(view.SourceDomestic.IsEnabled);
        Assert.Equal(question, view.SourceRetryQuestion.Text);
        Assert.Equal(Visibility.Visible, view.SourceRetryPanel.Visibility);
        Click(view.DismissRetry);
        Assert.Equal((0, 1), (retry, dismiss));
        Click(view.RetryUpdate);
        Assert.Equal((1, 1), (retry, dismiss));
        view.ShowUpdate("检查更新", source: UpdateSource.Domestic);
        Assert.Equal(Visibility.Collapsed, view.SourceRetryPanel.Visibility);
        Assert.True(view.SourceDomestic.IsChecked);
        Assert.Single(selected);
    });

    [Fact]
    public Task MessageDisplayShowsWealthByDefaultAndPreservesMedalDetails() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        view.Measure(new Size(336, 864));
        view.Arrange(new Rect(0, 0, 336, 864));
        view.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, view.MessageDisplayOptions.Visibility);
        view.MessageDisplayToggle.IsChecked = true;
        view.UpdateLayout();
        Assert.Equal(Visibility.Visible, view.MessageDisplayOptions.Visibility);
        CheckBox[] switches = view.MessageDisplayOptions.Children.OfType<CheckBox>().ToArray();
        Assert.Equal(16, switches.Length);
        Assert.Equal([view.ShowTime], switches.Where(item => item.IsChecked != true));

        int changes = 0;
        view.Changed += () => changes++;
        void Toggle(CheckBox box)
        {
            Assert.True(box.IsEnabled);
            box.IsChecked = !box.IsChecked;
            box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            view.UpdateLayout();
        }
        Toggle(view.ShowTime);
        Toggle(view.ShowNickname);
        Toggle(view.ShowMedalLevel);
        Toggle(view.ShowMedals);
        Assert.False(view.ShowMedalLevel.IsEnabled);
        Assert.False(view.ShowGuardIcon.IsEnabled);
        Toggle(view.ShowRoomAdmin);
        Assert.False(settings.ShowRoomAdmin);
        Assert.True(settings.ShowUserTitle);
        Assert.True(settings.ShowChatBubble);
        Toggle(view.ShowUserTitle);
        Assert.False(settings.ShowUserTitle);
        Assert.True(settings.ShowChatBubble);
        Toggle(view.ShowChatBubble);
        Assert.False(settings.ShowChatBubble);
        Toggle(view.ShowWealthLevel);
        Assert.False(settings.ShowWealthLevel);
        Assert.True(settings.ShowTime);
        Assert.False(settings.ShowNickname);
        Assert.False(settings.ShowMedals);
        Assert.False(settings.ShowMedalLevel);
        Assert.True(settings.ShowGuardIcon);
        Toggle(view.ShowMedals);
        Assert.True(view.ShowMedalLevel.IsEnabled);
        Assert.False(view.ShowMedalLevel.IsChecked);
        Assert.True(view.ShowGuardIcon.IsChecked);
        Toggle(view.ShowGuardIcon);
        Toggle(view.ShowEmoticons);
        Toggle(view.ShowGiftIcon);
        Toggle(view.ShowGiftCount);
        Toggle(view.ShowGiftPrice);
        Assert.False(settings.ShowGiftPrice);
        Assert.True(settings.ShowBlindBox);
        Assert.True(settings.ShowSuperChatPrice);
        Toggle(view.ShowBlindBox);
        Toggle(view.ShowSuperChatLabel);
        Toggle(view.ShowSuperChatPrice);
        Assert.Equal(17, changes);
        Assert.False(settings.ShowGuardIcon);
        Assert.False(settings.ShowEmoticons);
        Assert.False(settings.ShowGiftIcon);
        Assert.False(settings.ShowGiftCount);
        Assert.False(settings.ShowGiftPrice);
        Assert.False(settings.ShowBlindBox);
        Assert.False(settings.ShowSuperChatLabel);
        Assert.False(settings.ShowSuperChatPrice);
        view.Open(new AppSettings(), null, true);
        Assert.Equal([view.ShowTime], switches.Where(item => item.IsChecked != true));
        view.Open(settings, null, true);
        Assert.Equal([view.ShowTime, view.ShowMedals], switches.Where(item => item.IsChecked == true));
    });

    [Fact]
    public Task RepositoryButtonRequestsTheProjectHomeWhileCheckingForUpdates() => host.RunAsync(() =>
    {
        const string repository = "https://github.com/gehongyan/DanmakuLite";
        SettingsView view = new();
        view.Open(new AppSettings(), null, true);
        List<string> requests = [];
        view.RepositoryRequested += requests.Add;
        view.ShowUpdate("检查中…", busy: true);
        Assert.Empty(requests);
        Assert.True(view.RepositoryButton.IsEnabled);
        Assert.Equal(repository, view.RepositoryButton.ToolTip);
        Click(view.RepositoryButton);
        Assert.Equal(repository, Assert.Single(requests));
        Assert.False(view.UpdateAction.IsEnabled);
    });

    [Fact]
    public Task SwitchingRequiresASeparateActionAndResetsWhenReopened() => host.RunAsync(() =>
    {
        SettingsView view = new();
        view.Open(new AppSettings(), null, true);
        List<UpdateChannel> requests = [];
        view.ChannelRequested += requests.Add;
        Assert.Equal(Visibility.Collapsed, view.ChannelPanel.Visibility);
        Click(view.ChannelAction);
        Assert.Equal(Visibility.Visible, view.ChannelPanel.Visibility);
        Assert.True(view.ChannelWpf.IsChecked);
        Assert.True(view.ChannelFramework.IsChecked);
        Assert.False(view.ApplyChannel.IsEnabled);
        foreach (RadioButton option in new[] { view.ChannelAvalonia, view.ChannelStandalone })
        {
            option.IsChecked = true;
            option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        Assert.Empty(requests);
        Assert.Equal(UpdateChannel.AvaloniaStandalone.Requirement, view.ChannelHint.Text);
        view.ShowUpdate("正在下载", busy: true);
        Assert.False(view.ChannelAction.IsEnabled);
        Assert.False(view.ApplyChannel.IsEnabled);
        view.ShowUpdate("检查更新");
        Assert.True(view.ApplyChannel.IsEnabled);
        Click(view.ApplyChannel);
        Assert.Same(UpdateChannel.AvaloniaStandalone, Assert.Single(requests));
        Click(view.ChannelAction);
        Click(view.ChannelAction);
        Assert.False(view.ApplyChannel.IsEnabled);
        Assert.True(view.ChannelWpf.IsChecked);
        Assert.True(view.ChannelFramework.IsChecked);
    });

    [Fact]
    public Task VersionAndUpdateActionsUseTheAssemblyAndPersistThePreference() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        Assert.True(view.AutoUpdate.IsChecked);
        Assert.StartsWith("浮幕 v" + DanmakuLite.Updates.AppVersion.Current, view.VersionLabel.Text);
        view.AutoUpdate.IsChecked = false;
        view.AutoUpdate.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(settings.CheckForUpdates);
        int checks = 0, licenses = 0;
        view.UpdateRequested += () => checks++;
        view.LicensesRequested += () => licenses++;
        Click(view.UpdateAction);
        Click(view.Licenses);
        Assert.Equal((1, 1), (checks, licenses));
        view.ShowUpdate("下载中…", "正在校验", true);
        Assert.False(view.UpdateAction.IsEnabled);
        Assert.Equal(Visibility.Visible, view.UpdateStatus.Visibility);
        view.ShowUpdate("检查更新");
        Assert.True(view.UpdateAction.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.UpdateStatus.Visibility);
        view.Open(settings, null, true);
        Assert.False(view.AutoUpdate.IsChecked);
    });

    [Fact]
    public Task MultilingualStartsWithAutomaticAndKeepsAnExplicitSelection() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        List<SpeechLanguage> selected = new();
        view.LanguageChanged += selected.Add;
        view.Open(settings, null, true);
        Assert.True(view.SimpleChinese.IsChecked);
        Assert.True(view.ShowMedals.IsChecked);
        view.Multilingual.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(SpeechLanguage.Auto, settings.SpeechLanguage);
        Assert.Equal(Visibility.Visible, view.LanguagePanel.Visibility);
        RadioButton japanese = view.Languages.Children.OfType<RadioButton>().Single(r =>
            Equals(r.Tag, SpeechLanguage.Japanese));
        japanese.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.Multilingual.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(SpeechLanguage.Japanese, settings.SpeechLanguage);
        view.Open(settings, null, true);
        Assert.True(japanese.IsChecked);
        view.SimpleChinese.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Collapsed, view.LanguagePanel.Visibility);
        Assert.Equal([SpeechLanguage.Auto, SpeechLanguage.Japanese, SpeechLanguage.LightweightChinese], selected);
    });

    [Fact]
    public Task ManuallyConfiguredFfmpegCanReturnToAutomaticDetection() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { FfmpegPath = @"C:\旧版\ffmpeg.exe" };
        SettingsView view = new();
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings, null, true);
        Click(view.AutoFfmpeg);
        Assert.Null(settings.FfmpegPath);
        Assert.Equal(1, changes);
    });

    [Fact]
    public Task FfmpegInstallLocksThePathAndProvidesACancelButtonWithoutStartingSpeech() => host.RunAsync(() =>
    {
        SettingsView view = new();
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask);
        int requests = 0;
        view.FfmpegRequested += () => requests++;
        view.Open(new AppSettings(), null, true);
        view.ShowFfmpegProgress("正在下载并校验 FFmpeg…");
        view.ShowSpeech(speech, true);
        view.Measure(new Size(336, 864));
        view.Arrange(new Rect(0, 0, 336, 864));
        view.UpdateLayout();
        Assert.Equal(0, requests);
        Assert.False(view.SpeechAction.IsEnabled);
        Assert.False(view.ChooseFfmpeg.IsEnabled);
        Assert.False(view.AutoFfmpeg.IsEnabled);
        Assert.Equal("取消", view.InstallFfmpeg.Content);
        Assert.Equal(Visibility.Visible, view.InstallFfmpeg.Visibility);
        Assert.True(view.InstallFfmpeg.ActualWidth > 20);
        Click(view.InstallFfmpeg);
        Assert.Equal(1, requests);
        view.ShowFfmpegProgress(null);
        view.ShowSpeech(speech, true);
        Assert.True(view.AutoFfmpeg.IsEnabled);
        Assert.True(view.ChooseFfmpeg.IsEnabled);
        Assert.True(view.SpeechAction.IsEnabled);
        Assert.False(speech.Listening);
    });

    [Fact]
    public Task SpeechRequiresAnExplicitStartInAnActiveRoom() => host.RunAsync(() =>
    {
        SettingsView view = new();
        view.Open(new AppSettings(), null, true);
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask);
        view.ShowSpeech(speech, false);
        Assert.Equal("已安装", view.SpeechAction.Content);
        Assert.False(view.SpeechAction.IsEnabled);
        view.ShowSpeech(speech, true);
        Assert.Equal("开启字幕", view.SpeechAction.Content);
        Assert.True(view.SpeechAction.IsEnabled);
        Assert.False(speech.Listening);
    });

    [Fact]
    public Task OpacitySlidersAreIndependentAndPreviewRemainsReadable() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { Opacity = 45, ForegroundOpacity = 60 };
        SettingsView view = new();
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings, null, true);
        Assert.Equal(0, changes);
        Assert.Equal(0.60, view.ForegroundPreview.Opacity);
        view.ForegroundSlider.Value = 20;
        Assert.Equal(20, settings.ForegroundOpacity);
        Assert.Equal(45, settings.Opacity);
        Assert.Equal(0.20, view.ForegroundPreview.Opacity);
        Assert.Equal(1, view.Opacity);
        view.OpacitySlider.Value = 89;
        Assert.Equal(89, settings.Opacity);
        Assert.Equal(20, settings.ForegroundOpacity);
        Assert.Equal(2, changes);
        Assert.Equal(14, settings.FontSize);
    });

    [Fact]
    public Task AppearanceSwitchesIndependentlyOfContrastAndOpacity() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { Opacity = 0, ForegroundOpacity = 5, HighContrast = true };
        SettingsView view = new();
        view.Open(settings, null, true);
        Assert.True(view.DarkMode.IsChecked);
        view.LightMode.IsChecked = true;
        view.LightMode.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(WindowTheme.Light, settings.Theme);
        view.SystemMode.IsChecked = true;
        view.SystemMode.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.Open(settings, null, true);
        view.SetLightTheme(false);
        Assert.Equal(WindowTheme.FollowSystem, settings.Theme);
        Assert.True(view.SystemMode.IsChecked);
        Assert.False(view.BackgroundMode.IsChecked);
        view.BackgroundMode.IsChecked = true;
        view.BackgroundMode.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.Open(settings, null, true);
        view.SetLightTheme(true);
        Assert.Equal(WindowTheme.FollowBackground, settings.Theme);
        Assert.True(view.BackgroundMode.IsChecked);
        Assert.False(view.SystemMode.IsChecked);
        Assert.True(settings.HighContrast);
        Assert.Equal(0, settings.Opacity);
        Assert.Equal(5, settings.ForegroundOpacity);
    });

    [Fact]
    public Task AllFourThemeLabelsFitTheSettingsWindow() => host.RunAsync(() =>
    {
        SettingsView view = new()
        { FontSize = 13 };
        view.Open(new AppSettings(), null, true);
        view.Measure(new Size(334, 517));
        view.Arrange(new Rect(0, 0, 334, 517));
        view.UpdateLayout();
        foreach (RadioButton? option in new[] { view.DarkMode, view.LightMode, view.SystemMode, view.BackgroundMode })
        {
            TextBlock label = new()
            { Text = (string)option.Content, FontFamily = option.FontFamily, FontSize = option.FontSize };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(label.DesiredSize.Width <= option.ActualWidth);
            Assert.True(option.TranslatePoint(new Point(option.ActualWidth, 0), view).X <= view.ActualWidth);
        }
    });

    [Fact]
    public Task HighContrastUpdatesThePreviewAndRestoresTheSelectedOpacityWhenDisabled() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { Opacity = 0, ForegroundOpacity = 47 };
        SettingsView view = new();
        view.Open(settings, null, true);
        view.HighContrast.IsChecked = true;
        view.HighContrast.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(settings.HighContrast);
        Assert.Equal(47, settings.ForegroundOpacity);
        Assert.Equal(0, settings.Opacity);
        Assert.Equal(1, view.ForegroundPreview.Opacity);
        Assert.Equal(0.47, Assert.IsType<TextContrastEffect>(view.ForegroundPreview.Effect).ForegroundOpacity);

        view.ForegroundSlider.Value = 15;
        Assert.Equal(0.15, Assert.IsType<TextContrastEffect>(view.ForegroundPreview.Effect).ForegroundOpacity);
        view.HighContrast.IsChecked = false;
        view.HighContrast.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(settings.HighContrast);
        Assert.Null(view.ForegroundPreview.Effect);
        Assert.Equal(0.15, view.ForegroundPreview.Opacity);
        Assert.Equal(15, settings.ForegroundOpacity);
        Assert.Equal(0, settings.Opacity);
    });

    [Fact]
    public Task BackgroundCanBeClearedAndRestoredWithoutChangingMinimumForeground() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        view.Open(settings, null, true);
        view.ForegroundSlider.Value = 0;
        view.OpacitySlider.Value = 0;
        Assert.Equal(0, settings.Opacity);
        Assert.Equal(5, settings.ForegroundOpacity);
        Assert.Equal(0.05, view.ForegroundPreview.Opacity);

        view.Open(settings, null, true);
        Assert.Equal(0, view.OpacitySlider.Value);
        view.OpacitySlider.Value = 100;
        Assert.Equal(100, settings.Opacity);
        Assert.Equal(5, settings.ForegroundOpacity);
    });

    [Fact]
    public Task RecordingAcceptsCombinationAndClearReleasesIt() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        List<string> requests = [];
        view.RegisterKey += value =>
        {
            requests.Add(value);
            return true;
        };
        view.Open(settings, null, true);
        Assert.Equal(Visibility.Collapsed, view.ClearKey.Visibility);
        Click(view.KeyChoice);
        view.RecordKey(Key.LeftCtrl, ModifierKeys.Control);
        Assert.True(view.Recording);
        Assert.Empty(requests);
        view.RecordKey(Key.F8, ModifierKeys.Control | ModifierKeys.Shift);
        Assert.False(view.Recording);
        Assert.Equal("Ctrl+Shift+F8", settings.HotKey);
        Assert.Equal(settings.HotKey, view.KeyChoice.Content);
        Assert.Equal(Visibility.Visible, view.ClearKey.Visibility);
        Click(view.ClearKey);
        Assert.Empty(settings.HotKey);
        Assert.Equal(["Ctrl+Shift+F8", ""], requests);
    });

    [Fact]
    public Task InvalidKeyAndConflictLeaveTheOldBindingUntilCancelled() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { HotKey = "Ctrl+F9" };
        SettingsView view = new();
        int attempts = 0;
        view.RegisterKey += _ =>
        {
            attempts++;
            return false;
        };
        view.Open(settings, null, true);
        Click(view.KeyChoice);
        view.RecordKey(Key.X, ModifierKeys.None);
        Assert.Equal(0, attempts);
        view.RecordKey(Key.F8, ModifierKeys.Alt);
        Assert.Equal(1, attempts);
        Assert.True(view.Recording);
        Assert.Equal(Visibility.Visible, view.KeyHint.Visibility);
        view.RecordKey(Key.Escape, ModifierKeys.None);
        Assert.False(view.Recording);
        Assert.Equal("Ctrl+F9", settings.HotKey);
        Assert.Equal("Ctrl+F9", view.KeyChoice.Content);
        Assert.Equal(Visibility.Collapsed, view.KeyHint.Visibility);
    });

    [Fact]
    public Task DeleteWhileRecordingClearsAConflictingSavedKey() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { HotKey = "Alt+F9" };
        SettingsView view = new();
        view.RegisterKey += value => value == "";
        view.Open(settings, null, false);
        Assert.Equal(Visibility.Visible, view.KeyHint.Visibility);
        Click(view.KeyChoice);
        view.RecordKey(Key.Delete, ModifierKeys.None);
        Assert.Empty(settings.HotKey);
        Assert.False(view.Recording);
        Assert.Equal(Visibility.Collapsed, view.KeyHint.Visibility);
    });
}
