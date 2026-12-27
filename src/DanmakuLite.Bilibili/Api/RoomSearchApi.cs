using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static partial class RoomSearchApi
{
    private const string Search = "https://api.bilibili.com/x/web-interface/wbi/search/type?";
    private const string Referer = "https://search.bilibili.com/";
    private const string Devices = "https://api.bilibili.com/x/frontend/finger/spi";

    internal static async Task<RoomPage> FetchAsync(BilibiliTransport transport, LoginSession session, Wbi signer,
        string keyword, int page, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(session.Get("buvid3")))
        {
            JsonElement device = await transport.RequestAsync(session, Devices, ct, Referer).ConfigureAwait(false);
            string id = Text(Field(device, "data"), "b_3");
            if (id.Length is 0 or > 128 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            {
                throw BilibiliException.InvalidResponse();
            }

            session.Cookies.Add(new Cookie("buvid3", id, "/", ".bilibili.com") { Secure = true });
        }

        string query = signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ("search_type", "live"),
            ("keyword", keyword), ("page", page.ToString(CultureInfo.InvariantCulture)));
        JsonElement root = await transport.RequestAsync(session, Search + query, ct, Referer).ConfigureAwait(false);
        return ReadPage(Field(root, "data"), page);
    }

    private static RoomPage ReadPage(JsonElement data, int page)
    {
        if (Text(data, "v_voucher").Length > 0)
        {
            throw BilibiliException.FromCode(-352);
        }

        JsonElement result = Field(data, "result");
        if (result.ValueKind == JsonValueKind.Null ||
            result.ValueKind == JsonValueKind.Undefined && Number(data, "numResults") == 0)
        {
            return new RoomPage([], false);
        }

        if (result.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            throw BilibiliException.InvalidResponse();
        }

        List<Room> items = [];
        HashSet<long> rooms = [];
        if (result.ValueKind == JsonValueKind.Array)
        {
            ReadRows(result);
        }
        else
        {
            ReadRows(Field(result, "live_room"));
            ReadRows(Field(result, "live_user"));
        }

        // 直播间和主播各自分页，任一分组还有结果时才继续加载。
        JsonElement info = Field(data, "pageinfo");
        long pages = Math.Max(Pages(data), Math.Max(Pages(Field(info, "live_room")), Pages(Field(info, "live_user"))));
        return new RoomPage(items, items.Count > 0 && page < pages);

        void ReadRows(JsonElement rows)
        {
            if (rows.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                return;
            }

            if (rows.ValueKind != JsonValueKind.Array)
            {
                throw BilibiliException.InvalidResponse();
            }

            foreach (JsonElement row in rows.EnumerateArray())
            {
                long id = Number(row, "roomid") ?? Number(row, "room_id") ?? 0;
                long uid = Number(row, "uid") ?? 0;
                if (id <= 0 || uid <= 0 || !rooms.Add(id))
                {
                    continue;
                }

                bool live = Number(row, "live_status") is { } status ? status == 1 :
                    Field(row, "is_live").ValueKind == JsonValueKind.True || Number(row, "is_live") == 1;
                items.Add(new Room(id, uid, PlainText(Text(row, "uname")), PlainText(Text(row, "title")),
                    live, ImageUrl(Text(row, "uface")) ?? Avatar(row)));
            }
        }
    }

    private static long Pages(JsonElement entry) =>
        Math.Max(Number(entry, "numPages") ?? 0, Number(entry, "pages") ?? 0);

    private static string PlainText(string value) => WebUtility.HtmlDecode(Highlight().Replace(value, "")).Trim();

    [GeneratedRegex(@"</?em\b[^<>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Highlight();
}
