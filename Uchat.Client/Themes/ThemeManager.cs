using System;
using System.Collections;
using System.Windows;
using System.Windows.Media;
using LumioWpf.Services;
using Wpf.Ui.Appearance;

namespace LumioWpf.Themes;

public static class ThemeManager
{
    public static bool IsLight { get; private set; }
    public static bool IsCustom { get; private set; }
    public static Color CustomDarkColor { get; private set; } = Color.FromRgb(144, 13, 48);
    public static Color CustomLightColor { get; private set; } = Color.FromRgb(71, 125, 191);
    public static Color CustomColor => IsLight ? CustomLightColor : CustomDarkColor;

    private static ResourceDictionary? activeDictionary;

    public static void ApplyLoginTheme()
    {
        ApplyCore(light: false, customColor: null);
    }

    public static void Restore()
    {
        var settings = LocalSettings.Current;

        if (TryParseHexColor(settings.CustomDarkColor, out var dark))
            CustomDarkColor = dark;

        if (TryParseHexColor(settings.CustomLightColor, out var light))
            CustomLightColor = light;

        if (settings.UseCustomTheme)
        {
            ApplyCore(settings.IsLight, settings.IsLight ? CustomLightColor : CustomDarkColor);
            return;
        }

        ApplyCore(settings.IsLight, customColor: null);
    }

    public static void Toggle()
    {
        bool nextLight = !IsLight;

        if (IsCustom)
            ApplyCustom(CustomDarkColor, CustomLightColor, nextLight, save: true);
        else
            Apply(nextLight);
    }

    public static void Apply(bool light, bool save = true)
    {
        ApplyCore(light, customColor: null);
        if (save)
            SaveCurrent();
    }

    public static void ApplyCustom(Color darkColor, Color lightColor, bool light, bool save = true)
    {
        CustomDarkColor = darkColor;
        CustomLightColor = lightColor;

        ApplyCore(light, light ? lightColor : darkColor);
        if (save)
            SaveCurrent();
    }

    public static void PreviewCustom(Color color, bool light)
    {
        ApplyCore(light, color, isPreview: true);
    }

    public static void SaveCurrent()
    {
        var settings = LocalSettings.Current;
        settings.IsLight = IsLight;
        settings.UseCustomTheme = IsCustom;
        settings.CustomDarkColor = ToHex(CustomDarkColor);
        settings.CustomLightColor = ToHex(CustomLightColor);
        settings.Save();
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static bool TryParseHexColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        try
        {
            var converted = ColorConverter.ConvertFromString(hex.Trim());
            if (converted is Color c)
            {
                color = Color.FromRgb(c.R, c.G, c.B);
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    private static void ApplyCore(bool light, Color? customColor, bool isPreview = false)
    {
        var theme = light
            ? ApplicationTheme.Light
            : ApplicationTheme.Dark;

        if (!isPreview && activeDictionary != null && IsLight == light)
            ApplicationThemeManager.Apply(light ? ApplicationTheme.Dark : ApplicationTheme.Light);

        if (activeDictionary == null || IsLight != light || !isPreview)
            ApplicationThemeManager.Apply(theme);

        var file = light
            ? "LightTheme.xaml"
            : "DarkTheme.xaml";

        var baseDictionary = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/Themes/{file}",
                UriKind.Absolute)
        };

        ResourceDictionary dictionary = customColor is Color target
            ? BuildCustomDictionary(baseDictionary, target, light)
            : baseDictionary;


        var dictionaries = Application.Current.Resources.MergedDictionaries;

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

        Color accent;
        if (customColor.HasValue && dictionary["Color900D30"] is Color recoloredColor)
            accent = recoloredColor;
        else if (customColor.HasValue && dictionary["Brush900D30"] is SolidColorBrush recoloredBrush)
            accent = recoloredBrush.Color;
        else if (customColor is Color fallbackCustom)
            accent = fallbackCustom;
        else
            accent = light ? Color.FromRgb(71, 125, 191) : Color.FromRgb(144, 13, 48);

        ApplicationAccentColorManager.Apply(accent, theme);

        var focusBrush = new SolidColorBrush(accent);
        focusBrush.Freeze();

        var appRes = Application.Current.Resources;
        appRes["AccentFillColorDefaultBrush"] = focusBrush;
        appRes["SystemAccentColorPrimaryBrush"] = focusBrush;
        appRes["SystemAccentColorSecondaryBrush"] = focusBrush;
        appRes["SystemAccentColorTertiaryBrush"] = focusBrush;
        appRes["TextControlElevationBorderFocusedBrush"] = focusBrush;
        appRes["TextControlBorderBrushFocused"] = focusBrush;


        IsLight = light;
        IsCustom = customColor.HasValue;
    }

    private static ResourceDictionary BuildCustomDictionary(
        ResourceDictionary baseDict,
        Color targetColor,
        bool light)
    {
        var (targetHue, targetSat, targetLight) = ColorToHsl(targetColor);

        Color baseAccent = baseDict["Color900D30"] is Color acc
            ? acc
            : (light ? Color.FromRgb(71, 125, 191) : Color.FromRgb(144, 13, 48));

        var (_, baseAccentSat, baseAccentLight) = ColorToHsl(baseAccent);
        double deltaL = targetLight - baseAccentLight;

        double darkFade = Math.Clamp(targetLight / 0.25, 0.0, 1.0);
        double lightFade = Math.Clamp((1.0 - targetLight) / 0.20, 0.0, 1.0);
        double effectiveSat = targetSat * Math.Min(darkFade, lightFade);

        double rawSatFactor = baseAccentSat > 0.05 ? effectiveSat / baseAccentSat : 1.0;
        double accentSatFactor = Math.Clamp(rawSatFactor, 0.0, 1.25);
        double surfaceSatFactor = Math.Clamp(rawSatFactor, 0.0, 1.0);


        double brightHueDip = (targetHue >= 45.0 && targetHue <= 195.0) ? 0.07 : 0.0;

        var result = new ResourceDictionary();

        foreach (DictionaryEntry entry in baseDict)
        {
            string? key = entry.Key as string;

            if (key is "Color55BF76" or "Brush55BF76")
            {
                result[entry.Key] = entry.Value;
                continue;
            }

            bool isAccentKey = key is
                "Color900D30" or "Brush900D30" or
                "ColorB51640" or "BrushB51640" or
                "Color68091F" or "Brush68091F" or
                "ColorA51A40" or "BrushA51A40" or
                "ColorC72C50" or "BrushC72C50" or
                "ColorF04B70" or "BrushF04B70";

            if (entry.Value is Color c)
            {
                result[entry.Key] = Recolor(
                    c, targetHue, accentSatFactor, surfaceSatFactor, deltaL, brightHueDip, isAccentKey, light);
            }
            else if (entry.Value is SolidColorBrush brush)
            {
                var newBrush = new SolidColorBrush(
                    Recolor(brush.Color, targetHue, accentSatFactor, surfaceSatFactor, deltaL, brightHueDip, isAccentKey, light));
                newBrush.Freeze();
                result[entry.Key] = newBrush;
            }
            else
            {
                result[entry.Key] = entry.Value;
            }
        }

        return result;
    }

    private static Color Recolor(
        Color baseColor,
        double targetHue,
        double accentSatFactor,
        double surfaceSatFactor,
        double deltaL,
        double brightHueDip,
        bool isAccentKey,
        bool light)
    {
        var (_, baseS, baseL) = ColorToHsl(baseColor);
        if (baseS < 0.01)
            return baseColor;

        double newS;
        double newL;

        if (isAccentKey)
        {
            newS = Math.Clamp(baseS * accentSatFactor, 0.0, light ? 0.68 : 0.75);
            double maxL = (light ? 0.47 : 0.52) - brightHueDip;
            newL = Math.Clamp(baseL + deltaL * 0.65 - brightHueDip * 0.6, 0.14, maxL);
        }
        else if (baseL > 0.84 || baseL < 0.14)
        {
            newS = Math.Clamp(baseS * surfaceSatFactor, 0.0, light ? 0.35 : 0.55);
            newL = Math.Clamp(baseL + deltaL * 0.08, 0.04, 0.97);
        }
        else
        {
            newS = Math.Clamp(baseS * surfaceSatFactor, 0.0, light ? 0.42 : 0.60);
            newL = Math.Clamp(baseL + deltaL * 0.30, 0.10, 0.84);
        }

        return HslToColor(targetHue, newS, newL, baseColor.A);
    }

    public static (double H, double S, double L) ColorToHsl(Color c)
    {
        double r = c.R / 255.0;
        double g = c.G / 255.0;
        double b = c.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double l = (max + min) / 2.0;
        double h = 0.0;
        double s = 0.0;

        if (delta > 0.00001)
        {
            s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

            if (Math.Abs(max - r) < 0.00001)
                h = ((g - b) / delta) + (g < b ? 6.0 : 0.0);
            else if (Math.Abs(max - g) < 0.00001)
                h = ((b - r) / delta) + 2.0;
            else
                h = ((r - g) / delta) + 4.0;

            h *= 60.0;
        }

        return (h, s, l);
    }

    public static Color HslToColor(double h, double s, double l, byte a = 255)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        l = Math.Clamp(l, 0.0, 1.0);

        double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
        double m = l - c / 2.0;

        double r1, g1, b1;
        if (h < 60) { r1 = c; g1 = x; b1 = 0; }
        else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
        else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
        else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
        else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
        else { r1 = c; g1 = 0; b1 = x; }

        byte r = (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255);
        byte b = (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255);

        return Color.FromArgb(a, r, g, b);
    }
}
