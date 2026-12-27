using DanmakuLite.Models;
using DanmakuLite.Themes;

namespace DanmakuLite.Views;

public partial class LicensesWindow : Window
{
    public LicensesWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Components.ItemsSource = LicenseNotice.Load();
        Components.SelectedIndex = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemePalette.ApplyFromOwner(this);
    }

    private void ComponentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Components.SelectedItem is not LicenseNotice notice) return;
        NoticeText.Text = notice.Text;
        NoticeText.ScrollToHome();
    }
}
