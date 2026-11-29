using System;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace LumioWpf.Themes;

public static class ThemeManager
{
    public static bool IsLight { get; private set; }

    public static void Toggle()
    {
        Apply(!IsLight);
    }

    public static void Apply(bool light)
    {
        var theme = light
            ? ApplicationTheme.Light
            : ApplicationTheme.Dark;

        ApplicationThemeManager.Apply(theme);

        ApplicationAccentColorManager.Apply(
            light
                ? Color.FromRgb(71, 125, 191)
                : Color.FromRgb(144, 13, 48),
            theme);

        var dictionaries =
            Application.Current.Resources.MergedDictionaries;

        var file = light
            ? "LightTheme.xaml"
            : "DarkTheme.xaml";

        var dictionary = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/Themes/{file}",
                UriKind.Absolute)
        };

        for (int i = dictionaries.Count - 1; i >= 0; i--)
        {
            var source = dictionaries[i].Source?.OriginalString;

            if (source != null &&
                (source.EndsWith("DarkTheme.xaml") ||
                 source.EndsWith("LightTheme.xaml")))
            {
                dictionaries.RemoveAt(i);
            }
        }

        dictionaries.Add(dictionary);

        IsLight = light;
    }
}
