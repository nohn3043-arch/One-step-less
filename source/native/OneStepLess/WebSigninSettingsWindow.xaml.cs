using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OneStepLess.Models;
using OneStepLess.Services;

namespace OneStepLess;

/// <summary>「网页签到」的设置弹窗：增删参与签到的网页。改动直接写进传入的清单，由调用方决定何时落盘。</summary>
public partial class WebSigninSettingsWindow : Window
{
    private readonly List<WebSite> _sites;
    private readonly WebIconService _icons;

    /// <summary>本次是否增删过网页，或改过它们的签到开关。</summary>
    public bool Changed { get; private set; }

    public WebSigninSettingsWindow(List<WebSite> sites, WebIconService icons)
    {
        InitializeComponent();
        _sites = sites;
        _icons = icons;
        HintText.Text = "签到按钮文字、脚本：在主页的网页卡片上右键「编辑」修改";
        Refresh();
    }

    private void Refresh()
    {
        EnabledRows.ItemsSource = _sites.Where(site => site.SigninEnabled).ToList();
        DisabledRows.ItemsSource = _sites.Where(site => !site.SigninEnabled).ToList();

        EnabledEmptyText.Visibility = EnabledRows.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DisabledTitle.Visibility = DisabledRows.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Remove_Click(object sender, RoutedEventArgs e) => Toggle(sender, false);

    private void AddExisting_Click(object sender, RoutedEventArgs e) => Toggle(sender, true);

    /// <summary>把一个网页移出 / 加回签到清单。</summary>
    private void Toggle(object sender, bool participates)
    {
        if (sender is not Button button || button.DataContext is not WebSite site) return;

        site.SigninEnabled = participates;
        Changed = true;
        HintText.Text = "已把「" + site.Name + "」" + (participates ? "加入签到清单" : "移出签到清单");
        Refresh();
    }

    /// <summary>新建一个网页并加入清单；编辑器里默认勾选了参与签到。</summary>
    private void AddNew_Click(object sender, RoutedEventArgs e)
    {
        var id = "web-" + Guid.NewGuid().ToString("N")[..8];
        var dialog = new WebEditorWindow(null, id, _icons) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var site = dialog.Site;
        MainWindow.ApplyWebIconChange(_icons, site, dialog);
        _sites.Add(site);

        Changed = true;
        HintText.Text = site.SigninEnabled
            ? "已添加「" + site.Name + "」"
            : "已添加「" + site.Name + "」；它没勾选签到，要签到的话在下面点「加入」";
        Refresh();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = Changed;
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
