using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OneStepLess.Models;

namespace OneStepLess;

public partial class PersonalizationWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onChanged;
    private bool _loading = true;

    private static readonly (string Name, string Hex)[] AccentPresets =
    {
        ("默认蓝", "#1A73E8"),
        ("紫", "#7C4DFF"),
        ("绿", "#34A853"),
        ("橙", "#F9AB00"),
        ("红", "#D93025"),
        ("粉", "#E91E63"),
        ("青", "#00ACC1"),
    };

    private static readonly (string Name, string Hex)[] IconPresets =
    {
        ("白", "#FFFFFF"),
        ("浅灰", "#F1F3F4"),
        ("米色", "#FDF6E3"),
        ("浅蓝", "#E8F0FE"),
        ("浅绿", "#E6F4EA"),
        ("浅粉", "#FCE8E6"),
        ("浅紫", "#F3E8FD"),
    };

    private static readonly (string Name, string Hex)[] CardPresets =
    {
        ("纯白", "#FFFFFF"),
        ("浅灰", "#F1F3F4"),
        ("米色", "#FDF6E3"),
        ("浅蓝", "#E8F0FE"),
        ("浅绿", "#E6F4EA"),
        ("浅粉", "#FCE8E6"),
        ("浅紫", "#F3E8FD"),
    };

    public PersonalizationWindow(AppSettings settings, Action onChanged)
    {
        InitializeComponent();
        _settings = settings;
        _onChanged = onChanged;

        BuildSwatches(AccentPanel, AccentPresets, _settings.AccentColor,
            hex => { _settings.AccentColor = hex; _onChanged(); });
        BuildSwatches(IconPanel, IconPresets, _settings.IconBgColor,
            hex => { _settings.IconBgColor = hex; _onChanged(); }, defaultIsCustom: true);
        BuildSwatches(CardPanel, CardPresets, _settings.CardBgColor,
            hex => { _settings.CardBgColor = hex; _onChanged(); });

        BgCombo.Items.Add(new ComboBoxItem { Content = "插画背景", Tag = "bg-main.png" });
        BgCombo.Items.Add(new ComboBoxItem { Content = "原背景", Tag = "bg.png" });
        BgCombo.Items.Add(new ComboBoxItem { Content = "无背景", Tag = "none" });

        var spec = string.IsNullOrWhiteSpace(_settings.BackgroundImage)
            ? "bg-main.png"
            : _settings.BackgroundImage;
        SelectBgItem(spec);

        BlurSlider.Value = Math.Clamp(_settings.BackgroundBlur, 0, 40);
        OpacitySlider.Value = Math.Clamp(_settings.BackgroundOpacity, 0.2, 1);
        BlurValue.Text = ((int)BlurSlider.Value).ToString("0");
        OpacityValue.Text = OpacitySlider.Value.ToString("0.00");

        FitCombo.Items.Add(new ComboBoxItem { Content = "填充裁剪（默认）", Tag = "fill" });
        FitCombo.Items.Add(new ComboBoxItem { Content = "完整显示", Tag = "uniform" });
        FitCombo.Items.Add(new ComboBoxItem { Content = "拉伸", Tag = "stretch" });
        var fit = string.IsNullOrWhiteSpace(_settings.BackgroundFit) ? "fill" : _settings.BackgroundFit;
        FitCombo.SelectedIndex = fit == "uniform" ? 1 : fit == "stretch" ? 2 : 0;

        _loading = false;
    }

    private void BuildSwatches(Panel panel, (string Name, string Hex)[] presets,
        string? currentHex, Action<string?> apply, bool defaultIsCustom = false)
    {
        // "默认"色块：hex 为 null 表示回到主题默认
        var defaultSwatch = MakeSwatch("默认", null, panel, apply,
            defaultIsCustom ? Colors.White : ((Color)ColorConverter.ConvertFromString(AccentPresets[0].Hex)));
        panel.Children.Add(defaultSwatch);

        foreach (var (name, hex) in presets)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            panel.Children.Add(MakeSwatch(name, hex, panel, apply, color));
        }

        // "自定义…"色块
        var custom = new Button
        {
            Content = "…",
            Style = (Style)FindResource("SwatchButton"),
            ToolTip = "自定义颜色",
            FontSize = 14,
            Foreground = (Brush)FindResource("TextDimBrush"),
            Tag = (string?)"custom",
        };
        custom.Click += (_, _) =>
        {
            var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var c = dlg.Color;
            var hexNow = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            apply(hexNow);
            MarkSelected(panel, custom);
        };
        panel.Children.Add(custom);

        var selected = panel.Children.OfType<Button>().FirstOrDefault(b =>
            b.Tag is string tag && !Equals(tag, "custom") &&
            string.Equals(tag, currentHex, StringComparison.OrdinalIgnoreCase));
        MarkSelected(panel, selected ?? defaultSwatch);
    }

    private Button MakeSwatch(string name, string? hex, Panel panel, Action<string?> apply, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var btn = new Button
        {
            Style = (Style)FindResource("SwatchButton"),
            Background = brush,
            ToolTip = name,
            Margin = new Thickness(0, 0, 10, 0),
            Tag = hex,
        };
        btn.Click += (_, _) =>
        {
            apply(hex);
            MarkSelected(panel, btn);
        };
        return btn;
    }

    private static void MarkSelected(Panel panel, Button selected)
    {
        var accent = (Brush)Application.Current.FindResource("AccentSolidBrush");
        foreach (var child in panel.Children.OfType<Button>())
        {
            child.BorderBrush = ReferenceEquals(child, selected)
                ? accent
                : Brushes.Transparent;
        }
    }

    private void SelectBgItem(string spec)
    {
        foreach (ComboBoxItem item in BgCombo.Items.OfType<ComboBoxItem>().ToList())
        {
            if (item.Tag as string == spec)
            {
                BgCombo.SelectedItem = item;
                return;
            }
        }

        // 自定义路径
        if (spec != "none")
        {
            var item = new ComboBoxItem { Content = "自定义图片", Tag = spec };
            BgCombo.Items.Add(item);
            BgCombo.SelectedItem = item;
        }
    }

    private void BgCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (BgCombo.SelectedItem is ComboBoxItem { Tag: string spec })
        {
            _settings.BackgroundImage = spec;
            _onChanged();
        }
    }

    private void BrowseBg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择背景图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;

        // 去掉旧的自定义项，换成本次选中的文件
        for (var i = BgCombo.Items.Count - 1; i >= 0; i--)
        {
            if (BgCombo.Items[i] is ComboBoxItem item
                && item.Tag is string tag
                && Path.IsPathRooted(tag))
            {
                BgCombo.Items.RemoveAt(i);
            }
        }

        _settings.BackgroundImage = dlg.FileName;
        SelectBgItem(dlg.FileName);
        _onChanged();
    }

    private void BlurSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.BackgroundBlur = e.NewValue;
        BlurValue.Text = ((int)e.NewValue).ToString("0");
        _onChanged();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.BackgroundOpacity = e.NewValue;
        OpacityValue.Text = e.NewValue.ToString("0.00");
        _onChanged();
    }

    private void FitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (FitCombo.SelectedItem is ComboBoxItem { Tag: string fit })
        {
            _settings.BackgroundFit = fit;
            _onChanged();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Titlebar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }
}
