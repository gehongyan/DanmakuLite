using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Platform;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class LicensesWindow : Window
{
    private const string Heading = "开源许可与第三方声明";
    private readonly IReadOnlyList<LicenseNotice> _notices = LicenseNotice.Load(typeof(LicensesWindow).Assembly);
    private readonly ListBox _components = new() { IsTextSearchEnabled = true };
    private readonly TextBlock _name = Ui.Text("", "title", true);
    private readonly TextBlock _scope = Ui.Text("", "mint", true);
    private readonly SelectableTextBlock _text = new()
    {
        FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
        TextWrapping = TextWrapping.Wrap,
        SelectionBrush = Brush.Parse("#665DBDB9"),
        Padding = new Thickness(0, 0, 6, 0)
    };
    private readonly ScrollViewer _scroll;

    static LicensesWindow()
    {
        WindowStartupLocationProperty.OverrideDefaultValue<LicensesWindow>(WindowStartupLocation.CenterOwner);
        ShowInTaskbarProperty.OverrideDefaultValue<LicensesWindow>(false);
        WidthProperty.OverrideDefaultValue<LicensesWindow>(810);
        HeightProperty.OverrideDefaultValue<LicensesWindow>(560);
        MinWidthProperty.OverrideDefaultValue<LicensesWindow>(540);
        MinHeightProperty.OverrideDefaultValue<LicensesWindow>(320);
    }

    internal LicensesWindow()
    {
        Title = $"浮幕 · {Heading}";
        Palette.SetTextRendering(this);
        this.Bind(BackgroundProperty, this.GetResourceObservable("Panel"));
        using Stream icon = AssetLoader.Open(new Uri("avares://DanmakuLite.Avalonia/Assets/Floating.ico"));
        Icon = new WindowIcon(icon);

        TextBlock title = Ui.Text(Heading, "title");
        title.FontSize = 17;
        StackPanel header = Ui.Inline(8, Ui.Logo(25), title);
        header.Margin = new Thickness(0, 0, 0, 14);

        AutomationProperties.SetName(_components, "组件列表");
        _components.ItemsSource = _notices.Select(Component).ToArray();
        _name.FontSize = 16;
        _scope.Margin = new Thickness(0, 3, 0, 12);
        AutomationProperties.SetName(_text, "许可条款与声明");
        _scroll = Ui.Scroll(_text);
        Border details = new()
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(14, 12, 8, 12),
            Child = Ui.Rows("Auto,Auto,*", _name, _scope, _scroll)
        };
        details.Bind(Border.BorderBrushProperty, details.GetResourceObservable("Line"));
        Grid body = Ui.Row("210,*", _components, details);
        body.ColumnSpacing = 12;

        Button close = Ui.Button("关闭", Close, "primary");
        close.Width = 72;
        close.Height = 32;
        close.IsCancel = true;
        TextBlock hint = Ui.Text("各组件与模型适用各自的许可条款。选中文字后按 Ctrl+C 可复制。", "subtle", true);
        Grid footer = Ui.Row("*,Auto", hint, close);
        footer.ColumnSpacing = 12;
        footer.Margin = new Thickness(0, 12, 0, 0);

        Grid layout = Ui.Rows("Auto,*,Auto", header, body, footer);
        layout.Margin = new Thickness(16);
        Content = layout;
        _components.SelectionChanged += (_, _) => ShowSelection();
        _components.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Height < e.PreviousSize.Height)
            {
                _components.ScrollIntoView(_components.SelectedIndex);
            }
        };
        _components.SelectedIndex = 0;
    }

    internal Task ShowFor(Window owner)
    {
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        if (screen != null)
        {
            Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling);
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling);
        }
        return ShowDialog(owner);
    }

    private static ListBoxItem Component(LicenseNotice notice)
    {
        TextBlock name = Ui.Text(notice.Name, wrap: true);
        name.FontWeight = FontWeight.SemiBold;
        TextBlock license = Ui.Text(notice.License);
        license.FontSize = 12;
        license.Opacity = 0.87;
        ListBoxItem item = new()
        {
            Classes = { "license-component" },
            Content = new Border
            {
                Classes = { "license-card" },
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 4, 2),
                Padding = new Thickness(10, 6),
                Child = Ui.Stack(2, name, license)
            }
        };
        AutomationProperties.SetName(item, notice.Name);
        TextSearch.SetText(item, notice.Name);
        return item;
    }

    private void ShowSelection()
    {
        int index = _components.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        LicenseNotice notice = _notices[index];
        _name.Text = notice.Name;
        _scope.Text = $"{notice.Scope} · {notice.License}";
        _text.SelectionStart = _text.SelectionEnd = 0;
        _text.Text = notice.Text;
        _scroll.Offset = default;
    }
}
