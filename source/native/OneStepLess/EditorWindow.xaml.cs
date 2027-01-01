using System.Windows;
using System.Windows.Input;
using OneStepLess.Models;
using OneStepLess.Services;
using Microsoft.Win32;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace OneStepLess;

public partial class EditorWindow : Window
{
    private readonly ConfigStore _config = AppServices.Config;
    private readonly IconService _icons = AppServices.Icons;
    private readonly AppEntry _entry;
    private readonly bool _isNew;
    private bool _loading = true;

    public EditorWindow(AppEntry? entry, string? prefillPath)
    {
        InitializeComponent();

        _isNew = entry == null;
        _entry = entry?.Clone() ?? new AppEntry
        {
            Id = Guid.NewGuid().ToString(),
            Type = "exe",
        };

        if (!string.IsNullOrWhiteSpace(prefillPath))
        {
            _entry.ExePath = prefillPath;
            if (string.IsNullOrWhiteSpace(_entry.Name))
                _entry.Name = Path.GetFileNameWithoutExtension(prefillPath);
            if (_entry.ProcNames.Count == 0)
                _entry.ProcNames.Add(Path.GetFileNameWithoutExtension(prefillPath));
        }

        TitleText.Text = _isNew ? "添加应用" : "编辑应用";
        DeleteBtn.Visibility = _isNew ? Visibility.Collapsed : Visibility.Visible;

        NameBox.Text = _entry.Name;
        DisplayBox.Text = _entry.DisplayName ?? "";
        TypeBox.SelectedValue = _entry.Type;
        PathBox.Text = _entry.ExePath ?? "";
        ArgsBox.Text = _entry.Args ?? "";
        AumidBox.Text = _entry.Aumid ?? "";
        UrlBox.Text = _entry.Url ?? "";
        ProcBox.Text = string.Join(", ", _entry.ProcNames);
        NoteBox.Text = _entry.Note ?? "";

        _loading = false;
        SyncTypeFields();
        UpdateIconPreview();
    }

    private void SyncTypeFields()
    {
        var type = TypeBox.SelectedValue as string ?? "exe";
        ExePanel.Visibility = type == "exe" ? Visibility.Visible : Visibility.Collapsed;
        ArgsPanel.Visibility = type == "exe" ? Visibility.Visible : Visibility.Collapsed;
        UwpPanel.Visibility = type == "uwp" ? Visibility.Visible : Visibility.Collapsed;
        WebPanel.Visibility = type == "web" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Type_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading) return;
        SyncTypeFields();
    }

    private void Name_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loading) return;
        var current = NameBox.Text.Trim();
        _entry.Name = current;
        UpdateIconPreview();
    }

    private void UpdateIconPreview()
    {
        _icons.ClearCache(_entry.Id);
        var icon = _icons.GetIcon(_entry);
        IconImage.Source = icon;
        IconImage.Visibility = icon != null ? Visibility.Visible : Visibility.Collapsed;
        IconFallback.Visibility = icon == null ? Visibility.Visible : Visibility.Collapsed;
        var name = (NameBox.Text ?? "").Trim();
        IconFallback.Text = name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]).ToString();
    }

    private void PickExe_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择应用程序",
            Filter = "应用程序|*.exe",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true) return;

        PathBox.Text = dialog.FileName;
        var baseName = Path.GetFileNameWithoutExtension(dialog.FileName);
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = baseName;
        if (string.IsNullOrWhiteSpace(ProcBox.Text)) ProcBox.Text = baseName;
        _entry.ExePath = dialog.FileName;
        UpdateIconPreview();
    }

    private void PickIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择图标图片",
            Filter = "图片|*.png;*.jpg;*.jpeg;*.ico",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true) return;

        var image = _icons.SetCustomIcon(_entry.Id, dialog.FileName);
        if (image == null)
        {
            MessageBox.Show(this, "无法读取该图片，请换一张 PNG/JPG/ICO。", "One Step Less",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        IconImage.Source = image;
        IconImage.Visibility = Visibility.Visible;
        IconFallback.Visibility = Visibility.Collapsed;
    }

    private void ClearIcon_Click(object sender, RoutedEventArgs e)
    {
        _icons.ClearCustomIcon(_entry.Id);
        UpdateIconPreview();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "名称不能为空。", "One Step Less", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var type = TypeBox.SelectedValue as string ?? "exe";
        var path = PathBox.Text.Trim();
        var aumid = AumidBox.Text.Trim();
        var url = UrlBox.Text.Trim();
        if (type == "exe" && path.Length == 0)
        {
            MessageBox.Show(this, "程序路径不能为空。", "One Step Less", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (type == "uwp" && aumid.Length == 0)
        {
            MessageBox.Show(this, "AUMID 不能为空。", "One Step Less", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (type == "web" && url.Length == 0)
        {
            MessageBox.Show(this, "网址不能为空。", "One Step Less", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var procNames = ProcBox.Text
            .Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();

        if (type == "exe" && procNames.Count == 0)
            procNames.Add(Path.GetFileNameWithoutExtension(path));

        _entry.Name = name;
        var display = DisplayBox.Text.Trim();
        _entry.DisplayName = display.Length == 0 || display == name ? null : display;
        _entry.Type = type;
        _entry.ExePath = path.Length == 0 ? null : path;
        _entry.Args = ArgsBox.Text.Trim();
        _entry.Aumid = aumid.Length == 0 ? null : aumid;
        _entry.Url = url.Length == 0 ? null : url;
        _entry.ProcNames = procNames;
        _entry.Note = NoteBox.Text.Trim();

        var apps = _config.Load();
        var index = apps.FindIndex(a => a.Id == _entry.Id);
        if (index >= 0) apps[index] = _entry;
        else apps.Add(_entry);
        try
        {
            _config.Save(apps);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存失败：" + ex.Message, "One Step Less",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
        Close();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(this, "确定删除「" + _entry.Name + "」吗？", "One Step Less",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        var apps = _config.Load();
        apps.RemoveAll(a => a.Id == _entry.Id);
        try
        {
            _config.Save(apps);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "删除失败：" + ex.Message, "One Step Less",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _icons.ClearCustomIcon(_entry.Id);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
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
