using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OneStepLess.Models;
using OneStepLess.Services;

namespace OneStepLess;

/// <summary>Web-AI 的「网页设置」弹窗：管理主页卡片，可添加、编辑或彻底删除。改动直接写进传入的清单，由调用方落盘。</summary>
public partial class WebCardSettingsWindow : Window
{
    private readonly List<WebSite> _sites;
    private readonly WebIconService _icons;

    /// <summary>本次是否增删或编辑过网页卡片。</summary>
    public bool Changed { get; private set; }

    public WebCardSettingsWindow(List<WebSite> sites, WebIconService icons)
    {
        InitializeComponent();
        _sites = sites;
        _icons = icons;
        Refresh();
    }

    private void Refresh()
    {
        Rows.ItemsSource = _sites.ToList();
        EmptyText.Visibility = _sites.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not WebSite site) return;

        var dialog = new WebEditorWindow(site, site.Id, _icons) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var updated = dialog.Site;
        MainWindow.ApplyWebIconChange(_icons, updated, dialog);
        var index = _sites.FindIndex(item => item.Id == site.Id);
        if (index >= 0) _sites[index] = updated;
        else _sites.Add(updated);

        Changed = true;
        HintText.Text = "已保存「" + updated.Name + "」";
        Refresh();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not WebSite site) return;

        var result = MessageBox.Show(this, "确定删除「" + site.Name + "」吗？", "One Step Less",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _sites.RemoveAll(item => item.Id == site.Id);
        _icons.Clear(site.Id);
        Changed = true;
        HintText.Text = "已删除「" + site.Name + "」";
        Refresh();
    }

    private void AddNew_Click(object sender, RoutedEventArgs e)
    {
        var id = "web-" + Guid.NewGuid().ToString("N")[..8];
        var dialog = new WebEditorWindow(null, id, _icons) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var site = dialog.Site;
        MainWindow.ApplyWebIconChange(_icons, site, dialog);
        _sites.Add(site);

        Changed = true;
        HintText.Text = "已添加「" + site.Name + "」";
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
