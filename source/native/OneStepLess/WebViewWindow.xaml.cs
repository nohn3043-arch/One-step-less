using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using OneStepLess.Services;
using MessageBox = System.Windows.MessageBox;

namespace OneStepLess;

public sealed record SigninResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("msg")] string Msg);

public partial class WebViewWindow : Window
{
    private readonly string _url;
    private readonly bool _worker;
    private TaskCompletionSource<bool>? _navigation;
    private Task? _initialization;

    public WebViewWindow(string url, bool worker = false, string? title = null, bool browser = false)
    {
        InitializeComponent();
        _url = url;
        _worker = worker;

        if (worker)
        {
            // 签到也用可见的完整窗口：站点弹广告/验证码时用户能直接关掉或接管操作
            Title = string.IsNullOrWhiteSpace(title) ? "签到窗口" : "签到 · " + title!;
            Width = 1120;
            Height = 780;
            MinWidth = 720;
            MinHeight = 520;
            ShowInTaskbar = false;
        }
        else if (browser)
        {
            Title = string.IsNullOrWhiteSpace(title) ? "网页" : title!;
            Width = 1180;
            Height = 800;
            MinWidth = 720;
            MinHeight = 520;
            ShowInTaskbar = true;
        }
        else
        {
            Title = string.IsNullOrWhiteSpace(title) ? "登录签到账号（登录后可直接关闭）" : title!;
        }

        Loaded += OnLoaded;
        Closed += (_, _) => Web.Dispose();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await EnsureInitializedAsync();
        if (!_worker)
            await NavigateAsync(_url);
    }

    private Task EnsureInitializedAsync()
        => _initialization ??= InitializeAsync();

    private async Task InitializeAsync()
    {
        try
        {
            var env = await WebViewEnvironment.GetAsync();
            await Web.EnsureCoreWebView2Async(env);
            Web.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                LoadingPanel.Visibility = Visibility.Collapsed;
                _navigation?.TrySetResult(args.IsSuccess);
            };
        }
        catch (Exception ex)
        {
            LoadingText.Text = "WebView2 初始化失败：" + ex.Message;
            if (!_worker)
                MessageBox.Show(this, "WebView2 初始化失败：\n" + ex.Message,
                    "One Step Less", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public async Task<bool> NavigateAsync(string url)
    {
        await EnsureInitializedAsync();
        if (Web.CoreWebView2 == null) return false;

        _navigation = new TaskCompletionSource<bool>();
        try
        {
            Web.Source = new Uri(url);
        }
        catch
        {
            return false;
        }
        var completed = await Task.WhenAny(_navigation.Task, Task.Delay(20000));
        return completed == _navigation.Task && _navigation.Task.Result;
    }

    /// <summary>点击页面上的关闭按钮，尽量关掉营销 / 广告弹窗；点到返回 true。</summary>
    private const string DismissScript = """
        (() => {
          const norm = s => (s || '').replace(/\s+/g, '');
          const inView = el => {
            const r = el.getBoundingClientRect();
            const s = getComputedStyle(el);
            return r.width > 1 && r.height > 1 && r.width <= 200 && r.height <= 200
              && r.bottom > 0 && r.right > 0 && r.top < innerHeight && r.left < innerWidth
              && s.visibility !== 'hidden' && s.display !== 'none' && Number(s.opacity) > 0;
          };
          const words = /^(关闭|关闭弹窗|关闭广告|我知道了|暂不需要|以后再说|下次再说|跳过|跳过广告|×|✕|✖|X|Close)$/i;
          const isClose = el => {
            const t = norm(el.innerText || el.textContent || '');
            if (t && t.length <= 6 && words.test(t)) return true;
            const a = (el.getAttribute('aria-label') || '') + ' ' + (el.getAttribute('title') || '');
            if (/(关闭|close)/i.test(a)) return true;
            const cls = typeof el.className === 'string' ? el.className : '';
            return /(^|[\s_-])(close|modal-close|popup-close|dialog-close|close-btn|closeBtn)([\s_-]|$)/i.test(cls);
          };
          const all = [...document.querySelectorAll('button, [role="button"], a, span, div, svg, i')]
            .filter(el => el !== document.body && inView(el) && isClose(el));
          // 只取最内层，避免点到外层容器
          const inner = all.filter(el => !all.some(o => o !== el && el.contains(o)));
          for (const el of inner) {
            try { el.click(); return true; } catch {}
          }
          return false;
        })()
        """;

    private async Task DismissPopupsAsync()
    {
        try
        {
            for (var i = 0; i < 3; i++)
            {
                var raw = await Web.CoreWebView2.ExecuteScriptAsync(DismissScript);
                if (raw != "true") break;
                await Task.Delay(350);
            }
        }
        catch
        {
            // 关弹窗只是尽力而为，失败继续执行签到脚本
        }
    }

    public async Task<SigninResult> RunSigninAsync(string url, string? script = null, string? keywords = null)
    {
        LoadingPanel.Visibility = Visibility.Visible;
        LoadingText.Text = "正在打开签到页…";
        if (!await NavigateAsync(url))
            return new SigninResult(false, "页面加载失败或超时");

        LoadingText.Text = "正在关闭弹窗并查找签到按钮…";
        await Task.Delay(2500);

        // 先尝试关广告弹窗，再找签到入口；第一次失败时再给页面一次机会（弹窗可能延迟出现）
        SigninResult last = new(false, "脚本执行失败");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await DismissPopupsAsync();
            await Task.Delay(500);

            try
            {
                var raw = await Web.CoreWebView2.ExecuteScriptAsync(
                    string.IsNullOrWhiteSpace(script) ? SigninService.BuildScript(keywords) : script!);
                if (!string.IsNullOrWhiteSpace(raw) && raw != "null")
                    last = JsonSerializer.Deserialize<SigninResult>(raw) ?? new SigninResult(false, "脚本返回为空");
            }
            catch (Exception ex)
            {
                last = new SigninResult(false, ex.Message);
            }

            if (last.Ok) return last;
            if (attempt == 0) await Task.Delay(1200);
        }

        return last;
    }
}
