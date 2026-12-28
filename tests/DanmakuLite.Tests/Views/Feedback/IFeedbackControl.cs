namespace DanmakuLite.Tests.Views.Feedback;

// 仅在测试控件上公开 WPF 的受保护操作，模板和实际点击处理沿用原控件。
internal interface IFeedbackControl
{
    void SetPressed(bool pressed);
    void ClickControl();
}
