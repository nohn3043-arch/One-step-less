using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OneStepLess.Models;
using OneStepLess.Services;
using Button = System.Windows.Controls.Button;

namespace OneStepLess;

public partial class SigninWindow : Window, INotifyPropertyChanged
{
    private readonly ConfigStore _config;
    private readonly SigninService _signin;
    private readonly ObservableCollection<SigninRowVm> _rows = new();
    private readonly List<AppEntry> _apps;

    private bool _manageMode;

    /// <summary>管理模式：行内显示「移除」按钮，隐藏「执行」与勾选框。</summary>
    public bool ManageMode
    {
        get => _manageMode;
        private set
        {
            if (_manageMode == value) return;
            _manageMode = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ManageMode)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NormalMode)));
        }
    }

    public bool NormalMode => !ManageMode;

    public event PropertyChangedEventHandler? PropertyChanged;

    public SigninWindow(ConfigStore config, SigninService signin)
    {
        InitializeComponent();
        _config = config;
        _signin = signin;
        _apps = config.Load();

        Rows.ItemsSource = _rows;
        RefreshRows();
        RefreshPicker();
    }

    private void RefreshRows()
    {
        var done = _signin.LoadToday();
        _rows.Clear();
        foreach (var site in _signin.Sites)
            _rows.Add(new SigninRowVm(site, done.Contains(site.Id), _signin));
    }

    private void RefreshPicker()
    {
        var used = _signin.Sites
            .Select(site => site.AppId ?? site.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var available = _apps
            .Where(app => !string.IsNullOrWhiteSpace(app.Name) && !string.IsNullOrWhiteSpace(app.Id))
            .Where(app => !used.Contains(app.Id))
            .OrderBy(app => app.Name, StringComparer.CurrentCulture)
            .ToList();

        AppPicker.ItemsSource = available;
        AppPicker.SelectedIndex = available.Count > 0 ? 0 : -1;
        AddButton.IsEnabled = available.Count > 0;
        PickerHint.Text = available.Count == 0 ? "所有已有应用都已在清单中" : "";
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (AppPicker.SelectedItem is not AppEntry app) return;

        if (!_signin.AddSite(app.Id, app.Name))
        {
            PickerHint.Text = "添加失败：" + app.Name + " 可能已在清单中";
            return;
        }

        RefreshRows();
        RefreshPicker();
        PickerHint.Text = "已添加：" + app.Name;
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not SigninRowVm row) return;
        if (row.IsBusy) return;

        row.IsBusy = true;
        row.Detail = "正在打开应用…";

        try
        {
            var app = _config.Load().FirstOrDefault(a => a.Id == row.Site.AppId);
            if (app == null)
            {
                row.Detail = "未找到对应桌面应用";
                return;
            }

            var launch = await AppLauncher.LaunchAsync(app);
            row.Detail = launch.Ok
                ? "已打开应用，完成后勾选右侧"
                : (launch.Error ?? "启动失败");
        }
        finally
        {
            row.IsBusy = false;
        }
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox check && check.DataContext is SigninRowVm row)
            row.SetDone(check.IsChecked == true);
    }

    private void Gear_Click(object sender, RoutedEventArgs e)
    {
        ManageMode = !ManageMode;

        Subtitle.Text = ManageMode
            ? "管理模式：点行内「移除」删除条目，底部可随时添加"
            : "签完勾选，次日自动重置";

        try
        {
            GearButton.Background = ManageMode
                ? (Brush)FindResource("HoverBrush")
                : Brushes.Transparent;
        }
        catch
        {
            // 主题资源缺失时只做文字提示
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not SigninRowVm row) return;

        if (!_signin.RemoveSite(row.Site.Id))
        {
            row.Detail = "移除失败，请稍后重试";
            return;
        }

        RefreshRows();
        RefreshPicker();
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
