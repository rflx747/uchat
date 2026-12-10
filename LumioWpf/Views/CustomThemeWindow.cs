using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LumioWpf.Views;

public sealed class CustomThemeWindow : Window
{
    public CustomThemeWindow()
    {
        Title = "Custom theme";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "Brush65303D");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Segoe UI");

        SetResourceReference(BackgroundProperty, "Brush381019");
        SetResourceReference(ForegroundProperty, "BrushFFF5F6");

        var root = new StackPanel
        {
            Margin = new Thickness(26)
        };

        root.Children.Add(new TextBlock
        {
            Text = "Make it yours",
            FontSize = 27,
            FontWeight = FontWeights.Light
        });

        root.Children.Add(new TextBlock
        {
            Text = "Choose your workspace color",
            Opacity = 0.75,
            Margin = new Thickness(0, 8, 0, 20)
        });

        var gradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };

        Color[] colors =
        {
            Colors.Red,
            Colors.Yellow,
            Colors.Lime,
            Colors.Cyan,
            Colors.Blue,
            Colors.Magenta
        };

        for (int i = 0; i < colors.Length; i++)
        {
            gradient.GradientStops.Add(
                new GradientStop(colors[i],
                    (double)i / (colors.Length - 1)));
        }

        var palette = new Canvas
        {
            Width = 280,
            Height = 280,
            Background = gradient,
            Cursor = Cursors.Cross,
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var marker = new Ellipse
        {
            Width = 16,
            Height = 16,
            Stroke = Brushes.White,
            StrokeThickness = 3,
            IsHitTestVisible = false
        };

        palette.Children.Add(marker);

        Canvas.SetLeft(marker, 132);
        Canvas.SetTop(marker, 132);

        palette.MouseMove += (_, e) =>
        {
            Point p = e.GetPosition(palette);

            Canvas.SetLeft(marker,
                System.Math.Clamp(p.X - 8, 0, 264));

            Canvas.SetTop(marker,
                System.Math.Clamp(p.Y - 8, 0, 264));
        };

        root.Children.Add(palette);

        root.Children.Add(new TextBlock
        {
            Text = "Custom colors are not available yet.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
            Margin = new Thickness(0, 18, 0, 14)
        });

        var close = new Button
        {
            Content = "Close",
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Right,
            Height = 36,
            Cursor = Cursors.Hand,
            IsCancel = true
        };

        close.SetResourceReference(
            Control.BackgroundProperty, "Brush900D30");

        close.Foreground = Brushes.White;

        close.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="Button">
                <Border x:Name="Surface"
                        Background="{TemplateBinding Background}"
                        CornerRadius="7">
                    <ContentPresenter HorizontalAlignment="Center"
                                      VerticalAlignment="Center"/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                        <Setter TargetName="Surface"
                                Property="Background"
                                Value="{DynamicResource Brush790B29}"/>
                    </Trigger>
                    <Trigger Property="IsPressed" Value="True">
                        <Setter TargetName="Surface"
                                Property="Opacity"
                                Value="0.85"/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
            """);

        close.Click += (_, _) => Close();

        root.Children.Add(close);

        Content = root;
    }
}