using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace OneStepLess.Models;

/// <summary>Web-AI 卡片视图模型：字段名与卡片模板绑定保持一致。</summary>
public sealed class WebCardVm : INotifyPropertyChanged
{
    public WebCardVm(WebSite site, ImageSource? icon, bool signedToday)
    {
        Site = site;
        _icon = icon;
        _signedToday = signedToday;
    }

    public WebSite Site { get; }
    public string Id => Site.Id;
    public string NameDisplay => string.IsNullOrWhiteSpace(Site.Name) ? Site.Host : Site.Name;
    public string Note => string.IsNullOrWhiteSpace(Site.Note) ? "" : Site.Note!;
    public string Host => Site.Host;
    public string ActionText => "打开";

    public string FallbackLetter
    {
        get
        {
            var name = NameDisplay.Trim();
            return name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]).ToString();
        }
    }

    private ImageSource? _icon;
    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value)) return;
            _icon = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasIcon));
        }
    }

    public bool HasIcon => _icon != null;

    private bool _signedToday;
    public bool IsSignedToday
    {
        get => _signedToday;
        set
        {
            if (_signedToday == value) return;
            _signedToday = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SigninBadge));
        }
    }

    /// <summary>今日已签到时在卡片上显示的小角标，未签到时为空（模板里自动折叠）。</summary>
    public string SigninBadge => _signedToday ? "今日已签" : "";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
