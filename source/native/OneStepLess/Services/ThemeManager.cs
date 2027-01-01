using System.Windows;
using Application = System.Windows.Application;

namespace OneStepLess.Services;

public static class ThemeManager
{
    public static bool IsDark { get; private set; }

    public static void Apply(string theme)
    {
        var dark = string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase);
        IsDark = dark;
        var uri = new Uri(dark
            ? "pack://application:,,,/Themes/Dark.xaml"
            : "pack://application:,,,/Themes/Light.xaml");

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        if (dictionaries.Count == 0)
            dictionaries.Add(new ResourceDictionary { Source = uri });
        else
            dictionaries[0] = new ResourceDictionary { Source = uri };
    }
}
