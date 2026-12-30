using DanmakuLite.Models;
using DanmakuLite.Themes;

namespace DanmakuLite.Views;

/// <summary>展示应用依赖和开源许可。</summary>
public partial class LicensesWindow
{
    /// <summary>加载随应用分发的许可清单。</summary>
    public LicensesWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Components.ItemsSource = LicenseNotice.Load(typeof(LicensesWindow).Assembly);
        Components.SelectedIndex = 0;
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemePalette.ApplyFromOwner(this);
    }

    private void ComponentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Components.SelectedItem is not LicenseNotice notice)
        {
            return;
        }

        NoticeText.Text = notice.Text;
        NoticeText.ScrollToHome();
    }
}
