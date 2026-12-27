using DanmakuLite.Views.Messages;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DanmakuLite.Tests.Views;
using DanmakuLite.Themes;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Themes;

[Collection(nameof(WpfCollection))]
public sealed class ResourceLookupTests(WpfTestHost host)
{
    [Fact]
    public Task TemplateSelectorRejectsAnIncompleteDictionaryBeforeRendering() => host.RunAsync(() =>
    {
        ResourceDictionary resources = new();
        InvalidOperationException missing = Assert.Throws<InvalidOperationException>(() => new ChatTemplateSelector(resources));
        Assert.Contains("Chat", missing.Message);
        Assert.Contains(nameof(DataTemplate), missing.Message);

        resources["Chat"] = new Style();
        InvalidOperationException wrong = Assert.Throws<InvalidOperationException>(() => new ChatTemplateSelector(resources));
        Assert.Contains(nameof(Style), wrong.Message);
        Assert.Contains(nameof(DataTemplate), wrong.Message);
    });

    [Fact]
    public Task ElementLookupIncludesParentResourcesAndRejectsUnexpectedTypes() => host.RunAsync(() =>
    {
        Border child = new();
        Border parent = new() { Child = child };
        parent.Resources["ParentAccent"] = Brushes.Teal;

        Assert.Same(Brushes.Teal, child.RequireResource<Brush>("ParentAccent"));
        Assert.Throws<InvalidOperationException>(() => child.RequireResource<Style>("ParentAccent"));
        Assert.Throws<InvalidOperationException>(() => child.RequireResource<Brush>("MissingBrush"));
    });
}
