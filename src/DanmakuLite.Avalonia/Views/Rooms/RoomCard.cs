using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Rooms;

internal sealed class RoomCard : UserControl
{
    internal RoomCard(ClientContext context, Action<long> choose, Action<long> favorite)
    {
        Portrait face = new(context.Images, 35);
        TextBlock name = Ui.Text("");
        name.FontWeight = FontWeight.SemiBold;
        TextBlock description = Ui.Text("", "subtle");
        TextBlock state = Ui.Text("", "subtle");
        state.Margin = new Thickness(8, 0, 0, 0);
        StackPanel copy = Ui.Stack(2, Ui.Row("*,Auto", name, state), description);
        copy.Margin = new Thickness(10, 0, 0, 0);

        Button open = Ui.Button("", () =>
        {
            if (DataContext is RoomItem item)
            {
                choose(item.Room.RoomId);
            }
        });
        open.HorizontalAlignment = open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Padding = new Thickness(5, 7);
        open.Content = Ui.Row("Auto,*", face, copy);
        Button star = Ui.Icon("\uE734", "置顶到同组前面", () =>
        {
            if (DataContext is RoomItem item)
            {
                favorite(item.Room.RoomId);
            }
        });
        Content = Ui.Row("*,Auto", open, star);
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
            state.Classes.Set("mint", item.IsCurrent || item.Room.IsLive);
            description.Text = context.Demo ? item.Room.Title : item.Description;
            star.Content = Ui.Glyph(item.Favorite ? "\uE735" : "\uE734");
            star.Classes.Set("link", item.Favorite);
            Ui.Hint(star, item.StarHint);
            Ui.Hint(open, $"{name.Text} · {description.Text}");
        };
    }
}
