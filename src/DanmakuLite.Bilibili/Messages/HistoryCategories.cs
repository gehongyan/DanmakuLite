using System.Numerics;

namespace DanmakuLite.Bilibili.Messages;

/// <summary>消息所属的分类位和已配置的组合列表。一个事件可以同时属于多个分类。</summary>
public sealed class HistoryCategories
{
    private readonly Dictionary<LiveEventKind, uint> _routes;
    private readonly uint _fallback;
    private readonly uint[] _combined;

    /// <summary>按事件映射配置回看范围。每个单独分类占一位，组合列表使用各位的并集。</summary>
    public HistoryCategories(IReadOnlyDictionary<LiveEventKind, uint> routes, uint fallback, IEnumerable<uint> combined)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(combined);
        _routes = new(routes);
        _fallback = fallback;
        _combined = combined.Where(key => key != 0).Distinct().Order().ToArray();
    }

    internal bool Matches(HistoryCategories? other) =>
        ReferenceEquals(this, other)
        || other != null && _fallback == other._fallback && _combined.AsSpan().SequenceEqual(other._combined)
        && _routes.Count == other._routes.Count
        && _routes.All(pair => other._routes.TryGetValue(pair.Key, out uint value) && value == pair.Value);

    internal uint Route(LiveMessage message) =>
        message.Category is { } kind ? _routes.GetValueOrDefault(kind, _fallback) : _fallback;

    internal bool IsSingle(uint key) => BitOperations.IsPow2(key) && !_combined.Contains(key);

    internal bool HasTemporaryPanels(ReadOnlySpan<uint> active)
    {
        foreach (uint key in active)
        {
            if (BitOperations.PopCount(key) > 1 && !_combined.Contains(key))
            {
                return true;
            }
        }
        return false;
    }

    internal Dictionary<uint, int> Limits(int capacity, int minimum, ReadOnlySpan<uint> active)
    {
        Dictionary<uint, int> limits = [];
        if (minimum > 0)
        {
            uint mask = _routes.Values.Aggregate(_fallback, (union, route) => union | route);
            for (uint bits = mask; bits != 0; bits &= bits - 1)
            {
                limits[1u << BitOperations.TrailingZeroCount(bits)] = Math.Min(minimum, capacity);
            }
        }

        foreach (uint key in _combined)
        {
            limits[key] = capacity;
        }
        foreach (uint key in active)
        {
            if (BitOperations.PopCount(key) > 1)
            {
                limits[key] = capacity;
            }
        }
        return limits;
    }
}
