using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LumioWpf.Themes;

namespace LumioWpf.Views;

public partial class CustomThemeWindow : Window
{
    private static readonly string[] PresetHexes =
    [
        "#900D30", // Crimson
        "#3B82F6", // Ocean
        "#10B981", // Emerald
        "#8B5CF6", // Violet
        "#F59E0B", // Amber
        "#06B6D4", // Cyan
        "#6B7280"  // Graphite
    ];

    private readonly bool _originalIsLight;
    private readonly bool _originalIsCustom;
    private readonly Color _originalDarkColor;
    private readonly Color _originalLightColor;

    private Color _darkColor;
    private Color _lightColor;

    private double _hue;
    private double _sat = 0.85;
    private double _val = 0.75;
    private bool _selectedLight;

    private bool _draggingSv;
    private bool _draggingHue;
    private bool _suppressHexEvent;
    private bool _applied;
    private long _lastPreviewTick;

    public CustomThemeWindow()
    {
        InitializeComponent();

        _originalIsLight = ThemeManager.IsLight;
        _originalIsCustom = ThemeManager.IsCustom;
        _originalDarkColor = ThemeManager.CustomDarkColor;
        _originalLightColor = ThemeManager.CustomLightColor;

        _darkColor = _originalDarkColor;
        _lightColor = _originalLightColor;
        _selectedLight = _originalIsLight;

        BuildPresets();
        UpdateDots();
        LoadColorIntoPicker(_selectedLight ? _lightColor : _darkColor, triggerPreview: false);
        UpdateBaseButtons();

        Closing += (_, _) =>
        {
            if (!_applied)
                RevertTheme();
        };
    }

    private void BuildPresets()
    {
        foreach (string hex in PresetHexes)
        {
            if (!ThemeManager.TryParseHexColor(hex, out var color))
                continue;

            var btn = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(5, 0, 5, 0),
                Cursor = Cursors.Hand,
                ToolTip = hex,
                Background = new SolidColorBrush(color),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1.5)
            };

            btn.Template = CreatePresetTemplate();
            btn.Click += (_, _) => LoadColorIntoPicker(color, triggerPreview: true);
            PresetsPanel.Children.Add(btn);
        }
    }

    private static ControlTemplate CreatePresetTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        template.VisualTree = border;
        return template;
    }

    private void LoadColorIntoPicker(Color color, bool triggerPreview)
    {
        (_hue, _sat, _val) = ColorToHsv(color);
        if (_sat < 0.01) _val = Math.Max(_val, 0.35);

        StoreActiveColor(color);
        UpdatePickerVisuals();

        if (triggerPreview)
            ApplyPreview(force: true);
    }

    private void StoreActiveColor(Color color)
    {
        if (_selectedLight)
            _lightColor = color;
        else
            _darkColor = color;

        UpdateDots();
    }

    private void UpdateDots()
    {
        DarkBaseDot.Fill = new SolidColorBrush(_darkColor);
        LightBaseDot.Fill = new SolidColorBrush(_lightColor);
    }

    private void UpdatePickerVisuals()
    {
        var pureHue = HsvToColor(_hue, 1.0, 1.0);
        HueBaseRect.Fill = new SolidColorBrush(pureHue);

        double svW = SvCanvas.Width;
        double svH = SvCanvas.Height;
        Canvas.SetLeft(SvThumb, (_sat * svW) - (SvThumb.Width / 2.0));
        Canvas.SetTop(SvThumb, ((1.0 - _val) * svH) - (SvThumb.Height / 2.0));

        double hueW = HueBar.Width;
        Canvas.SetLeft(HueThumb, Math.Clamp((_hue / 360.0) * hueW - (HueThumb.Width / 2.0), 0, hueW - HueThumb.Width));

        var current = CurrentColor;
        ColorSwatch.Background = new SolidColorBrush(current);

        _suppressHexEvent = true;
        HexInput.Text = ThemeManager.ToHex(current);
        _suppressHexEvent = false;
    }

    private void UpdateBaseButtons()
    {
        DarkBaseButton.SetResourceReference(
            Border.BorderBrushProperty,
            !_selectedLight ? "Brush900D30" : "Brush65303D");

        LightBaseButton.SetResourceReference(
            Border.BorderBrushProperty,
            _selectedLight ? "Brush900D30" : "Brush65303D");
    }

    private Color CurrentColor => HsvToColor(_hue, _sat, _val);

    private void ApplyPreview(bool force = false)
    {
        long now = Environment.TickCount64;
        if (!force && now - _lastPreviewTick < 55)
            return;

        _lastPreviewTick = now;
        ThemeManager.PreviewCustom(_selectedLight ? _lightColor : _darkColor, _selectedLight);
    }

    private void RevertTheme()
    {
        if (_originalIsCustom)
            ThemeManager.ApplyCustom(_originalDarkColor, _originalLightColor, _originalIsLight, save: false);
        else
            ThemeManager.Apply(_originalIsLight, save: false);
    }

    private void DarkBase_Click(object sender, RoutedEventArgs e)
    {
        _selectedLight = false;
        UpdateBaseButtons();
        LoadColorIntoPicker(_darkColor, triggerPreview: true);
    }

    private void LightBase_Click(object sender, RoutedEventArgs e)
    {
        _selectedLight = true;
        UpdateBaseButtons();
        LoadColorIntoPicker(_lightColor, triggerPreview: true);
    }

    private void SvCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        SvCanvas.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSv)
            UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingSv) return;
        _draggingSv = false;
        SvCanvas.ReleaseMouseCapture();
        ApplyPreview(force: true);
    }

    private void UpdateSvFromPoint(Point p)
    {
        _sat = Math.Clamp(p.X / SvCanvas.Width, 0.0, 1.0);
        _val = Math.Clamp(1.0 - (p.Y / SvCanvas.Height), 0.0, 1.0);
        StoreActiveColor(CurrentColor);
        UpdatePickerVisuals();
        ApplyPreview();
    }

    private void HueBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        HueBar.CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueBar));
    }

    private void HueBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue)
            UpdateHueFromPoint(e.GetPosition(HueBar));
    }

    private void HueBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingHue) return;
        _draggingHue = false;
        HueBar.ReleaseMouseCapture();
        ApplyPreview(force: true);
    }

    private void UpdateHueFromPoint(Point p)
    {
        _hue = Math.Clamp(p.X / HueBar.Width, 0.0, 0.9999) * 360.0;
        StoreActiveColor(CurrentColor);
        UpdatePickerVisuals();
        ApplyPreview();
    }

    private void HexInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressHexEvent)
            return;

        string text = HexInput.Text.Trim();
        if (text.Length == 7 && text.StartsWith('#') && ThemeManager.TryParseHexColor(text, out var color))
        {
            (_hue, _sat, _val) = ColorToHsv(color);
            StoreActiveColor(color);
            var pureHue = HsvToColor(_hue, 1.0, 1.0);
            HueBaseRect.Fill = new SolidColorBrush(pureHue);
            Canvas.SetLeft(SvThumb, (_sat * SvCanvas.Width) - (SvThumb.Width / 2.0));
            Canvas.SetTop(SvThumb, ((1.0 - _val) * SvCanvas.Height) - (SvThumb.Height / 2.0));
            Canvas.SetLeft(HueThumb, Math.Clamp((_hue / 360.0) * HueBar.Width - (HueThumb.Width / 2.0), 0, HueBar.Width - HueThumb.Width));
            ColorSwatch.Background = new SolidColorBrush(color);
            ApplyPreview(force: true);
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        _applied = true;
        ThemeManager.ApplyCustom(_darkColor, _lightColor, _selectedLight, save: true);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _applied = false;
        RevertTheme();
        DialogResult = false;
    }

    private static (double H, double S, double V) ColorToHsv(Color c)
    {
        double r = c.R / 255.0;
        double g = c.G / 255.0;
        double b = c.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double h = 0.0;
        if (delta > 0.00001)
        {
            if (Math.Abs(max - r) < 0.00001)
                h = 60.0 * (((g - b) / delta) % 6.0);
            else if (Math.Abs(max - g) < 0.00001)
                h = 60.0 * (((b - r) / delta) + 2.0);
            else
                h = 60.0 * (((r - g) / delta) + 4.0);

            if (h < 0) h += 360.0;
        }

        double s = max <= 0.00001 ? 0.0 : delta / max;
        return (h, s, max);
    }

    private static Color HsvToColor(double h, double s, double v)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        v = Math.Clamp(v, 0.0, 1.0);

        double c = v * s;
        double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
        double m = v - c;

        double r1, g1, b1;
        if (h < 60) { r1 = c; g1 = x; b1 = 0; }
        else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
        else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
        else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
        else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
        else { r1 = c; g1 = 0; b1 = x; }

        return Color.FromRgb(
            (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255));
    }
}
