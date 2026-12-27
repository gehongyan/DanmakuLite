using System.Collections.ObjectModel;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab;

// 两种界面只负责承载虚拟列表、布局及滚动。各阶段使用同一序列、容量、节奏和校验。
public abstract class FeedWindow<T> where T : class
{
    private int _sequence;
    protected ObservableCollection<T> Items { get; } = [];
    internal int Count => Items.Count;
    protected abstract T ConvertItem(TimelineEntry entry);
    public abstract void Follow();
    public abstract void Scroll(double delta);
    public abstract void Resize(int width, int height);
    public abstract Task LayoutAsync();
    public abstract ViewState Inspect();
    public abstract void Capture(string path);
    public abstract double Scale { get; }
    public abstract string Backend { get; }

    protected void Seed()
    {
        for (int i = 0; i < Scenario.Capacity; i++)
        {
            Items.Add(ConvertItem(Scenario.Create(++_sequence)));
        }
    }

    internal void ReserveSpace(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(count, Scenario.Capacity);
        while (Items.Count > Scenario.Capacity - count)
        {
            Items.RemoveAt(0);
        }
        Follow();
    }

    public void Receive(int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (Items.Count == Scenario.Capacity)
            {
                Items.RemoveAt(0);
            }
            Items.Add(ConvertItem(Scenario.Create(++_sequence)));
        }
        Follow();
    }
}
