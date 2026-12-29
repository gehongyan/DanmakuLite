using System.Diagnostics;
using Avalonia.Controls.Primitives.PopupPositioning;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;

namespace DanmakuLite.Desktop.Views.Feed;

// 一组消息共用一个悬停计时器。正文由 TextLayout 自绘，按实际图标区域定位浮窗。
internal sealed class InlineImagePreview
{
    private readonly ImageCache _images;
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(EmojiImage.ShowDelay) };
    private MessageRow? _owner;
    private Window? _window;
    private EmoteRun? _image;
    private long _lastClose;

    internal InlineImagePreview(ImageCache images)
    {
        _images = images;
        _delay.Tick += (_, _) => Show();
    }

    internal void Hover(MessageRow row, EmoteRun? image)
    {
        if (image == null)
        {
            Leave(row);
            return;
        }
        if (_owner == row && _image == image)
        {
            return;
        }
        Close();
        _owner = row;
        _image = image;
        row.PropertyChanged += RowChanged;
        _window = TopLevel.GetTopLevel(row) as Window;
        if (_window != null)
        {
            _window.Deactivated += WindowDeactivated;
        }
        if (_lastClose != 0 && Stopwatch.GetElapsedTime(_lastClose).TotalMilliseconds <= EmojiImage.BetweenShowDelay)
        {
            Show();
        }
        else
        {
            _delay.Start();
        }
    }

    internal void Leave(MessageRow row)
    {
        if (_owner == row)
        {
            Close();
        }
    }

    private void WindowDeactivated(object? sender, EventArgs e) => Close();

    private void RowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.BoundsProperty || e.Property == Visual.IsVisibleProperty)
        {
            Close();
        }
    }

    private void Show()
    {
        _delay.Stop();
        if (_owner is not { IsEffectivelyVisible: true, IsPointerOver: true } row || _image is not { } image)
        {
            Close();
            return;
        }

        ToolTip.SetPlacement(row, PlacementMode.Custom);
        ToolTip.SetVerticalOffset(row, 0);
        ToolTip.SetCustomPopupPlacementCallback(row, Position);
        ToolTip.SetTip(row, EmojiImage.CreatePreview(_images, image.Title, image.Url));
        ToolTip.SetIsOpen(row, true);
    }

    private void Position(CustomPopupPlacement placement)
    {
        if (_owner is { } row && _image is { } image)
        {
            Vector origin = (Vector)placement.AnchorRectangle.Position + (Vector)row.BodyOrigin;
            placement.AnchorRectangle = image.Bounds.Translate(origin);
            placement.Anchor = PopupAnchor.TopLeft;
            placement.Gravity = PopupGravity.TopRight;
        }
    }

    private void Close()
    {
        _delay.Stop();
        if (_window != null)
        {
            _window.Deactivated -= WindowDeactivated;
            _window = null;
        }
        if (_owner is { } row)
        {
            row.PropertyChanged -= RowChanged;
            if (ToolTip.GetTip(row) != null)
            {
                // 跨行时系统可能先关闭原来的提示，仍应保留连续切换的宽限期。
                _lastClose = Stopwatch.GetTimestamp();
                ToolTip.SetIsOpen(row, false);
                ToolTip.SetTip(row, null);
                row.ClearValue(ToolTip.CustomPopupPlacementCallbackProperty);
            }
        }
        _owner = null;
        _image = null;
    }
}
