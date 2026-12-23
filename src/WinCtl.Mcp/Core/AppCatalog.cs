namespace WinCtl.Mcp.Core;

public sealed record AppInfo(string Name, string Id)
{
    /// <summary>The program file behind a desktop app, such as "cmd"; empty for store apps.</summary>
    public string Executable => Id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        ? Id[(Id.LastIndexOf('\\') + 1)..^4]
        : "";
}

/// <summary>Finds an installed app from the name that a person or an AI would use for it.</summary>
public sealed class AppCatalog(IReadOnlyList<AppInfo> apps)
{
    // Windows lists each app under one language only, so an English PC has no "计算器".
    private static readonly string[][] SameApp =
    [
        ["Calculator", "计算器", "計算機", "小算盤"],
        ["Notepad", "记事本", "記事本"],
        ["Paint", "画图", "小畫家"],
        ["Settings", "设置", "設定"],
        ["File Explorer", "文件资源管理器", "资源管理器", "檔案總管"],
        ["Task Manager", "任务管理器", "工作管理員"],
        ["Control Panel", "控制面板"],
        ["Command Prompt", "命令提示符", "命令提示字元"],
        ["Terminal", "终端", "終端機"],
        ["Snipping Tool", "截图工具", "剪取工具"],
        ["Photos", "照片", "相片"],
        ["Camera", "相机", "相機"],
        ["Clock", "时钟", "時鐘"],
        ["Weather", "天气", "天氣"],
        ["Sticky Notes", "便笺", "自黏便箋"],
        ["Media Player", "媒体播放器", "媒體播放器"],
        ["Sound Recorder", "录音机", "錄音機"],
        ["Microsoft Store", "微软商店", "应用商店"],
        ["Registry Editor", "注册表编辑器", "登錄編輯程式"],
        ["WeChat", "Weixin", "微信"],
        ["Douyin", "抖音"],
    ];

    /// <summary>Apps whose display name is exactly this, in any language we know.</summary>
    public IReadOnlyList<AppInfo> FindExact(string name) =>
        FirstHit(name, n => [.. apps.Where(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))]);

    /// <summary>Apps by program file ("cmd"), then by part of the display name.</summary>
    public IReadOnlyList<AppInfo> Find(string name) => FirstHit(name, n =>
    {
        var byFile = apps.Where(a => a.Executable.Length > 0 && a.Executable.Equals(WithoutExe(n), StringComparison.OrdinalIgnoreCase)).ToList();
        return byFile.Count > 0 ? byFile : NameMatcher.Find(apps, n, a => a.Name);
    });

    /// <summary>Weak matches, only ever shown to the client and never opened.</summary>
    public IReadOnlyList<string> Suggest(string name)
    {
        var words = NameMatcher.Words(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2 || w[0] >= 0x2E80).ToList();
        return [.. apps.Select(a => a.Name).Distinct()
            .Select(n => (Name: n, Score: words.Count(w => NameMatcher.Words(n).Contains(w, StringComparison.Ordinal))))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(8).Select(x => x.Name)];
    }

    private static IReadOnlyList<AppInfo> FirstHit(string name, Func<string, IReadOnlyList<AppInfo>> find)
    {
        var others = SameApp.FirstOrDefault(g => g.Contains(name, StringComparer.OrdinalIgnoreCase)) ?? [];
        return others.Prepend(name).Select(find).FirstOrDefault(hits => hits.Count > 0) ?? [];
    }

    private static string WithoutExe(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
