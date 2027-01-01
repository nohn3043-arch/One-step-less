using System.Diagnostics;
using OneStepLess.Models;

namespace OneStepLess.Services;

public sealed record LaunchResult(bool Ok, string? Error = null);

public static class AppLauncher
{
    public static Task<LaunchResult> LaunchAsync(AppEntry app)
        => Task.Run(() => Launch(app));

    private static LaunchResult Launch(AppEntry app)
    {
        try
        {
            // 清除宿主进程（如 WorkBuddy 等 Electron 工具）注入的 ELECTRON_RUN_AS_NODE，
            // 防止被启动的 Electron 应用被降级为纯 Node 模式而静默秒退
            try { Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", null); } catch { }

            if (app.IsUwp)
            {
                if (string.IsNullOrWhiteSpace(app.Aumid))
                    return new(false, "AUMID 为空");
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "shell:AppsFolder\\" + app.Aumid.Trim(),
                    UseShellExecute = true,
                });
                return new(true);
            }

            if (app.IsWeb)
            {
                if (string.IsNullOrWhiteSpace(app.Url))
                    return new(false, "网址为空");
                Process.Start(new ProcessStartInfo { FileName = app.Url.Trim(), UseShellExecute = true });
                return new(true);
            }

            if (string.IsNullOrWhiteSpace(app.ExePath) || !File.Exists(app.ExePath))
                return new(false, "路径不存在：" + (app.ExePath ?? "(空)"));

            // 配置路径本身就是快捷方式：交给系统按快捷方式打开
            if (app.ExePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo { FileName = app.ExePath, UseShellExecute = true });
                return new(true);
            }

            var workDir = Path.GetDirectoryName(app.ExePath);
            var args = app.Args ?? "";

            // 只按目标路径匹配快捷方式，不再按应用名查找；因此不会出现同名快捷方式把目标换成别的程序。
            // 仅当配置未写启动参数时，才借用目标相同的快捷方式的参数（如 Tabbit 的启动标记）。
            if (string.IsNullOrWhiteSpace(args))
            {
                var shortcut = ShortcutResolver.FindByTarget(app.ExePath, app.Name);
                if (shortcut != null)
                {
                    if (!string.IsNullOrWhiteSpace(shortcut.Args))
                        args = shortcut.Args.Trim();
                    if (!string.IsNullOrWhiteSpace(shortcut.WorkDir) && Directory.Exists(shortcut.WorkDir))
                        workDir = shortcut.WorkDir;
                }
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = app.ExePath,
                Arguments = args,
                WorkingDirectory = string.IsNullOrWhiteSpace(workDir) ? null : workDir,
                UseShellExecute = true,
            });
            return new(true);
        }
        catch (Exception ex)
        {
            return new(false, ex.Message);
        }
    }
}
