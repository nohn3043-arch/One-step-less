using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace OneStepLess.Services;

public sealed record ShortcutInfo(string LnkPath, string Target, string Args, string WorkDir);

public static class ShortcutResolver
{
    private static Dictionary<string, List<ShortcutInfo>>? _cache;
    private static readonly object Gate = new();

    /// <summary>
    /// 快捷方式索引：键是快捷方式解析出的目标可执行文件（归一化全路径），值是指向该目标的全部快捷方式。
    /// 不再按快捷方式文件名/应用名匹配，避免同名快捷方式把配置好的启动路径或参数劫持到别的目标。
    /// </summary>
    public static Dictionary<string, List<ShortcutInfo>> GetCache()
    {
        lock (Gate)
        {
            if (_cache != null) return _cache;
            var map = new Dictionary<string, List<ShortcutInfo>>(StringComparer.OrdinalIgnoreCase);

            foreach (var dir in EnumerateShortcutRoots())
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var file in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    {
                        var info = Resolve(file);
                        if (info == null) continue;
                        var key = NormalizePath(info.Target);
                        if (key.Length == 0) continue;
                        if (!map.TryGetValue(key, out var list))
                        {
                            list = new List<ShortcutInfo>();
                            map[key] = list;
                        }
                        list.Add(info);
                    }
                }
                catch
                {
                    // 某个开始菜单目录不可读时继续
                }
            }

            return _cache = map;
        }
    }

    /// <summary>
    /// 按目标路径查找快捷方式。多个快捷方式指向同一目标时，优先与应用同名的那个，否则取第一个。
    /// 只比较目标，不比较快捷方式名称（Tabbit 的「Tabbit浏览器.lnk」这类不同名快捷方式也能命中）。
    /// </summary>
    public static ShortcutInfo? FindByTarget(string? targetPath, string? appName)
    {
        var key = NormalizePath(targetPath);
        if (key.Length == 0) return null;
        var cache = GetCache();
        if (!cache.TryGetValue(key, out var list) || list.Count == 0) return null;

        var wantedName = NormalizeName(appName);
        if (wantedName.Length > 0)
        {
            foreach (var item in list)
            {
                if (NormalizeName(Path.GetFileNameWithoutExtension(item.LnkPath)) == wantedName)
                    return item;
            }
        }
        return list[0];
    }

    public static ShortcutInfo? Resolve(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            object? shellObj = Activator.CreateInstance(shellType);
            if (shellObj == null) return null;
            try
            {
                dynamic shell = shellObj;
                dynamic shortcut = shell.CreateShortcut(lnkPath);
                string target = shortcut.TargetPath ?? "";
                string args = shortcut.Arguments ?? "";
                string workdir = shortcut.WorkingDirectory ?? "";
                if (string.IsNullOrWhiteSpace(target)) return null;
                return new ShortcutInfo(lnkPath, target, args, workdir);
            }
            finally
            {
                if (Marshal.IsComObject(shellObj))
                    Marshal.FinalReleaseComObject(shellObj);
            }
        }
        catch
        {
            return null;
        }
    }

    public static string NormalizeName(string? name)
        => Regex.Replace((name ?? "").Trim().ToLowerInvariant(), "\\s+", "");

    public static string NormalizePath(string? path)
    {
        var value = (path ?? "").Trim().Trim('"');
        if (value.Length == 0) return "";
        try { value = Environment.ExpandEnvironmentVariables(value); } catch { }
        try { value = Path.GetFullPath(value); } catch { }
        return value.TrimEnd('\\').ToLowerInvariant();
    }

    private static IEnumerable<string> EnumerateShortcutRoots()
    {
        // 开始菜单优先，桌面自定义快捷方式其次；同名/同目标时优先使用开始菜单里的标准入口。
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Start Menu", "Programs");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Microsoft", "Windows", "Start Menu", "Programs");
        yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }
}
