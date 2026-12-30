namespace DanmakuLite.Updates;

// 仅保留原操作和已验证的目标。换源后重新获取清单，不复用上一来源的下载地址。
internal sealed record UpdateRetry(UpdateChannel? SwitchTo, UpdateRelease? Download)
{
    internal string Question(UpdateSource alternative)
    {
        string operation = SwitchTo != null ? $"获取 {SwitchTo.Name} 安装包"
            : Download != null ? "下载安装包" : "检查更新";
        return $"改用「{alternative.DisplayName()}」{operation}？成功后记住选择。";
    }

    internal bool Matches(UpdateRelease? candidate, UpdateRelease? available)
    {
        // 后台复查失败时，不能用尚未同步的来源覆盖已经提示过的更新。
        UpdateRelease? expected = Download ?? (SwitchTo == null ? available : null);
        return expected == null || candidate != null && candidate.Channel == expected.Channel
            && (candidate.Version > expected.Version
                || candidate.Version == expected.Version && candidate.Installer == expected.Installer);
    }
}
