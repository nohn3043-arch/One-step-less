using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using OneStepLess.Services;

namespace OneStepLess.Models;

/// <summary>网页签到清单的一行。</summary>
public sealed class WebSigninRowVm : INotifyPropertyChanged
{
    private readonly WebSigninService _state;
    private bool _done;

    public WebSigninRowVm(WebSite site, bool done, WebSigninService state)
    {
        Site = site;
        _state = state;
        _done = done;
        _status = done ? "已完成" : "待签到";
        _statusBrush = BrushFrom(done ? "#188038" : "#80868B");
    }

    public WebSite Site { get; }
    public string Name => Site.Name;
    public string Host => Site.Host;
    public string ActionText => "签到";
    public bool IsDone => _done;

    private string _status;
    public string Status
    {
        get => _status;
        private set { _status = value; OnPropertyChanged(); }
    }

    private Brush _statusBrush;
    public Brush StatusBrush
    {
        get => _statusBrush;
        private set { _statusBrush = value; OnPropertyChanged(); }
    }

    private string _detail = "";
    public string Detail
    {
        get => _detail;
        set { _detail = value; OnPropertyChanged(); }
    }

    private bool _busy;
    public bool IsBusy
    {
        get => _busy;
        set
        {
            if (_busy == value) return;
            _busy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEnabled));
        }
    }

    public bool IsEnabled => !IsBusy;

    public void SetDone(bool done)
    {
        if (_done == done) return;
        _done = done;
        _state.SetDone(Site.Id, done);
        Status = done ? "已完成" : "待签到";
        StatusBrush = BrushFrom(done ? "#188038" : "#80868B");
        OnPropertyChanged(nameof(IsDone));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static Brush BrushFrom(string color)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(color);
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            return brush;
        }
        catch
        {
            return Brushes.Gray;
        }
    }
}
