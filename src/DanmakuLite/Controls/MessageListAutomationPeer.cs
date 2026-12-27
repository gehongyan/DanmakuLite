using System.Windows.Automation.Peers;

namespace DanmakuLite.Controls;

internal sealed class MessageListAutomationPeer(MessageListBox owner) : ListBoxAutomationPeer(owner)
{
    protected override ItemAutomationPeer CreateItemAutomationPeer(object item) =>
        new MessageRowAutomationPeer(item, this);
}
