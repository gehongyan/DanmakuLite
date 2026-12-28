using System.Windows.Controls;

namespace DanmakuLite.Tests.Views.Feedback;

internal sealed class FeedbackButton : Button, IFeedbackControl
{
    public void SetPressed(bool pressed) => IsPressed = pressed;
    public void ClickControl() => OnClick();
}
