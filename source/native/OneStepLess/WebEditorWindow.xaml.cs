using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OneStepLess.Models;
using OneStepLess.Services;

namespace OneStepLess;

public partial class WebEditorWindow : Window
{
    private readonly WebIconService _icons;
    private readonly WebSite? _original;
    private readonly string _id;
    private string? _pendingIcon;
    private bool _cleared;

    /// <summary>对话框返回的网页数据（Id 已确定，图标变更由调用方落盘）。</summary>
    public WebSite Site { get; private set; } = new();

    /// <summary>用户新选的图标文件路径；保存后由调用方写入 web-icons。</summary>
    public string? PendingIconPath => _pendingIcon;

    /// <summary>用户是否点了「清除」。</summary>
    public bool IconCleared => _cleared;

    public WebEditorWindow(WebSite? site, string id, WebIconService icons)
    {
        InitializeComponent();
        _icons = icons;
        _original = site;
        _id = id;

        SigninEnabledBox.IsChecked = true;
        if (site != null)
        {
            TitleText.Text = "编辑网页";
            NameBox.Text = site.Name;
            UrlBox.Text = site.Url;
            NoteBox.Text = site.Note ?? "";
            ScriptBox.Text = site.SigninScript ?? "";
            SigninEnabledBox.IsChecked = site.SigninEnabled;
            KeywordsBox.Text = site.SigninKeywords ?? "";
        }

        NameBox.TextChanged += (_, _) => UpdatePreview();
        UpdatePreview();

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void UpdatePreview()
    {
        ImageSource? image = null;
        if (!string.IsNullOrWhiteSpace(_pendingIcon) && File.Exists(_pendingIcon))
            image = LoadBitmap(_pendingIcon!);
        else if (!_cleared && _original != null)
            image = _icons.Get(_original);

        IconPreview.Source = image;
        IconPreview.Visibility = image != null ? Visibility.Visible : Visibility.Collapsed;
        IconLetter.Visibility = image != null ? Visibility.Collapsed : Visibility.Visible;

        var name = NameBox.Text.Trim();
        IconLetter.Text = name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]).ToString();
    }

    private void PickIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择卡片图标",
            Filter = "图片|*.png;*.ico;*.jpg;*.jpeg;*.webp|所有文件|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;

        if (LoadBitmap(dialog.FileName) == null)
        {
            IconHint.Text = "这个文件无法作为图标使用，换一张试试";
            return;
        }

        _pendingIcon = dialog.FileName;
        _cleared = false;
        UpdatePreview();
        IconHint.Text = "已选择，保存后生效";
    }

    private async void FetchIcon_Click(object sender, RoutedEventArgs e)
    {
        var url = NormalizeUrl(UrlBox.Text);
        if (url == null)
        {
            IconHint.Text = "请先填写有效的网址";
            return;
        }

        IconHint.Text = "正在抓取网站图标…";
        try
        {
            var path = await _icons.FetchFaviconAsync(url);
            if (path == null)
            {
                IconHint.Text = "没抓到图标（站点未提供或网络不通），可手动选择";
                return;
            }

            _pendingIcon = path;
            _cleared = false;
            UpdatePreview();
            IconHint.Text = "已抓取，保存后生效";
        }
        catch
        {
            IconHint.Text = "抓取失败，可手动选择图片";
        }
    }

    private void ClearIcon_Click(object sender, RoutedEventArgs e)
    {
        _pendingIcon = null;
        _cleared = true;
        UpdatePreview();
        IconHint.Text = "已清除，保存后显示首字母图标";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            HintText.Text = "请填写名称";
            NameBox.Focus();
            return;
        }

        var url = NormalizeUrl(UrlBox.Text);
        if (url == null)
        {
            HintText.Text = "网址无效，请填写 http / https 地址";
            UrlBox.Focus();
            return;
        }

        Site = new WebSite
        {
            Id = _original?.Id ?? _id,
            Name = name,
            Url = url,
            Note = string.IsNullOrWhiteSpace(NoteBox.Text) ? null : NoteBox.Text.Trim(),
            Icon = _original?.Icon,
            SigninScript = string.IsNullOrWhiteSpace(ScriptBox.Text) ? null : ScriptBox.Text.Trim(),
            SigninEnabled = SigninEnabledBox.IsChecked == true,
            SigninKeywords = string.IsNullOrWhiteSpace(KeywordsBox.Text) ? null : KeywordsBox.Text.Trim(),
            Enabled = true,
        };

        DialogResult = true;
    }

    private static string? NormalizeUrl(string raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return null;
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (string.IsNullOrWhiteSpace(uri.Host)) return null;
        return uri.AbsoluteUri;
    }

    private static ImageSource? LoadBitmap(string path)
    {
        try
        {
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
