using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class EventGroupWindowTests(WpfTestHost host)
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public Task NewGroupRequiresAnAvailableNameAndAtLeastOneMessageEvent() => host.RunAsync(() =>
    {
        EventGroupWindow editor = new("", [], ["SC", "礼物"], _ => null);
        try
        {
            Assert.True(editor.EnableSelected && editor.KeepOriginal);
            Assert.False(editor.Save.IsEnabled);
            Assert.Equal(12, editor.NameInput.MaxLength);
            editor.NameInput.Text = "  提醒  ";
            Assert.False(editor.Save.IsEnabled);
            Assert.Equal("提醒", editor.GroupName);
            Click(editor.SelectAll);
            Assert.True(editor.Save.IsEnabled);
            Assert.Equal(Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.HasReadMode), editor.Selection);
            ReadOnlySpan<string> invalidNames = ["  ", " sc ", "礼物"];
            foreach (string name in invalidNames)
            {
                editor.NameInput.Text = name;
                Assert.False(editor.Save.IsEnabled);
            }
            editor.NameInput.Text = "提醒";
            Click(editor.ClearSelection);
            Assert.Empty(editor.Selection);
            Assert.False(editor.Save.IsEnabled);
        }
        finally
        {
            editor.Close();
        }
    });

    [Fact]
    public Task FilteredActionsChangeOnlyMatchesAndEditingLeavesInputsUntouched() => host.RunAsync(() =>
    {
        LiveEventKind[] original = [LiveEventKind.Gift];
        EventGroupWindow editor = new("支持", original, ["支持", "提醒"],
            kind => kind == LiveEventKind.Share ? "已关闭" : null)
        { KeepOriginal = false };
        try
        {
            Assert.True(editor.Save.IsEnabled);
            Assert.False(editor.KeepOriginal);
            editor.EnableEvents.IsChecked = false;
            Assert.False(editor.EnableSelected);
            editor.SearchInput.Text = "进场";
            Click(editor.SelectAll);
            Assert.Equal([LiveEventKind.Gift, LiveEventKind.Enter, LiveEventKind.GuardEntry, LiveEventKind.EntryEffect],
                editor.Selection);
            editor.SearchInput.Text = "已关闭";
            Click(editor.SelectAll);
            editor.SearchInput.Text = "基础消息";
            Click(editor.ClearSelection);
            Assert.Equal(
            [
                LiveEventKind.Share,
                LiveEventKind.Enter,
                LiveEventKind.GuardEntry,
                LiveEventKind.EntryEffect
            ],
                editor.Selection);
            editor.SearchInput.Text = "不存在的事件";
            Assert.Equal(Visibility.Visible, editor.NoResults.Visibility);
            Assert.False(editor.SelectAll.IsEnabled || editor.ClearSelection.IsEnabled);
            Assert.True(editor.Save.IsEnabled);
            Click(editor.ClearSearch);
            Assert.Equal(Visibility.Collapsed, editor.NoResults.Visibility);
            Assert.True(editor.ClearSelection.IsEnabled);
        }
        finally
        {
            editor.Close();
        }
        Assert.Equal([LiveEventKind.Gift], original);
    });

    [Fact]
    public Task IndividualChoicesRefreshTheCountAndSaveButton() => host.RunAsync(() =>
    {
        EventGroupWindow editor = new("提醒", [], [], _ => null);
        try
        {
            IEnumerable<CheckBox> options = editor.Sections.Children.Cast<StackPanel>().SelectMany(group =>
                group.Children.OfType<CheckBox>());
            CheckBox gift = options.Single(box => Equals(box.Content, "礼物"));
            gift.IsChecked = true;
            gift.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(editor.Save.IsEnabled);
            Assert.Equal(LiveEventKind.Gift, Assert.Single(editor.Selection));
            Assert.StartsWith("已选 1 /", editor.SelectedCount.Text);
        }
        finally
        {
            editor.Close();
        }
    });
}
