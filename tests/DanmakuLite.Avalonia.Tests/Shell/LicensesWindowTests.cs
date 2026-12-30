using Avalonia.Input;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Settings;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class LicensesWindowTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task WindowShowsWholeNoticesAndResetsScrollAndSelection(bool light) => ui.RunAsync(async () =>
    {
        using ThemeHost owner = new(new Border(), light: light);
        LicensesWindow window = new();
        Task dialog = window.ShowFor(owner.Window);
        try
        {
            UiHost.Render(window, $"ava-licenses-{light}");
            var notices = LicenseNotice.Load(typeof(LicensesWindow).Assembly);
            ListBox components = Assert.Single(window.GetVisualDescendants().OfType<ListBox>());
            SelectableTextBlock text = Assert.Single(window.GetVisualDescendants().OfType<SelectableTextBlock>());
            ScrollViewer scroll = Assert.Single(text.GetVisualAncestors().OfType<ScrollViewer>());
            Assert.Equal(210, components.Bounds.Width);
            Assert.Equal(notices.Count, components.ItemCount);
            Assert.Equal(notices[0].Text, text.Text);
            Assert.Equal(0, components.SelectedIndex);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            scroll.Offset = new Vector(0, 60);
            Assert.True(text.Focus());
            window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
            window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(text.Text, text.SelectedText);

            components.SelectedIndex = notices.ToList().FindIndex(item => item.Name == "Avalonia");
            Assert.True(components.SelectedIndex > 0);
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            UiHost.Render(window, $"ava-licenses-small-{light}");
            var selected = Assert.IsType<ListBoxItem>(components.SelectedItem);
            var top = selected.TranslatePoint(default, components);
            Assert.NotNull(top);
            Assert.InRange(top.Value.Y, -1, components.Bounds.Height - selected.Bounds.Height + 1);
            Assert.Equal(0, scroll.Offset.Y);
            Assert.Equal(text.SelectionStart, text.SelectionEnd);
            Assert.Equal(notices[components.SelectedIndex].Text, text.Text);
            Assert.True(scroll.Viewport.Height > 0);
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1);
            var longest = notices.MaxBy(notice => notice.Text.Length);
            Assert.NotNull(longest);
            components.SelectedIndex = notices.ToList().IndexOf(longest);
            window.UpdateLayout();
            Assert.Equal(longest.Text, text.Text);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0);

            Button close = Assert.Single(window.GetVisualDescendants().OfType<Button>(), button => button.IsCancel);
            if (light)
            {
                close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            else
            {
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            }
            Assert.False(window.IsVisible);
            await dialog;
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }
        }
    });
}
