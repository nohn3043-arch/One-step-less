using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace OneStepLess.Models;

public sealed class AppCardVm : INotifyPropertyChanged
{
    public AppCardVm(AppEntry entry, bool running, ImageSource? icon)
    {
        Entry = entry;
        _isRunning = running;
        _icon = icon;
    }

    public AppEntry Entry { get; }
    public string Id => Entry.Id;
    public string Name => Entry.Name;

    /// <summary>卡片上展示的名字：优先显示名称（去厂商名），为空时回退到原名。</summary>
    public string NameDisplay
    {
        get
        {
            var display = (Entry.DisplayName ?? "").Trim();
            return display.Length > 0 ? display : Entry.Name;
        }
    }
    public string Note => string.IsNullOrWhiteSpace(Entry.Note) ? "" : Entry.Note;
    public string FallbackLetter
    {
        get
        {
            var name = (NameDisplay ?? "").Trim();
            return name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]).ToString();
        }
    }

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(ActionText));
        }
    }

    public string StatusText => IsRunning ? "运行中" : "未运行";
    public string ActionText => IsRunning ? "打开" : "启动";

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

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
