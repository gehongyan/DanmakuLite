using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class DraftEditMenuTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MenuUsesTheApplicationStyleAndTargetsTheEditorInBothModes(bool mini) => host.RunAsync(() =>
    {
        ChatViewModel model = new();
        ChatComposer composer = new() { DataContext = model };
        composer.SetLoggedIn(true);
        composer.SetInputOnly(mini);
        TextBox input = composer.Input;
        ContextMenu menu = composer.EditMenu;
        Assert.Same(menu, input.ContextMenu);
        Assert.Same(Application.Current.FindResource("ActionMenu"), menu.Style);
        ThemePalette.Apply(menu, mini);
        Assert.Same(menu.FindResource("Ink"), menu.Foreground);
        MenuItem[] items = menu.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(["撤销", "重做", "剪切", "复制", "粘贴", "删除", "全选"], items.Select(i => i.Header));
        Assert.All(items, item => Assert.Same(input, item.CommandTarget));
        Assert.Same(ApplicationCommands.Cut, items[2].Command);
        Assert.Same(ApplicationCommands.Copy, items[3].Command);
        Assert.Same(ApplicationCommands.Paste, items[4].Command);
        Assert.Equal("Ctrl+V", items[4].InputGestureText);
        composer.Measure(new Size(350, 56));
        composer.Arrange(new Rect(0, 0, 350, 56));
        composer.UpdateLayout();
        input.SelectedText = "歌曲😀";
        Assert.Equal("歌曲😀", model.Draft);
        Run("全选");
        Assert.Equal("歌曲😀", input.SelectedText);
        Run("删除");
        Assert.Empty(model.Draft);
        Run("撤销");
        Assert.Equal("歌曲😀", model.Draft);
        Run("重做");
        Assert.Empty(model.Draft);

        void Run(string label)
        {
            MenuItem item = Assert.Single(items, i => Equals(i.Header, label));
            RoutedCommand command = Assert.IsAssignableFrom<RoutedCommand>(item.Command);
            Assert.True(command.CanExecute(null, input), label);
            command.Execute(null, input);
        }
    });
}
