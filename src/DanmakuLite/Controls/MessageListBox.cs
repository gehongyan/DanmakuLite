using System.Windows.Automation.Peers;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Controls;

internal sealed class MessageListBox(PaneFeed messages) : ListBox
{
    internal bool FollowEnd => !messages.Paused;

    protected override AutomationPeer OnCreateAutomationPeer() => new MessageListAutomationPeer(this);
}
