using System.Diagnostics;
using OneStepLess.Models;

namespace OneStepLess.Services;

public static class ProcessMonitor
{
    public static Dictionary<string, bool> GetStatus(IEnumerable<AppEntry> apps)
    {
        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return result;
        }

        var byName = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in processes)
        {
            try
            {
                var name = p.ProcessName;
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!byName.TryGetValue(name, out var list))
                {
                    list = new List<Process>();
                    byName[name] = list;
                }
                list.Add(p);
            }
            catch
            {
                // 进程退出或权限不足，忽略
            }
        }

        try
        {
            foreach (var app in apps)
            {
                var wanted = app.ProcNames
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n.Trim().ToLowerInvariant())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var matched = new List<Process>();
                foreach (var procName in wanted)
                {
                    if (byName.TryGetValue(procName, out var list))
                        matched.AddRange(list);
                }

                if (matched.Count == 0)
                {
                    result[app.Id] = false;
                    continue;
                }

                if (app.IsExe && !string.IsNullOrWhiteSpace(app.ExePath))
                {
                    var wantDir = Path.GetDirectoryName(app.ExePath.ToLowerInvariant()) ?? "";
                    var found = false;
                    foreach (var p in matched)
                    {
                        var procPath = TryGetPath(p);
                        if (string.IsNullOrWhiteSpace(procPath))
                        {
                            // 路径不可得时退回纯名字判定，和原实现一致
                            found = true;
                            break;
                        }
                        var procDir = Path.GetDirectoryName(procPath.ToLowerInvariant()) ?? "";
                        if (procDir == wantDir || procDir.StartsWith(wantDir + "\\", StringComparison.OrdinalIgnoreCase)
                            || wantDir.StartsWith(procDir + "\\", StringComparison.OrdinalIgnoreCase))
                        {
                            found = true;
                            break;
                        }
                    }
                    result[app.Id] = found;
                }
                else
                {
                    result[app.Id] = true;
                }
            }
        }
        finally
        {
            foreach (var p in processes)
            {
                try { p.Dispose(); } catch { }
            }
        }

        return result;
    }

    private static string? TryGetPath(Process p)
    {
        try
        {
            return p.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }
}
