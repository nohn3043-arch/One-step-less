using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OneStepLess.Models;
using OneStepLess.Services;

namespace OneStepLess;

public partial class WebSigninWindow : Window
{
    private readonly WebSigninService _state;
    private readonly List<WebSite> _sites;
    private readonly WebIconService _icons;
    private readonly ObservableCollection<WebSigninRowVm> _rows = new();
    private readonly List<WebViewWindow> _leftoverWorkers = new();
    private bool _running;

    /// <summary>在「签到设置」里增删过网页或改过签到开关：关闭后由主窗口落盘。</summary>
    public bool SitesChanged { get; private set; }

    /// <summary>sites 是主窗口的完整网页清单（同一个 List），设置弹窗会直接往里增删。</summary>
    public WebSigninWindow(List<WebSite> sites, WebSigninService state, WebIconService icons)
    {
        InitializeComponent();
        _state = state;
        _icons = icons;
        _sites = sites;
        Rows.ItemsSource = _rows;
        Reload();
        Closed += (_, _) => CloseLeftoverWorkers();
    }

    /// <summary>单站签到失败时保留的可见窗口，关闭签到窗口时一并收掉。</summary>
    private void CloseLeftoverWorkers()
    {
        foreach (var worker in _leftoverWorkers)
        {
            try { worker.Close(); } catch { }
        }
        _leftoverWorkers.Clear();
    }

    // 只列有签到福利的站（很多 AI 站没有签到），增删走标题旁的齿轮
    private void Reload()
    {
        var done = _state.LoadToday();
        _rows.Clear();
        foreach (var site in _sites.Where(s => s.SigninEnabled))
            _rows.Add(new WebSigninRowVm(site, done.Contains(site.Id), _state));
        UpdateHint();
    }

    private static string EmptyHint => "还没有参与签到的网页，点标题旁的齿轮添加或加入";

    private void UpdateHint()
    {
        HintText.Text = _rows.Count == 0
            ? EmptyHint
            : _rows.Count + " 个有签到的网页，今日已完成 " + _rows.Count(r => r.IsDone) + " 个";
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        // 一键签到跑着的时候不动清单；也等正在签到的那一行跑完，免得它往已被移除的行上回报结果
        if (_running || _rows.Any(row => row.IsBusy)) return;

        var dialog = new WebSigninSettingsWindow(_sites, _icons) { Owner = this };
        dialog.ShowDialog();
        if (!dialog.Changed) return;

        SitesChanged = true;
        Reload();
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not WebSigninRowVm row) return;

        var window = new WebViewWindow(row.Site.Url, browser: true, title: row.Site.Name) { Owner = this };
        window.Show();
        row.Detail = "已打开，登录后回来点「签到」";
    }

    private async void Sign_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        if (sender is not Button button || button.DataContext is not WebSigninRowVm row) return;

        await RunOneAsync(row, keepOnFailure: true);
        UpdateHint();
    }

    private async Task<bool> RunOneAsync(WebSigninRowVm row, bool keepOnFailure)
    {
        if (row.IsBusy) return false;

        row.IsBusy = true;
        row.Detail = "正在打开签到页…";
        WebViewWindow? worker = null;
        try
        {
            // 可见窗口里跑脚本，cookie 与「打开」共用同一个 WebView2 数据目录
            worker = new WebViewWindow(row.Site.Url, worker: true, title: row.Site.Name) { Owner = this };
            worker.Show();
            var result = await worker.RunSigninAsync(row.Site.Url, row.Site.SigninScript, row.Site.SigninKeywords);
            if (result.Ok)
            {
                row.Detail = result.Msg;
                row.SetDone(true);
                return true;
            }

            // 页面没加载出来时没有人工接管的必要；其余失败保留窗口，用户可关广告 / 登录 / 手动点签到
            if (keepOnFailure && result.Msg != "页面加载失败或超时")
            {
                row.Detail = result.Msg + "；窗口已保留，可手动完成";
                _leftoverWorkers.Add(worker);
                worker = null;
            }
            else
            {
                row.Detail = result.Msg;
            }
            return false;
        }
        catch (Exception ex)
        {
            row.Detail = ex.Message;
            return false;
        }
        finally
        {
            row.IsBusy = false;
            try { worker?.Close(); } catch { }
        }
    }

    private async void OneClick_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        _running = true;
        OneClickBtn.IsEnabled = false;
        CloseLeftoverWorkers();
        try
        {
            var pending = _rows.Where(row => !row.IsDone).ToList();
            if (pending.Count == 0)
            {
                HintText.Text = _rows.Count == 0 ? EmptyHint : "今天的网页签到都已完成";
                return;
            }

            var ok = 0;
            foreach (var row in pending)
            {
                if (await RunOneAsync(row, keepOnFailure: false)) ok++;
                await Task.Delay(700);
            }

            HintText.Text = "完成 " + ok + "/" + pending.Count + "；未成功的点「打开」登录后再试";
        }
        finally
        {
            _running = false;
            OneClickBtn.IsEnabled = true;
        }
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox check && check.DataContext is WebSigninRowVm row)
        {
            row.SetDone(check.IsChecked == true);
            UpdateHint();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Titlebar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }
}
