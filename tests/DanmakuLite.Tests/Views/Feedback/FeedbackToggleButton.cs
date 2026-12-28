using System.Windows.Controls.Primitives;

namespace DanmakuLite.Tests.Views.Feedback;

internal sealed class FeedbackToggleButton : ToggleButton, IFeedbackControl
{
    public void SetPressed(bool pressed) => IsPressed = pressed;
    public void ClickControl() => OnClick();
}
