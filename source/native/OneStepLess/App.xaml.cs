using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using OneStepLess.Services;
using Application = System.Windows.Application;

namespace OneStepLess;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool created;
        _mutex = new Mutex(true, @"Local\OneStepLess.SingleInstance", out created);
        if (!created)
        {
            ActivateExistingInstance();
            Shutdown();
            return;
        }

        AppServices.Initialize();
        ThemeManager.Apply(AppServices.Settings.Load().Theme);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        StartShowSignalListener();
    }

    /// <summary>
    /// 监听第二个实例发来的显示请求。窗口 Hide 到托盘后 MainWindowHandle 为 0，
    /// 第二实例无法直接还原，只能由本实例自己弹出窗口。
    /// </summary>
    private void StartShowSignalListener()
    {
        try
        {
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OneStepLess.ShowRequest");
            var signal = _showSignal;
            var listener = new Thread(() =>
            {
                while (signal.WaitOne())
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (MainWindow is MainWindow mw) mw.ShowFromTray();
                    });
                }
            })
            { IsBackground = true };
            listener.Start();
        }
        catch
        {
            _showSignal = null;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { UpdateService.LaunchPendingInstaller(); } catch { }
        try
        {
            if (_mutex != null)
            {
                _mutex.ReleaseMutex();
                _mutex.Dispose();
            }
        }
        catch { }
        base.OnExit(e);
    }

    private static void ActivateExistingInstance()
    {
        // 先发显示请求：窗口隐藏到托盘时句柄为 0，下面按句柄找窗口会扑空，
        // 由运行中的实例收到信号后自己 Show + 前置。
        try
        {
            if (EventWaitHandle.TryOpenExisting(@"Local\OneStepLess.ShowRequest", out var signal))
            {
                signal.Set();
                signal.Dispose();
            }
        }
        catch { }

        // 兜底：窗口可见（句柄非 0）时直接还原前置。
        for (var i = 0; i < 12; i++)
        {
            try
            {
                var current = Process.GetCurrentProcess().Id;
                var existing = Process.GetProcessesByName("OneStepLess")
                    .FirstOrDefault(p => p.Id != current && p.MainWindowHandle != IntPtr.Zero);
                if (existing != null)
                {
                    ShowWindow(existing.MainWindowHandle, SwRestore);
                    SetForegroundWindow(existing.MainWindowHandle);
                    return;
                }
            }
            catch { }
            Thread.Sleep(200);
        }
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
