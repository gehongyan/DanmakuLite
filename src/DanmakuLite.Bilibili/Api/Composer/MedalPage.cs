namespace DanmakuLite.Bilibili.Api;

/// <summary>本批灯牌包含置前项和普通项，续页只按服务端返回的位置读取。</summary>
/// <param name="Items">本批去重后的灯牌。</param>
/// <param name="Next">下一批的读取位置，已到末尾时为空。</param>
public sealed record MedalPage(IReadOnlyList<OwnedMedal> Items, MedalCursor? Next = null);
