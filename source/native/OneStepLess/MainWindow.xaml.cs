using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using OneStepLess.Models;
using OneStepLess.Services;
using Application = System.Windows.Application;
using Button = System.Windows.Controls.Button;
using DragEventArgs = System.Windows.DragEventArgs;
using MessageBox = System.Windows.MessageBox;

namespace OneStepLess;

public partial class MainWindow : Window
{
    private readonly ConfigStore _config = AppServices.Config;
    private readonly IconService _icons = AppServices.Icons;
    private readonly SigninService _signin = AppServices.Signin;
    private readonly SettingsStore _settingsStore = AppServices.Settings;
    private readonly WebAppStore _webStore = AppServices.Web;
    private readonly WebIconService _webIcons = AppServices.WebIcons;
    private readonly WebSigninService _webSignin = AppServices.WebSignin;

    private AppSettings _settings = new();
    private List<AppEntry> _apps = new();
    private Dictionary<string, bool> _status = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ImageSource?> _iconMap = new(StringComparer.OrdinalIgnoreCase);
    private ObservableCollection<AppCardVm> _cards = new();
    private List<WebSite> _webSites = new();
    private ObservableCollection<WebCardVm> _webCards = new();
    private bool _listView;
    private bool _webListView;
    private bool _sidebarVisible;
    private bool _dark;
    private bool _loaded;
    private bool _statusBusy;
    private bool _applyingModule;
    private ModuleKind _module = ModuleKind.Apps;
    private DispatcherTimer? _statusTimer;
    private DispatcherTimer? _toastTimer;
    private System.Windows.Forms.NotifyIcon? _tray;
    private bool _isQuitting;

    private enum ModuleKind
    {
        Apps,
        Web,
    }

    public MainWindow()
    {
        InitializeComponent();
        _settings = _settingsStore.Load();
        _dark = string.Equals(_settings.Theme, "dark", StringComparison.OrdinalIgnoreCase);
        _listView = _settings.ListView;
        _webListView = _settings.WebListView;
        _sidebarVisible = _settings.SidebarVisible;
        _module = string.Equals(_settings.Module, "web", StringComparison.OrdinalIgnoreCase)
            ? ModuleKind.Web
            : ModuleKind.Apps;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;

        LogoImage.Source = _icons.LoadLogo();

        Width = Math.Max(MinWidth, _settings.Width);
        Height = Math.Max(MinHeight, _settings.Height);
        RestorePlacement();
        ApplyThemeUi();
        ApplyViewUi();
        ApplySidebarUi();
        LoadWebSites();
        ApplyModuleUi();

        SmoothScroll.Enable(GridScroll);
        SmoothScroll.Enable(ListScroll);
        SmoothScroll.Enable(WebGridScroll);
        SmoothScroll.Enable(WebListScroll);

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _statusTimer.Tick += async (_, _) => await RefreshStatusAsync(false);
        _statusTimer.Start();

        SetupTray();
        _ = RefreshAllAsync(true);
        CheckForUpdatesSilently();
    }

    private void Window_SourceInitialized(object sender, EventArgs e)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var preference = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref preference, sizeof(int));
            // 钩住 WM_SYSCOMMAND/SC_RESTORE：无边框窗口最小化后点击任务栏
            // 可能不触发还原，这里强制还原并前置。
            System.Windows.Interop.HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        }
        catch { }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_SYSCOMMAND = 0x0112;
        const long SC_RESTORE = 0xF120;
        if (msg == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFF0) == SC_RESTORE
            && WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveState();
        if (!_isQuitting)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        DisposeTray();
    }

    private async Task RefreshAllAsync(bool scanInstalled = false)
    {
        try
        {
            _apps = _config.Load();
            await RefreshSnapshotAsync(_apps);

            if (scanInstalled)
            {
                ShowToast("正在扫描已安装应用…");
                var baseline = _config.Load();
                var snapshot = baseline.Select(a => a.Clone()).ToList();
                var scan = await Task.Run(() => InstalledAppScanner.ScanAndMerge(snapshot));
                if (scan.Added > 0 || scan.Updated > 0)
                {
                    // 扫描期间用户可能已编辑/删除应用：以最新清单为准合并扫描增量，不用旧快照整体覆盖。
                    var latest = _config.Load();
                    var merged = MergeScanResult(latest, baseline, scan.Apps);
                    try
                    {
                        _config.Save(merged);
                    }
                    catch (Exception ex)
                    {
                        ShowToast("保存扫描结果失败：" + ex.Message);
                        return;
                    }
                    _apps = merged;
                    await RefreshSnapshotAsync(_apps);
                    if (scan.Added > 0)
                        ShowToast("已扫描并添加 " + scan.Added + " 个应用");
                }
            }
        }
        catch (Exception ex)
        {
            ShowToast("加载失败：" + ex.Message);
        }
    }

    private static List<AppEntry> MergeScanResult(List<AppEntry> latest, List<AppEntry> baseline, List<AppEntry> scanned)
    {
        var baselineById = baseline.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        var latestById = latest.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        var result = latest.ToList();

        foreach (var scanApp in scanned)
        {
            if (baselineById.TryGetValue(scanApp.Id, out var before))
            {
                // 扫描对已有条目的修复（如失效路径修复）：仅当用户在扫描期间没改过该条目时才应用。
                if (SameAppFields(before, scanApp)) continue;
                if (latestById.TryGetValue(scanApp.Id, out var current) && SameAppFields(current, before))
                {
                    var index = result.FindIndex(a => a.Id == scanApp.Id);
                    if (index >= 0) result[index] = scanApp;
                }
                continue;
            }

            // 扫描新发现的条目：只补当前清单里还没有的（按 Id 与路径去重）。
            if (latestById.ContainsKey(scanApp.Id)) continue;
            var scanPath = ShortcutResolver.NormalizePath(scanApp.ExePath);
            if (scanPath.Length > 0
                && result.Any(a => ShortcutResolver.NormalizePath(a.ExePath) == scanPath))
                continue;
            result.Add(scanApp);
            latestById[scanApp.Id] = scanApp;
        }
        return result;
    }

    private static bool SameAppFields(AppEntry a, AppEntry b)
        => string.Equals(a.Name, b.Name, StringComparison.Ordinal)
        && string.Equals(a.DisplayName, b.DisplayName, StringComparison.Ordinal)
        && string.Equals(a.Type, b.Type, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.ExePath, b.ExePath, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.Args ?? "", b.Args ?? "", StringComparison.Ordinal)
        && string.Equals(a.Aumid ?? "", b.Aumid ?? "", StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.Url ?? "", b.Url ?? "", StringComparison.Ordinal)
        && string.Equals(a.Note ?? "", b.Note ?? "", StringComparison.Ordinal)
        && a.ProcNames.SequenceEqual(b.ProcNames, StringComparer.OrdinalIgnoreCase);

    private async Task RefreshSnapshotAsync(List<AppEntry> apps)
    {
        var statusTask = Task.Run(() => ProcessMonitor.GetStatus(apps));
        var iconTask = Task.Run(() => _icons.GetIcons(apps));
        _status = await statusTask;
        _iconMap = await iconTask;
        RebuildCards();
    }

    private async Task ReloadAppsAsync()
    {
        await RefreshAllAsync();
        ShowToast("已更新");
    }

    private async Task RefreshStatusAsync(bool notify)
    {
        if (_statusBusy) return;
        _statusBusy = true;
        try
        {
            var snapshot = await Task.Run(() => ProcessMonitor.GetStatus(_apps));
            _status = snapshot;
            foreach (var card in _cards)
                card.IsRunning = _status.TryGetValue(card.Id, out var running) && running;
            if (notify) ShowToast("状态已刷新");
        }
        catch (Exception ex)
        {
            if (notify) ShowToast("刷新失败：" + ex.Message);
        }
        finally
        {
            _statusBusy = false;
        }
    }

    private void RebuildCards()
    {
        var query = SearchBox.Text.Trim().ToLowerInvariant();
        var filtered = _apps.Where(app =>
        {
            var text = (app.Name + " " + (app.DisplayName ?? "") + " " + (app.Note ?? "")).ToLowerInvariant();
            return query.Length == 0 || text.Contains(query, StringComparison.Ordinal);
        });

        var ordered = filtered
            .OrderByDescending(app => _status.TryGetValue(app.Id, out var running) && running)
            .ThenBy(app => _apps.IndexOf(app))
            .ToList();

        _cards = new ObservableCollection<AppCardVm>(ordered.Select(app => new AppCardVm(
            app,
            _status.TryGetValue(app.Id, out var running) && running,
            _iconMap.TryGetValue(app.Id, out var icon) ? icon : null)));

        GridItems.ItemsSource = _cards;
        ListItems.ItemsSource = _cards;
        CountLabel.Text = _cards.Count + " 个应用";
        EmptyText.Visibility = _cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_module == ModuleKind.Web) BuildWebCards();
        else RebuildCards();
    }

    private async void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not AppCardVm card) return;
        button.IsEnabled = false;
        try
        {
            var result = await AppLauncher.LaunchAsync(card.Entry);
            if (!result.Ok)
            {
                ShowToast("启动失败：" + (result.Error ?? "未知错误"));
                return;
            }
            ShowToast("已启动");
            await Task.Delay(2200);
            await RefreshStatusAsync(false);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e) => OpenEditor(null);

    private async void OpenEditor(AppEntry? entry, string? prefillPath = null)
    {
        var editor = new EditorWindow(entry, prefillPath) { Owner = this };
        if (editor.ShowDialog() == true)
            await ReloadAppsAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
        => await RefreshStatusAsync(true);

    private void CheckForUpdatesSilently()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(3000); // 让主界面先就绪
            var result = await UpdateService.CheckLatestAsync();
            if (!result.Ok || result.Info == null) return;
            var info = result.Info;
            if (string.Equals(_settings.SkipVersion, info.Version, StringComparison.Ordinal)) return;
            await Dispatcher.InvokeAsync(() => PromptUpdate(info));
        });
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;
        try
        {
            ShowToast("正在检查更新…");
            var result = await Task.Run(UpdateService.CheckLatestAsync);
            if (!result.Ok)
            {
                ShowToast("检查更新失败：" + (result.Error ?? "网络或接口异常"));
                return;
            }
            if (result.Info == null)
            {
                ShowToast("当前已是最新版本 (v" + UpdateService.CurrentVersion + ")");
                return;
            }
            PromptUpdate(result.Info);
        }
        catch (Exception ex)
        {
            ShowToast("检查更新失败：" + ex.Message);
        }
        finally
        {
            if (btn != null) btn.IsEnabled = true;
        }
    }

    private void PromptUpdate(UpdateInfo info)
    {
        var result = MessageBox.Show(this,
            "发现新版本：" + info.TagName + "\n\n当前版本：v" + UpdateService.CurrentVersion +
            "\n是否立即下载并安装？",
            "One Step Less - 更新",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
        if (result == MessageBoxResult.Yes)
        {
            _ = DownloadAndInstallAsync(info);
        }
        else if (result == MessageBoxResult.No)
        {
            // 记住跳过此版本，不再重复提示
            _settings.SkipVersion = info.Version;
            _settingsStore.Save(_settings);
        }
    }

    private async Task DownloadAndInstallAsync(UpdateInfo info)
    {
        try
        {
            ShowToast("正在下载更新 " + info.TagName + " …");
            var path = await Task.Run(() => UpdateService.DownloadAsync(info));
            if (path == null || !File.Exists(path))
            {
                ShowToast("下载失败，请稍后重试或手动下载");
                return;
            }
            ShowToast("下载完成，正在退出并安装…");

            // 先退出自身（释放 exe 占用）；App.OnExit 里再延迟拉起静默安装器，避免覆盖正在运行的 exe。
            UpdateService.PendingInstallerPath = path;
            _isQuitting = true;
            DisposeTray();
            Close();
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            ShowToast("更新失败：" + ex.Message);
        }
    }

    private void Signin_Click(object sender, RoutedEventArgs e)
    {
        var window = new SigninWindow(_config, _signin) { Owner = this };
        window.ShowDialog();
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        _dark = !_dark;
        ApplyThemeUi();
        SaveState();
    }

    private void View_Click(object sender, RoutedEventArgs e)
    {
        _listView = !_listView;
        ApplyViewUi();
        SaveState();
    }

    private void ApplyThemeUi()
    {
        ThemeManager.Apply(_dark ? "dark" : "light");
        ThemeBtn.Content = _dark ? "浅色" : "深色";
        ApplyPersonalization();
    }

    private void ApplyViewUi()
    {
        GridScroll.Visibility = _listView ? Visibility.Collapsed : Visibility.Visible;
        ListScroll.Visibility = _listView ? Visibility.Visible : Visibility.Collapsed;
        ViewBtn.Content = _listView ? "网格" : "列表";
        ApplyWebViewUi();
    }

    private void ApplyWebViewUi()
    {
        WebGridScroll.Visibility = _webListView ? Visibility.Collapsed : Visibility.Visible;
        WebListScroll.Visibility = _webListView ? Visibility.Visible : Visibility.Collapsed;
        WebViewBtn.Content = _webListView ? "网格" : "列表";
    }

    /// <summary>显示 / 隐藏左侧侧边栏：隐藏时内容区占满整行，从标题栏的箭头按钮恢复。</summary>
    private void ApplySidebarUi()
    {
        SidebarColumn.Width = _sidebarVisible ? new GridLength(39) : new GridLength(0);
        SidebarBorder.Visibility = _sidebarVisible ? Visibility.Visible : Visibility.Collapsed;
        SidebarToggleBtn.ToolTip = _sidebarVisible ? "隐藏侧边栏" : "显示侧边栏";
        SidebarToggleIcon.Data = Geometry.Parse(_sidebarVisible
            ? "M9,2.5 L4.5,7 L9,11.5"
            : "M4.5,2.5 L9,7 L4.5,11.5");
    }

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e)
    {
        _sidebarVisible = !_sidebarVisible;
        ApplySidebarUi();
        SaveState();
    }

    /// <summary>切换 AI 应用 / Web-AI 模块：只切面板可见性，两个模块各自保留状态。</summary>
    private void ApplyModuleUi()
    {
        if (_applyingModule) return;
        _applyingModule = true;
        try
        {
            var apps = _module == ModuleKind.Apps;
            AppsPanel.Visibility = apps ? Visibility.Visible : Visibility.Collapsed;
            WebPanel.Visibility = apps ? Visibility.Collapsed : Visibility.Visible;

            if (apps) NavApps.IsChecked = true;
            else NavWeb.IsChecked = true;

            CountLabel.Text = _cards.Count + " 个应用";
            WebCountLabel.Text = _webCards.Count + " 个网页";
            SearchPlaceholder.Text = apps ? "搜索名称或厂商…" : "搜索网页名称、网址或备注…";
        }
        finally
        {
            _applyingModule = false;
        }
    }

    private void Module_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton radio || radio.Tag is not string tag) return;

        var module = tag == "web" ? ModuleKind.Web : ModuleKind.Apps;
        if (module == _module) return;

        _module = module;
        if (!_loaded) return;

        ApplyModuleUi();
        SaveState();
    }

    private void LoadWebSites()
    {
        try
        {
            _webSites = _webStore.Load();
        }
        catch
        {
            _webSites = new List<WebSite>();
        }
        BuildWebCards();
    }

    private void BuildWebCards()
    {
        var query = SearchBox.Text.Trim().ToLowerInvariant();
        var signed = _webSignin.LoadToday();

        var ordered = _webSites.Where(site => site.Enabled).Where(site =>
        {
            var text = (site.Name + " " + site.Url + " " + (site.Note ?? "")).ToLowerInvariant();
            return query.Length == 0 || text.Contains(query, StringComparison.Ordinal);
        }).ToList();

        _webCards = new ObservableCollection<WebCardVm>(ordered.Select(site =>
            new WebCardVm(site, _webIcons.Get(site), signed.Contains(site.Id) && site.SigninEnabled)));

        WebGridItems.ItemsSource = _webCards;
        WebListItems.ItemsSource = _webCards;
        WebCountLabel.Text = _webCards.Count + " 个网页";

        if (_webCards.Count > 0)
        {
            WebEmptyText.Visibility = Visibility.Collapsed;
        }
        else
        {
            WebEmptyText.Text = _webSites.Count == 0
                ? "还没有网页 AI，点右上角「添加网页」"
                : "没有匹配的网页";
            WebEmptyText.Visibility = Visibility.Visible;
        }
    }

    private void AddWeb_Click(object sender, RoutedEventArgs e)
    {
        var id = "web-" + Guid.NewGuid().ToString("N")[..8];
        var dialog = new WebEditorWindow(null, id, _webIcons) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var site = dialog.Site;
        ApplyWebIconChange(_webIcons, site, dialog);

        _webSites.Add(site);
        if (!TrySaveWebSites()) return;
        BuildWebCards();
        ApplyModuleUi();
        ShowToast("已添加 " + site.Name);
    }

    private void EditWeb(WebSite site)
    {
        var dialog = new WebEditorWindow(site, site.Id, _webIcons) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var updated = dialog.Site;
        ApplyWebIconChange(_webIcons, updated, dialog);

        var index = _webSites.FindIndex(item => item.Id == site.Id);
        if (index >= 0) _webSites[index] = updated;
        else _webSites.Add(updated);

        if (!TrySaveWebSites()) return;
        BuildWebCards();
        ShowToast("已保存");
    }

    private bool TrySaveWebSites()
    {
        try
        {
            _webStore.Save(_webSites);
            return true;
        }
        catch (Exception ex)
        {
            ShowToast("保存失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>把网页编辑器里的图标选择落到 web-icons，并回填清单里的图标文件名。</summary>
    internal static void ApplyWebIconChange(WebIconService icons, WebSite site, WebEditorWindow dialog)
    {
        if (!string.IsNullOrWhiteSpace(dialog.PendingIconPath))
        {
            var file = icons.Set(site.Id, dialog.PendingIconPath!);
            if (file != null) site.Icon = file;
        }
        else if (dialog.IconCleared)
        {
            icons.Clear(site.Id);
            site.Icon = null;
        }
    }

    private void WebLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not WebCardVm card) return;
        OpenWeb(card.Site);
    }

    private void OpenWeb(WebSite site)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = site.Url, UseShellExecute = true });
            ShowToast("已在浏览器打开 " + site.Host);
        }
        catch (Exception ex)
        {
            ShowToast("打开失败：" + ex.Message);
        }
    }

    private void OpenWebInWindow(WebSite site)
    {
        var window = new WebViewWindow(site.Url, browser: true, title: site.Name) { Owner = this };
        window.Show();
    }

    private void WebCard_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not WebCardVm card) return;
        e.Handled = true;

        var menu = new ContextMenu();

        var open = new MenuItem { Header = "在浏览器打开" };
        open.Click += (_, _) => OpenWeb(card.Site);
        var openIn = new MenuItem { Header = "在窗口内打开" };
        openIn.Click += (_, _) => OpenWebInWindow(card.Site);
        var edit = new MenuItem { Header = "编辑" };
        edit.Click += (_, _) => EditWeb(card.Site);
        var changeIcon = new MenuItem { Header = "更换图标…" };
        changeIcon.Click += (_, _) => ChangeWebIcon(card.Site);
        var clearIcon = new MenuItem { Header = "清除图标" };
        clearIcon.Click += (_, _) => ClearWebIcon(card.Site);
        var delete = new MenuItem { Header = "删除", Foreground = (Brush)FindResource("DangerBrush") };
        delete.Click += (_, _) => DeleteWeb(card.Site);

        menu.Items.Add(open);
        menu.Items.Add(openIn);
        menu.Items.Add(new Separator());
        menu.Items.Add(edit);
        menu.Items.Add(changeIcon);
        menu.Items.Add(clearIcon);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);

        menu.PlacementTarget = element;
        menu.Opened += (_, _) => AnimateMenuOpen(menu);
        menu.IsOpen = true;
    }

    private void ChangeWebIcon(WebSite site)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择卡片图标",
            Filter = "图片|*.png;*.ico;*.jpg;*.jpeg;*.webp|所有文件|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;

        var file = _webIcons.Set(site.Id, dialog.FileName);
        if (file == null)
        {
            ShowToast("这个文件无法作为图标使用");
            return;
        }

        site.Icon = file;
        if (!TrySaveWebSites()) return;
        BuildWebCards();
        ShowToast("图标已更新");
    }

    private void ClearWebIcon(WebSite site)
    {
        _webIcons.Clear(site.Id);
        site.Icon = null;
        if (!TrySaveWebSites()) return;
        BuildWebCards();
        ShowToast("图标已清除");
    }

    private void DeleteWeb(WebSite site)
    {
        var result = MessageBox.Show(this, "确定删除「" + site.Name + "」吗？", "One Step Less",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _webSites.RemoveAll(item => item.Id == site.Id);
        if (!TrySaveWebSites()) return;
        _webIcons.Clear(site.Id);
        BuildWebCards();
        ApplyModuleUi();
        ShowToast("已删除");
    }

    private void WebSignin_Click(object sender, RoutedEventArgs e)
    {
        if (_webSites.Count == 0)
        {
            ShowToast("先添加网页再签到");
            return;
        }

        var window = new WebSigninWindow(_webSites, _webSignin, _webIcons) { Owner = this };
        window.ShowDialog();
        // 齿轮设置里增删过的网页只改了内存清单，关窗时在这里落盘
        if (window.SitesChanged) TrySaveWebSites();
        BuildWebCards();
    }

    private void WebSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new WebCardSettingsWindow(_webSites, _webIcons) { Owner = this };
        dialog.ShowDialog();
        if (!dialog.Changed) return;

        if (!TrySaveWebSites()) return;
        BuildWebCards();
        ApplyModuleUi();
        ShowToast("网页设置已更新");
    }

    private void WebView_Click(object sender, RoutedEventArgs e)
    {
        _webListView = !_webListView;
        ApplyWebViewUi();
        SaveState();
    }

    private void Personalize_Click(object sender, RoutedEventArgs e)
    {
        var window = new PersonalizationWindow(_settings,
            onChanged: () =>
            {
                ApplyPersonalization();
                SaveState();
            })
        { Owner = this };
        window.ShowDialog();
    }

    /// <summary>应用个性化设置：主题色、图标底色、背景图、毛玻璃与列表列数。</summary>
    private void ApplyPersonalization()
    {
        var res = Application.Current.Resources;

        if (TryParseColor(_settings.AccentColor, out var accent))
        {
            res["AccentSolidBrush"] = FreezeBrush(new SolidColorBrush(accent));
            var light = Blend(accent, Colors.White, 0.55);
            res["AccentLightBrush"] = FreezeBrush(new SolidColorBrush(light));
            var mid = Blend(accent, Colors.White, 0.25);

            var grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 0);
            grad.GradientStops.Add(new GradientStop(accent, 0));
            grad.GradientStops.Add(new GradientStop(mid, 0.55));
            grad.GradientStops.Add(new GradientStop(light, 1));
            grad.Freeze();
            res["AccentBrush"] = grad;
            res["RunningBorderBrush"] = FreezeBrush(new SolidColorBrush(
                Color.FromArgb(0x8C, accent.R, accent.G, accent.B)));
        }
        else
        {
            res.Remove("AccentSolidBrush");
            res.Remove("AccentLightBrush");
            res.Remove("AccentBrush");
            res.Remove("RunningBorderBrush");
        }

        if (TryParseColor(_settings.IconBgColor, out var iconBg))
            res["IconBgBrush"] = FreezeBrush(new SolidColorBrush(iconBg));
        else
            res.Remove("IconBgBrush");

        if (TryParseColor(_settings.CardBgColor, out var cardBg))
        {
            res["CardBgBrush"] = FreezeBrush(new SolidColorBrush(cardBg));
            res["CardHoverBrush"] = FreezeBrush(new SolidColorBrush(Blend(cardBg, Colors.White, 0.5)));
        }
        else
        {
            res.Remove("CardBgBrush");
            res.Remove("CardHoverBrush");
        }

        var spec = string.IsNullOrWhiteSpace(_settings.BackgroundImage)
            ? "bg-main.png"
            : _settings.BackgroundImage;
        var bgDisabled = string.Equals(spec, "none", StringComparison.OrdinalIgnoreCase);
        BgImage.Source = bgDisabled ? null : LoadImageCached(spec);
        BgImage.Visibility = bgDisabled || _dark ? Visibility.Collapsed : Visibility.Visible;
        DarkGlow.Visibility = _dark ? Visibility.Visible : Visibility.Collapsed;

        var blur = Math.Max(0, Math.Min(60, _settings.BackgroundBlur));
        if (blur > 0.5)
        {
            BgImage.Effect = new BlurEffect { Radius = blur, KernelType = KernelType.Gaussian };
            BgImage.Margin = new Thickness(-Math.Ceiling(blur * 0.6));
        }
        else
        {
            BgImage.Effect = null;
            BgImage.Margin = new Thickness(0);
        }
        BgImage.Opacity = Math.Max(0.05, Math.Min(1, _settings.BackgroundOpacity));
        BgImage.Stretch = _settings.BackgroundFit.ToLowerInvariant() switch
        {
            "uniform" => Stretch.Uniform,
            "stretch" => Stretch.Fill,
            _ => Stretch.UniformToFill,
        };
    }

    private static SolidColorBrush FreezeBrush(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static Color Blend(Color c, Color other, double ratio)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(c.R + (other.R - c.R) * ratio),
            (byte)Math.Round(c.G + (other.G - c.G) * ratio),
            (byte)Math.Round(c.B + (other.B - c.B) * ratio));
    }

    private static bool TryParseColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            var s = hex.Trim();
            if (s.StartsWith('#'))
            {
                if (s.Length == 7)
                    color = Color.FromRgb(
                        Convert.ToByte(s.Substring(1, 2), 16),
                        Convert.ToByte(s.Substring(3, 2), 16),
                        Convert.ToByte(s.Substring(5, 2), 16));
                else if (s.Length == 9)
                    color = Color.FromArgb(
                        Convert.ToByte(s.Substring(1, 2), 16),
                        Convert.ToByte(s.Substring(3, 2), 16),
                        Convert.ToByte(s.Substring(5, 2), 16),
                        Convert.ToByte(s.Substring(7, 2), 16));
                else
                    return false;
            }
            else if (s.Length == 6)
            {
                color = Color.FromRgb(
                    Convert.ToByte(s.Substring(0, 2), 16),
                    Convert.ToByte(s.Substring(2, 2), 16),
                    Convert.ToByte(s.Substring(4, 2), 16));
            }
            else
            {
                return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private string? _bgSpecCached;
    private ImageSource? _bgImageCached;

    private ImageSource? LoadImageCached(string spec)
    {
        if (string.Equals(_bgSpecCached, spec, StringComparison.OrdinalIgnoreCase)
            && _bgImageCached != null)
        {
            return _bgImageCached;
        }
        _bgSpecCached = spec;
        _bgImageCached = LoadImageFromSpec(spec);
        return _bgImageCached;
    }

    private static ImageSource? LoadImageFromSpec(string spec)
    {
        try
        {
            var path = Path.IsPathRooted(spec)
                ? spec
                : Path.Combine(AppContext.BaseDirectory, "Assets", spec);
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Max_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Titlebar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindButtonAncestor(e.OriginalSource as DependencyObject) != null) return;
        if (e.ClickCount == 2)
        {
            Max_Click(sender, e);
            return;
        }
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void Card_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not AppCardVm card) return;
        e.Handled = true;

        var menu = new ContextMenu();
        var launch = new MenuItem { Header = "启动 / 打开" };
        launch.Click += async (_, _) =>
        {
            var result = await AppLauncher.LaunchAsync(card.Entry);
            ShowToast(result.Ok ? "已启动" : "启动失败：" + (result.Error ?? "未知错误"));
            await Task.Delay(2200);
            await RefreshStatusAsync(false);
        };
        var edit = new MenuItem { Header = "编辑" };
        edit.Click += (_, _) => OpenEditor(card.Entry);
        var delete = new MenuItem { Header = "删除", Foreground = (Brush)FindResource("DangerBrush") };
        delete.Click += async (_, _) => await DeleteAppAsync(card.Entry);

        menu.Items.Add(launch);
        menu.Items.Add(edit);
        menu.Items.Add(delete);
        menu.PlacementTarget = element;
        menu.Opened += (_, _) => AnimateMenuOpen(menu);
        menu.IsOpen = true;
    }

    private void AnimateMenuOpen(ContextMenu menu)
    {
        if (menu.Template?.FindName("root", menu) is not UIElement root) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var tt = new TranslateTransform(0, 10);
        root.RenderTransform = tt;
        root.Opacity = 0;
        root.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
    }

    private async Task DeleteAppAsync(AppEntry entry)
    {
        var result = MessageBox.Show(this, "确定删除「" + entry.Name + "」吗？", "One Step Less",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        var apps = _config.Load();
        apps.RemoveAll(a => a.Id == entry.Id);
        try
        {
            _config.Save(apps);
        }
        catch (Exception ex)
        {
            ShowToast("删除失败：" + ex.Message);
            return;
        }
        await ReloadAppsAsync();
        ShowToast("已删除");
    }

    private void Window_DragEnter(object sender, DragEventArgs e)
    {
        if (_module != ModuleKind.Apps)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            DropOverlay.Visibility = Visibility.Visible;
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = _module == ModuleKind.Apps && e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
        => DropOverlay.Visibility = Visibility.Collapsed;

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (_module != ModuleKind.Apps) return;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null || files.Length == 0) return;

        var file = files[0];
        if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var info = await Task.Run(() => ShortcutResolver.Resolve(file));
            if (info == null)
            {
                ShowToast("无法解析该快捷方式");
                return;
            }
            file = info.Target;
        }

        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            ShowToast("仅支持 exe 或 lnk 文件");
            return;
        }

        OpenEditor(null, file);
    }

    private void SetupTray()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "logo.ico");
            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = new System.Drawing.Icon(iconPath),
                Text = "One Step Less",
                Visible = true,
            };
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("显示工作台", null, (_, _) => ShowFromTray());
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, (_, _) => ExitApp());
            _tray.ContextMenuStrip = menu;
            _tray.Click += (_, _) => ShowFromTray();
            _tray.DoubleClick += (_, _) => ShowFromTray();
        }
        catch
        {
            _tray = null;
        }
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        // 自定义无边框窗口从任务栏点击还原时，WPF 可能只改变状态不前置窗口，
        // 这里在非最小化状态下强制前置，保证点任务栏图标能弹出窗口。
        if (WindowState == WindowState.Minimized) return;
        if (!IsVisible) return;
        Activate();
        Topmost = true;
        Topmost = false;
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
    }

    private void ExitApp()
    {
        _isQuitting = true;
        DisposeTray();
        Close();
        Application.Current.Shutdown();
    }

    private void DisposeTray()
    {
        if (_tray == null) return;
        _tray.Visible = false;
        _tray.Dispose();
        _tray = null;
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBorder.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _toastTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _toastTimer.Stop();
        _toastTimer.Tick -= ToastTimer_Tick;
        _toastTimer.Tick += ToastTimer_Tick;
        _toastTimer.Start();
    }

    private void ToastTimer_Tick(object? sender, EventArgs e)
    {
        _toastTimer?.Stop();
        ToastBorder.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260)));
    }

    private void RestorePlacement()
    {
        if (_settings.Left is double left && _settings.Top is double top && IsOnScreen(left, top))
        {
            Left = left;
            Top = top;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
            Top = area.Top + Math.Max(0, (area.Height - Height) / 2);
        }
        if (_settings.Maximized) WindowState = WindowState.Maximized;
    }

    private bool IsOnScreen(double left, double top)
    {
        var vLeft = SystemParameters.VirtualScreenLeft;
        var vTop = SystemParameters.VirtualScreenTop;
        var vRight = vLeft + SystemParameters.VirtualScreenWidth;
        var vBottom = vTop + SystemParameters.VirtualScreenHeight;
        return left + 80 > vLeft && left < vRight - 80 && top + 40 > vTop && top < vBottom - 40;
    }

    private void SaveState()
    {
        if (!_loaded) return;
        var bounds = WindowState == WindowState.Maximized ? RestoreBounds : new Rect(Left, Top, Width, Height);
        _settings.Left = bounds.Left;
        _settings.Top = bounds.Top;
        _settings.Width = bounds.Width;
        _settings.Height = bounds.Height;
        _settings.Maximized = WindowState == WindowState.Maximized;
        _settings.Theme = _dark ? "dark" : "light";
        _settings.ListView = _listView;
        _settings.WebListView = _webListView;
        _settings.SidebarVisible = _sidebarVisible;
        _settings.Module = _module == ModuleKind.Web ? "web" : "apps";
        _settingsStore.Save(_settings);
    }

    private static Button? FindButtonAncestor(DependencyObject? node)
    {
        while (node != null)
        {
            if (node is Button button) return button;
            node = VisualTreeHelper.GetParent(node);
        }
        return null;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
