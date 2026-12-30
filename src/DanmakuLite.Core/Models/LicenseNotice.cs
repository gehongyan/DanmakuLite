using System.IO;
using System.Reflection;

namespace DanmakuLite.Models;

internal sealed record LicenseNotice(string Name, string License, string Scope, string Text)
{
    public static IReadOnlyList<LicenseNotice> Load(Assembly? client = null)
    {
        List<LicenseNotice> items = [new("浮幕 DanmakuLite", "MIT", "本项目", Read("DanmakuLite.LICENSE"))];
        AddNotices("DanmakuLite.THIRD-PARTY-NOTICES.txt");
        AddNotices("DanmakuLite.Speech.THIRD-PARTY-NOTICES.txt");
        if (client?.GetManifestResourceNames().Contains("DanmakuLite.Client.THIRD-PARTY-NOTICES.txt") == true)
        {
            AddNotices("DanmakuLite.Client.THIRD-PARTY-NOTICES.txt", client);
        }
        if (client?.GetManifestResourceNames().Contains("DanmakuLite.Package.THIRD-PARTY-NOTICES.txt") == true)
        {
            AddNotices("DanmakuLite.Package.THIRD-PARTY-NOTICES.txt", client);
        }
        return items;

        // 界面和仓库共用同一份公示。每个三级标题依次列出组件、许可和用途。
        void AddNotices(string resource, Assembly? source = null) =>
            items.AddRange(Parse(Read(resource, source), resource));
    }

    internal static IEnumerable<LicenseNotice> Parse(string text, string resource)
    {
        // 自包含版的附加公示直接从首个标题开始，其余清单带有介绍段落。
        string[] sections = text.Split("\n### ");
        int start = text.StartsWith("### ", StringComparison.Ordinal) ? 0 : 1;
        for (int index = start; index < sections.Length; ++index)
        {
            string section = index == 0 ? sections[index][4..] : sections[index];
            int titleEnd = section.IndexOf('\n');
            if (titleEnd < 0 || section[..titleEnd].Split(" | ") is not [var name, var license, var scope])
            {
                throw new InvalidDataException($"许可公示缺少组件信息。{resource}");
            }

            yield return new LicenseNotice(name, license, scope, section[titleEnd..].Trim('\n'));
        }
    }

    private static string Read(string name, Assembly? source = null)
    {
        using Stream stream = (source ?? typeof(LicenseNotice).Assembly).GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"找不到许可公示资源。{name}");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
