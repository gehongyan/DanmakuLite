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
        if (client != null)
        {
            AddNotices("DanmakuLite.Client.THIRD-PARTY-NOTICES.txt", client);
        }
        return items;

        // 界面和仓库共用同一份公示。每个三级标题依次列出组件、许可和用途。
        void AddNotices(string resource, Assembly? source = null)
        {
            foreach (string section in Read(resource, source).Split("\n### ").Skip(1))
            {
                int titleEnd = section.IndexOf('\n');
                if (titleEnd < 0 || section[..titleEnd].Split(" | ") is not [var name, var license, var scope])
                {
                    throw new InvalidDataException($"许可公示缺少组件信息。{resource}");
                }

                items.Add(new(name, license, scope, section[titleEnd..].Trim('\n')));
            }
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
