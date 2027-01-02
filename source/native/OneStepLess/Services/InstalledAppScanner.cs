using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OneStepLess.Models;
using Microsoft.Win32;

namespace OneStepLess.Services;

public sealed record ScanResult(List<AppEntry> Apps, int Added, int Updated);

public static class InstalledAppScanner
{
    private sealed class KeywordConfig
    {
        [JsonPropertyName("keywords")]
        public string[] Keywords { get; set; } = Array.Empty<string>();

        [JsonPropertyName("programming")]
        public string[] Programming { get; set; } = Array.Empty<string>();

        [JsonPropertyName("chat")]
        public string[] Chat { get; set; } = Array.Empty<string>();
    }

    private static readonly string[] BuiltinKeywords =
    {
        "ai", "a.i.", "gpt", "chatgpt", "claude", "copilot", "gemini", "bard",
        "llm", "ollama", "lm studio", "chatglm", "deepseek", "qwen", "kimi",
        "perplexity", "grok", "cursor", "windsurf", "codeium", "tabnine",
        "trae", "codebuddy", "qoder", "zcode", "opencode", "antigravity",
        "minimax", "doubao", "豆包", "通义", "千问", "qianwen", "文心", "元宝",
        "yuanbao", "智谱", "zhipu", "清言", "星火", "讯飞", "iflytek",
        "商汤", "sensetime", "小浣熊", "raccoon", "书生", "端砚", "inkstone",
        "妙手", "lingxi", "灵犀", "marvis", "today", "loomy", "workbuddy",
        "lobster", "dola", "astudio", "mobileclaw", "agnes", "autoclaw",
        "quickwork", "amazon quick", "aws quick", "code", "agent", "bosagent",
    };

    private static readonly string[] BuiltinProgramming =
    {
        "trae", "codebuddy", "qoder", "zcode", "opencode", "antigravity",
        "copilot", "cursor", "windsurf", "codeium", "tabnine", "minimax code",
        "ide", "编程",
    };

    private static readonly string[] BuiltinChat =
    {
        "chat", "gpt", "claude", "gemini", "doubao", "豆包", "qwen", "千问",
        "qianwen", "yuanbao", "元宝", "zhipu", "智谱", "清言", "chatglm",
        "ollama", "灵犀", "lingxi", "marvis", "dola", "workbuddy", "lobster",
        "today", "loomy", "商汤", "小浣熊", "raccoon",
    };

    private static readonly string[] GenericNameTokens =
    {
        "ai", "app", "apps", "desktop", "client", "cn", "code", "studio",
        "assistant", "助手", "launcher", "update", "beta", "pro", "x64", "x86",
    };

    private static readonly string[] IgnoredNameFragments =
    {
        "uninstall", "unins", "卸载", "remove", "setup", "installer", "更新程序",
        "readme", "help", "手册", "文档", "website", "官网", "documentation",
    };

    private static readonly string[] IgnoredExeFragments =
    {
        "unins", "uninstall", "setup", "install", "update", "updater", "crash",
        "report", "helper", "repair", "service", "elevate", "launcher_update",
        "vc_redist", "dxsetup", "dotnet",
    };

    private static readonly object ConfigGate = new();
    private static KeywordConfig? _config;

    public static ScanResult ScanAndMerge(IEnumerable<AppEntry> existing)
    {
        var apps = existing.ToList();
        var discovered = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);

        TryScan("开始菜单", () => ScanStartMenuShortcuts(discovered));
        TryScan("应用列表", () => ScanAppsFolder(discovered));
        TryScan("注册表", () => ScanRegistry(discovered));

        var knownPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var knownAumids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var knownApps = apps.ToList();
        foreach (var app in apps)
        {
            if (app.IsUwp && !string.IsNullOrWhiteSpace(app.Aumid))
                knownAumids.Add(NormalizeAumid(app.Aumid));
            else if (!string.IsNullOrWhiteSpace(app.ExePath))
                knownPaths.Add(NormalizePath(app.ExePath));
        }

        var added = 0;
        var updated = 0;
        foreach (var candidate in discovered.Values)
        {
            if (IsOwnApp(candidate))
                continue;
            if (!MatchesKeywords(candidate))
                continue;

            var candidatePath = candidate.IsUwp ? null : NormalizePath(candidate.ExePath);
            var candidateAumid = candidate.IsUwp ? NormalizeAumid(candidate.Aumid) : null;
            if (candidatePath != null && knownPaths.Contains(candidatePath))
                continue;
            if (candidateAumid != null && knownAumids.Contains(candidateAumid))
                continue;
            if (IsDuplicateName(candidate, knownApps))
                continue;

            // If a user already has this app under a similar name but its old path is gone,
            // repair the existing entry instead of adding a duplicate.
            var sameNamed = apps.FirstOrDefault(a =>
                a.IsExe && string.Equals(NormalizeName(a.Name), NormalizeName(candidate.Name), StringComparison.OrdinalIgnoreCase));
            if (sameNamed != null)
            {
                if (candidate.IsExe && !File.Exists(sameNamed.ExePath) && File.Exists(candidate.ExePath))
                {
                    sameNamed.Type = "exe";
                    sameNamed.ExePath = candidate.ExePath;
                    sameNamed.Aumid = null;
                    sameNamed.Args = candidate.Args;
                    sameNamed.ProcNames = candidate.ProcNames;
                    updated++;
                }
                continue;
            }

            apps.Add(candidate);
            knownApps.Add(candidate);
            if (candidatePath != null) knownPaths.Add(candidatePath);
            if (candidateAumid != null) knownAumids.Add(candidateAumid);
            added++;
        }

        WriteScanLog(apps, discovered.Count, added, updated);
        return new ScanResult(apps, added, updated);
    }

    private static void TryScan(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[scan] " + name + ": " + ex.Message);
        }
    }

    private static KeywordConfig GetConfig()
    {
        lock (ConfigGate)
        {
            if (_config != null) return _config;

            var fallback = new KeywordConfig
            {
                Keywords = BuiltinKeywords,
                Programming = BuiltinProgramming,
                Chat = BuiltinChat,
            };

            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", "ai-keywords.json");
                if (!File.Exists(path)) return _config = WithUserKeywords(fallback);

                var parsed = JsonSerializer.Deserialize<KeywordConfig>(
                    File.ReadAllText(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed == null || parsed.Keywords.Length == 0) return _config = WithUserKeywords(fallback);

                if (parsed.Programming.Length == 0) parsed.Programming = BuiltinProgramming;
                if (parsed.Chat.Length == 0) parsed.Chat = BuiltinChat;
                return _config = WithUserKeywords(parsed);
            }
            catch
            {
                return _config = WithUserKeywords(fallback);
            }
        }
    }

    /// <summary>
    /// 用户补充的关键词：读取 %APPDATA%\one-step-less\ai-keywords.json（格式同内置表，如 {"keywords": ["xxx"]}），
    /// 与内置关键词取并集，不需要重新发版。文件不存在、为空或写坏了都不影响内置表。
    /// </summary>
    private static KeywordConfig WithUserKeywords(KeywordConfig config)
    {
        try
        {
            var path = Path.Combine(UserDataDir(), "ai-keywords.json");
            if (!File.Exists(path)) return config;

            var user = JsonSerializer.Deserialize<KeywordConfig>(
                File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (user?.Keywords == null || user.Keywords.Length == 0) return config;

            config.Keywords = config.Keywords
                .Concat(user.Keywords.Where(keyword => !string.IsNullOrWhiteSpace(keyword)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return config;
        }
        catch
        {
            // 用户文件有问题时退回内置表
            return config;
        }
    }

    private static bool MatchesKeywords(AppEntry app)
    {
        var config = GetConfig();
        var haystack = ((app.Name ?? "") + " " + (app.ExePath ?? "") + " " + (app.Note ?? "")).Trim();
        return config.Keywords.Any(keyword => ContainsKeyword(haystack, keyword));
    }

    private static bool ContainsKeyword(string haystack, string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return false;

        var normalized = keyword.Trim();
        if (Regex.IsMatch(normalized, "^[a-z0-9.]+$", RegexOptions.IgnoreCase) && normalized.Length <= 3)
        {
            return Regex.IsMatch(
                haystack,
                "(?<![a-z0-9])" + Regex.Escape(normalized) + "(?![a-z0-9])",
                RegexOptions.IgnoreCase);
        }

        return haystack.Contains(normalized, StringComparison.OrdinalIgnoreCase);
    }

    private static void ScanStartMenuShortcuts(Dictionary<string, AppEntry> discovered)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        };

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories).ToList();
            }
            catch
            {
                continue;
            }

            foreach (var lnk in files)
            {
                var displayName = Path.GetFileNameWithoutExtension(lnk).Trim();
                if (string.IsNullOrWhiteSpace(displayName) || IsIgnoredName(displayName))
                    continue;

                var shortcut = ShortcutResolver.Resolve(lnk);
                if (shortcut == null) continue;
                var target = CleanPath(shortcut.Target);
                if (!File.Exists(target)) continue;
                if (!string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (IsSystemLauncher(target) || IsIgnoredExecutable(target))
                    continue;

                AddExe(discovered, displayName, target, shortcut.Args, "自动扫描 · 开始菜单");
            }
        }
    }

    private static void ScanAppsFolder(Dictionary<string, AppEntry> discovered)
    {
        object? shellObject = null;
        object? folderObject = null;
        object? itemsObject = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType == null) return;
            shellObject = Activator.CreateInstance(shellType);
            if (shellObject == null) return;

            dynamic shell = shellObject;
            folderObject = shell.Namespace("shell:AppsFolder");
            if (folderObject == null) return;
            dynamic folder = folderObject;
            itemsObject = folder.Items();
            if (itemsObject == null) return;
            dynamic items = itemsObject;
            var count = (int)items.Count;

            for (var i = 0; i < count; i++)
            {
                object? itemObject = null;
                try
                {
                    itemObject = items.Item(i);
                    if (itemObject == null) continue;
                    dynamic item = itemObject;
                    var name = ((string?)item.Name ?? "").Trim();
                    var path = CleanPath((string?)item.Path);
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
                        continue;
                    if (IsIgnoredName(name))
                        continue;

                    if (string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(path) && !IsIgnoredExecutable(path) && !IsSystemLauncher(path))
                            AddExe(discovered, name, path, null, "自动扫描 · 开始菜单");
                        continue;
                    }

                    if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                        || Directory.Exists(path))
                        continue;

                    // AppsFolder uses the package family / AUMID as Path for Store apps.
                    if (!path.Contains('\\') && !path.Contains('/'))
                        AddUwp(discovered, name, path);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[scan] AppsFolder item " + i + ": " + ex.Message);
                }
                finally
                {
                    ReleaseCom(itemObject);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[scan] AppsFolder: " + ex.Message);
        }
        finally
        {
            ReleaseCom(itemsObject);
            ReleaseCom(folderObject);
            ReleaseCom(shellObject);
        }
    }

    private static void ScanRegistry(Dictionary<string, AppEntry> discovered)
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            TryScanRegistry(RegistryHive.LocalMachine, view, discovered);
            TryScanRegistry(RegistryHive.CurrentUser, view, discovered);
        }
    }

    private static void TryScanRegistry(RegistryHive hive, RegistryView view, Dictionary<string, AppEntry> discovered)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            foreach (var subKey in new[]
            {
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
                @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
            })
            {
                using var uninstall = baseKey.OpenSubKey(subKey);
                if (uninstall == null) continue;

                foreach (var keyName in uninstall.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = uninstall.OpenSubKey(keyName);
                        if (appKey == null) continue;

                        var systemComponent = appKey.GetValue("SystemComponent");
                        if (systemComponent is int flag && flag == 1) continue;

                        var displayName = (appKey.GetValue("DisplayName") as string)?.Trim();
                        if (string.IsNullOrWhiteSpace(displayName) || IsIgnoredName(displayName))
                            continue;

                        var displayIcon = appKey.GetValue("DisplayIcon") as string;
                        var installLocation = appKey.GetValue("InstallLocation") as string;
                        var exe = ResolveRegistryExecutable(displayIcon, installLocation, displayName);
                        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                            continue;
                        if (IsIgnoredExecutable(exe) || IsSystemLauncher(exe))
                            continue;

                        AddExe(discovered, displayName, exe, null, "自动扫描 · 注册表");
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine("[scan] registry key " + keyName + ": " + ex.Message);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[scan] registry " + hive + ": " + ex.Message);
        }
    }

    private static string? ResolveRegistryExecutable(string? displayIcon, string? installLocation, string displayName)
    {
        var iconPath = ExtractExecutablePath(displayIcon);
        if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            return iconPath;

        var folder = CleanPath(installLocation);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return null;

        foreach (var dir in new[]
        {
            folder,
            Path.Combine(folder, "bin"),
            Path.Combine(folder, "app"),
            Path.Combine(folder, "Application"),
            Path.Combine(folder, "Program"),
        })
        {
            if (!Directory.Exists(dir)) continue;

            try
            {
                var candidates = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly)
                    .Where(path => !IsIgnoredExecutable(path))
                    .Select(path => new FileInfo(path))
                    .Where(info => info.Exists)
                    .ToList();
                if (candidates.Count == 0) continue;

                var preferred = candidates.FirstOrDefault(info =>
                    IsNameSimilar(Path.GetFileNameWithoutExtension(info.Name), displayName));
                if (preferred != null) return preferred.FullName;

                return candidates.OrderByDescending(info => info.Length).First().FullName;
            }
            catch
            {
                // ignore an unreadable install folder
            }
        }

        return null;
    }

    private static string? ExtractExecutablePath(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon)) return null;

        var value = displayIcon.Trim();
        var match = Regex.Match(value, @"^(?<path>.*?),\s*-?\d+$");
        if (match.Success) value = match.Groups["path"].Value;
        value = CleanPath(value);
        return string.Equals(Path.GetExtension(value), ".exe", StringComparison.OrdinalIgnoreCase)
            ? value
            : null;
    }

    private static void AddExe(
        Dictionary<string, AppEntry> discovered,
        string name,
        string path,
        string? args,
        string source)
    {
        var fullPath = CleanPath(path);
        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath)) return;

        var key = "exe:" + NormalizePath(fullPath);
        if (discovered.ContainsKey(key)) return;

        var entry = new AppEntry
        {
            Name = name.Trim(),
            Type = "exe",
            ExePath = fullPath,
            Args = string.IsNullOrWhiteSpace(args) ? null : args.Trim(),
            ProcNames = MakeProcessNames(fullPath, name),
            Note = source,
        };
        discovered[key] = entry;
    }

    private static void AddUwp(Dictionary<string, AppEntry> discovered, string name, string aumid)
    {
        if (NormalizeAumid(aumid).Contains("microsoftofficehub", StringComparison.OrdinalIgnoreCase))
            return;

        var key = "uwp:" + NormalizeAumid(aumid);
        if (discovered.ContainsKey(key)) return;

        var entry = new AppEntry
        {
            Name = name.Trim(),
            Type = "uwp",
            Aumid = aumid.Trim(),
            ProcNames = new List<string> { name.Trim() },
            Note = "自动扫描 · Microsoft Store / 开始菜单",
        };
        discovered[key] = entry;
    }

    private static List<string> MakeProcessNames(string exePath, string displayName)
    {
        var names = new List<string>();
        var baseName = Path.GetFileNameWithoutExtension(exePath);
        if (!string.IsNullOrWhiteSpace(baseName)) names.Add(baseName);
        var display = (displayName ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(display) && !names.Any(n => n.Equals(display, StringComparison.OrdinalIgnoreCase)))
            names.Add(display);
        return names;
    }

    private static bool IsOwnApp(AppEntry app)
    {
        var name = NormalizeName(app.Name);
        if (name.Contains("ai工作台", StringComparison.OrdinalIgnoreCase)
            || name.Contains("onestepless", StringComparison.OrdinalIgnoreCase)
            || name.Contains("workbench", StringComparison.OrdinalIgnoreCase))
            return true;

        if (app.IsUwp && NormalizeAumid(app.Aumid).Contains("onestepless", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.IsNullOrWhiteSpace(app.ExePath))
        {
            var file = Path.GetFileNameWithoutExtension(app.ExePath);
            if (file.Equals("OneStepLess", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsDuplicateName(AppEntry candidate, IEnumerable<AppEntry> knownApps)
    {
        var candidateKey = NormalizeName(candidate.Name);
        if (string.IsNullOrEmpty(candidateKey)) return false;

        foreach (var existing in knownApps)
        {
            var existingKey = NormalizeName(existing.Name);
            if (string.Equals(existingKey, candidateKey, StringComparison.OrdinalIgnoreCase))
                return true;

            // Store packages and their desktop installers often use different names/paths.
            // Only compare names across different app types, so two separate desktop apps
            // such as WorkBuddy and WorkBuddy AI are both kept.
            if (candidate.IsUwp == existing.IsUwp)
                continue;

            if (candidateKey.Length >= 2 && existingKey.Length >= 2
                && (existingKey.Contains(candidateKey, StringComparison.Ordinal)
                    || candidateKey.Contains(existingKey, StringComparison.Ordinal)))
                return true;

            if (Tokenize(candidate.Name).Intersect(Tokenize(existing.Name), StringComparer.Ordinal).Any())
                return true;
        }

        return false;
    }

    private static IEnumerable<string> Tokenize(string? name)
    {
        var normalized = (name ?? "").ToLowerInvariant();
        var tokens = Regex.Split(normalized, @"[\s\-_.·/]+")
            .Select(t => t.Trim())
            .Where(t => t.Length >= 2)
            .Where(t => !GenericNameTokens.Contains(t, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal);
        return tokens;
    }

    private static string NormalizeName(string? name)
        => Regex.Replace((name ?? "").Trim().ToLowerInvariant(), @"[\s\-_.·/]+", "");

    private static string NormalizePath(string? path)
    {
        var value = CleanPath(path).ToLowerInvariant().Replace('/', '\\');
        return value.TrimEnd('\\');
    }

    private static string NormalizeAumid(string? aumid)
        => (aumid ?? "").Trim().ToLowerInvariant();

    private static string CleanPath(string? path)
    {
        var value = (path ?? "").Trim();
        if (value.StartsWith("\"", StringComparison.Ordinal) && value.EndsWith("\"", StringComparison.Ordinal))
            value = value[1..^1];
        return Environment.ExpandEnvironmentVariables(value.Trim());
    }

    private static bool IsIgnoredName(string name)
        => IgnoredNameFragments.Any(fragment =>
            name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static bool IsIgnoredExecutable(string path)
    {
        var file = Path.GetFileNameWithoutExtension(path);
        return IgnoredExeFragments.Any(fragment =>
            file.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSystemLauncher(string path)
    {
        var file = Path.GetFileName(path);
        return file.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("wscript.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("mshta.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNameSimilar(string exeName, string displayName)
    {
        var left = NormalizeName(exeName);
        var right = NormalizeName(displayName);
        if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
        return left.Contains(right, StringComparison.Ordinal)
            || right.Contains(left, StringComparison.Ordinal)
            || Tokenize(exeName).Intersect(Tokenize(displayName), StringComparer.Ordinal).Any();
    }

    private static void ReleaseCom(object? value)
    {
        try
        {
            if (value != null && Marshal.IsComObject(value))
                Marshal.FinalReleaseComObject(value);
        }
        catch
        {
            // COM cleanup is best effort
        }
    }

    private static string UserDataDir()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "one-step-less");

    private static void WriteScanLog(List<AppEntry> apps, int discovered, int added, int updated)
    {
        try
        {
            var dir = UserDataDir();
            Directory.CreateDirectory(dir);
            var lines = new List<string>
            {
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  discovered=" + discovered
                    + " added=" + added + " updated=" + updated + " total=" + apps.Count,
            };
            lines.AddRange(apps.Select(app => app.Name + " | " + app.Type + " | " + (app.ExePath ?? app.Aumid ?? "")));
            File.WriteAllText(Path.Combine(dir, "scan.log"), string.Join(Environment.NewLine, lines), Encoding.UTF8);
        }
        catch
        {
            // diagnostics must never break startup
        }
    }
}
