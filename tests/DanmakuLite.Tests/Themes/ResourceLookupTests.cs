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
    public Task RequiredResourceRejectsAnIncompleteDictionaryBeforeRendering() => host.RunAsync(() =>
    {
        ResourceDictionary resources = new();
        InvalidOperationException missing = Assert.Throws<InvalidOperationException>(() => resources.Require<DataTemplate>("Chat"));
        Assert.Contains("Chat", missing.Message);
        Assert.Contains(nameof(DataTemplate), missing.Message);

        resources["Chat"] = new Style();
        InvalidOperationException wrong = Assert.Throws<InvalidOperationException>(() => resources.Require<DataTemplate>("Chat"));
        Assert.Contains(nameof(Style), wrong.Message);
        Assert.Contains(nameof(DataTemplate), wrong.Message);
    });

    [Fact]
    public Task AllMessageTemplatesAreResolvedWhenTheViewLoads() => host.RunAsync(() =>
    {
        ChatView view = new();
        ResourceDictionary resources = view.Resources;
        Assert.Same(resources.Require<DataTemplate>("Chat"), view.Templates.Chat);
        Assert.Same(resources.Require<DataTemplate>("Gift"), view.Templates.Gift);
        Assert.Same(resources.Require<DataTemplate>("SuperChat"), view.Templates.SuperChat);
        Assert.Same(resources.Require<DataTemplate>("Interaction"), view.Templates.Interaction);
        Assert.Same(resources.Require<DataTemplate>("ManualReadRow"), view.Templates.ManualReadRow);
        Assert.Same(resources.Require<Style>("PinnableRow"), view.Templates.PinnableRow);
        Assert.Same(resources["ChatOptions"], view.DataContext);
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
