using System;
using System.Windows;
using System.Windows.Media;
using LumioWpf.Services;
using Wpf.Ui.Appearance;

namespace LumioWpf.Themes;

public static class ThemeManager
{
    public static bool IsLight { get; private set; }

    private static ResourceDictionary? activeDictionary;

    public static void ApplyLoginTheme()
    {
        ApplyCore(false);
    }

    public static void Restore()
    {
        ApplyCore(LocalSettings.Current.IsLight);
    }

    public static void Toggle()
    {
        Apply(!IsLight);
    }

    public static void Apply(bool light)
    {
        ApplyCore(light);
        SaveCurrent();
    }

    public static void SaveCurrent()
    {
        var settings = LocalSettings.Current;
        settings.IsLight = IsLight;
        settings.Save();
    }

    private static void ApplyCore(bool light)
    {
        var theme = light
            ? ApplicationTheme.Light
            : ApplicationTheme.Dark;

        if (activeDictionary == null || IsLight != light)
            ApplicationThemeManager.Apply(theme);

        var file = light
            ? "LightTheme.xaml"
            : "DarkTheme.xaml";

        var dictionary = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/Themes/{file}",
                UriKind.Absolute)
        };

        var dictionaries =
            Application.Current.Resources.MergedDictionaries;

        for (int i = dictionaries.Count - 1; i >= 0; i--)
        {
            var source = dictionaries[i].Source?.OriginalString;

            if (ReferenceEquals(dictionaries[i], activeDictionary) ||
                (source != null &&
                 (source.EndsWith("DarkTheme.xaml") ||
                  source.EndsWith("LightTheme.xaml"))))
            {
                dictionaries.RemoveAt(i);
            }
        }

        dictionaries.Add(dictionary);
        activeDictionary = dictionary;

        var accent = light
            ? Color.FromRgb(71, 125, 191)
            : Color.FromRgb(144, 13, 48);

        ApplicationAccentColorManager.Apply(accent, theme);

        IsLight = light;
    }
}