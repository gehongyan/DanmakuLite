using DanmakuLite.ViewModels;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Views.Workspace;

// 主面板与脱离主窗口的浮窗使用同一套模板，避免依赖浮窗的资源查找路径。
internal sealed class MessagePaneHost : Grid
{
    private ChatTemplateSelector? _templates;

    public ChatTemplateSelector Templates
    {
        get => _templates ?? throw new InvalidOperationException("缺少消息模板选择器。");
        init => _templates = value;
    }

    internal MessageWorkspace CreateWorkspace(ChatViewModel model, Action refresh) =>
        new(this, model, Templates, refresh);
}
