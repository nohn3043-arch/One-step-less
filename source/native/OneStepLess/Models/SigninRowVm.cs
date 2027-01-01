using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using OneStepLess.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace OneStepLess.Models;

public sealed class SigninRowVm : INotifyPropertyChanged
{
    private readonly SigninService _signin;
    private bool _done;

    public SigninRowVm(SigninSite site, bool done, SigninService signin)
    {
        Site = site;
        _signin = signin;
        _done = done;
        _status = done ? "已完成" : "待签到";
        _statusBrush = done ? BrushFrom("#188038") : BrushFrom("#80868B");
    }

    public SigninSite Site { get; }
    public string Name => Site.Name;
    public string ActionText => "打开应用";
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

    private string? _detail;
    public string? Detail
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
        _signin.SetDone(Site.Id, done);
        Status = done ? "已完成" : "待签到";
        StatusBrush = done ? BrushFrom("#188038") : BrushFrom("#80868B");
        OnPropertyChanged(nameof(IsDone));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public static Brush BrushFrom(string color)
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
