using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Rooms;

internal sealed class RoomCard : UserControl
{
    internal RoomCard(ClientContext context, Action<long> choose, Action<long> favorite)
    {
        Portrait face = new(context.Images, 34);
        TextBlock name = Ui.Text("", wrap: true);
        name.Bind(TextBlock.ForegroundProperty, name.GetResourceObservable("Ink"));
        name.FontSize = 14;
        name.FontWeight = FontWeight.SemiBold;
        TextBlock description = Ui.Text("", "subtle");
        TextBlock state = Ui.Text("", "subtle");
        state.FontSize = 11;
        state.Margin = new Thickness(6, 0, 0, 0);
        StackPanel copy = Ui.Stack(2, name, description);
        copy.Margin = new Thickness(10, 0, 0, 0);

        Button open = Ui.Button("", () =>
        {
            if (DataContext is RoomItem item)
            {
                choose(item.Room.RoomId);
            }
        });
        open.HorizontalAlignment = open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Padding = new Thickness(3, 5);
        open.Content = Ui.Row("Auto,*,Auto", face, copy, state);
        Button star = Ui.Button("☆", () =>
        {
            if (DataContext is RoomItem item)
            {
                favorite(item.Room.RoomId);
            }
        });
        star.FontFamily = new FontFamily("Segoe UI Symbol");
        star.FontSize = 17;
        star.Padding = new Thickness(0);
        star.Width = 30;
        Grid row = Ui.Row("*,Auto", open, star);
        row.Margin = new Thickness(0, 1, 4, 1);
        Content = row;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not RoomItem item)
            {
                face.Set("", null);
                return;
            }

            face.Set(item.Room.Name, item.Room.Avatar);
            name.Text = item.Room.Name;
            state.Text = item.LiveLabel;
            state.Classes.Set("mint", item.Room.IsLive);
            description.Text = context.Demo ? item.Room.Title : item.Description;
            star.Content = item.Star;
            star.Classes.Set("favorite", item.Favorite);
            Ui.Hint(star, item.StarHint);
            Ui.Hint(open, $"{name.Text} · {description.Text}");
        };
    }
}
