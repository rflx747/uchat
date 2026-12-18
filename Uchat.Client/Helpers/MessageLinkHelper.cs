using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumioWpf;

public static class MessageLinkHelper
{
    private static readonly Regex UrlRegex = new(
        @"(https?://[^\s<>""']+|www\.[^\s<>""']+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly SolidColorBrush DarkThemeLinkBrush = new(Color.FromRgb(0x8C, 0xC8, 0xFF));
    private static readonly SolidColorBrush LightThemeLinkBrush = new(Color.FromRgb(0x1D, 0x4E, 0xD8));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached(
            "Text",
            typeof(string),
            typeof(MessageLinkHelper),
            new PropertyMetadata(string.Empty, OnTextChanged));

    public static string GetText(DependencyObject obj) =>
        (string)obj.GetValue(TextProperty);

    public static void SetText(DependencyObject obj, string value) =>
        obj.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        string text = e.NewValue as string ?? string.Empty;

        if (d is Emoji.Wpf.RichTextBox emojiRtb)
        {
            ConfigureRichTextBox(emojiRtb, text);
            return;
        }

        if (d is not Emoji.Wpf.TextBlock emojiTb)
            return;

        emojiTb.Text = text;

        if (string.IsNullOrEmpty(text) || !UrlRegex.IsMatch(text))
            return;

        if (emojiTb.Inlines.Count > 0)
        {
            LinkifyInlines(emojiTb.Inlines, emojiTb.Foreground);
        }
        else
        {
            emojiTb.Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(() => LinkifyInlines(emojiTb.Inlines, emojiTb.Foreground)));
        }
    }

    private static void ConfigureRichTextBox(Emoji.Wpf.RichTextBox rtb, string text)
    {
        rtb.PreviewMouseWheel -= RichTextBox_PreviewMouseWheel;
        rtb.PreviewMouseWheel += RichTextBox_PreviewMouseWheel;

        try
        {
            rtb.Document ??= new FlowDocument();
            rtb.Text = text;
            rtb.Document.PagePadding = new Thickness(0);

            var blocks = rtb.Document.Blocks.ToList();
            foreach (var block in blocks)
            {
                if (block is Paragraph p)
                    p.Margin = new Thickness(0);
            }

            UpdateRichTextBoxWidth(rtb, text);

            if (!string.IsNullOrEmpty(text) && UrlRegex.IsMatch(text))
            {
                string snapshotText = text;
                rtb.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (rtb.Document == null || rtb.Text != snapshotText)
                        return;

                    var currentBlocks = rtb.Document.Blocks.OfType<Paragraph>().ToList();
                    foreach (var p in currentBlocks)
                    {
                        if (p.Inlines.OfType<Hyperlink>().Any())
                            continue;

                        LinkifyInlines(p.Inlines, rtb.Foreground);
                    }
                }));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"RichTextBox error: {ex}");
        }
    }

    private static void UpdateRichTextBoxWidth(Emoji.Wpf.RichTextBox rtb, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            rtb.Width = 0;
            return;
        }

        if (!rtb.IsLoaded)
        {
            rtb.Loaded -= OnRichTextBoxLoadedForWidth;
            rtb.Loaded += OnRichTextBoxLoadedForWidth;
            rtb.Tag = text;
            return;
        }

        double maxWidth = double.IsNaN(rtb.MaxWidth) || double.IsInfinity(rtb.MaxWidth)
            ? 310
            : rtb.MaxWidth;

        double pixelsPerDip = 1.0;
        try
        {
            if (PresentationSource.FromVisual(rtb) != null)
                pixelsPerDip = VisualTreeHelper.GetDpi(rtb).PixelsPerDip;
        }
        catch
        {
            pixelsPerDip = 1.0;
        }

        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            rtb.FlowDirection,
            new Typeface(rtb.FontFamily, rtb.FontStyle, rtb.FontWeight, rtb.FontStretch),
            rtb.FontSize,
            Brushes.White,
            pixelsPerDip)
        {
            MaxTextWidth = maxWidth
        };

        rtb.Width = Math.Min(maxWidth, Math.Ceiling(ft.WidthIncludingTrailingWhitespace) + 10);
    }

    private static void OnRichTextBoxLoadedForWidth(object sender, RoutedEventArgs e)
    {
        if (sender is not Emoji.Wpf.RichTextBox rtb)
            return;

        rtb.Loaded -= OnRichTextBoxLoadedForWidth;
        if (rtb.Tag is string text)
            UpdateRichTextBoxWidth(rtb, text);
    }

    private static void RichTextBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not UIElement element || e.Handled)
            return;

        e.Handled = true;
        var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        };

        if (VisualTreeHelper.GetParent(element) is UIElement parent)
            parent.RaiseEvent(args);
    }

    private static void LinkifyInlines(InlineCollection inlines, Brush? foreground)
    {
        var runsWithUrls = inlines
            .OfType<Run>()
            .Where(r => !string.IsNullOrEmpty(r.Text) && UrlRegex.IsMatch(r.Text))
            .ToList();

        if (runsWithUrls.Count == 0)
            return;

        var linkBrush = ResolveLinkBrush(foreground);

        foreach (var run in runsWithUrls)
        {
            string source = run.Text;
            int lastIndex = 0;

            foreach (Match match in UrlRegex.Matches(source))
            {
                if (match.Index > lastIndex)
                    inlines.InsertBefore(run, new Run(source[lastIndex..match.Index]));

                string raw = match.Value.TrimEnd('.', ',', ';', ')', ']', '!', '?');
                string trailing = match.Value[raw.Length..];

                string target = raw.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                    ? $"https://{raw}"
                    : raw;

                if (Uri.TryCreate(target, UriKind.Absolute, out var uri)
                    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    var link = new Hyperlink(new Run(raw))
                    {
                        NavigateUri = uri,
                        Foreground = linkBrush,
                        TextDecorations = TextDecorations.Underline,
                        Cursor = Cursors.Hand,
                        ToolTip = target
                    };

                    link.RequestNavigate += (_, args) =>
                    {
                        OpenUrl(args.Uri.AbsoluteUri);
                        args.Handled = true;
                    };

                    inlines.InsertBefore(run, link);
                }
                else
                {
                    inlines.InsertBefore(run, new Run(raw));
                }

                if (!string.IsNullOrEmpty(trailing))
                    inlines.InsertBefore(run, new Run(trailing));

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < source.Length)
                inlines.InsertBefore(run, new Run(source[lastIndex..]));

            inlines.Remove(run);
        }
    }

    private static Brush ResolveLinkBrush(Brush? foreground)
    {
        if (foreground is SolidColorBrush scb)
        {
            var c = scb.Color;
            double brightness = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            return brightness >= 140 ? DarkThemeLinkBrush : LightThemeLinkBrush;
        }

        return DarkThemeLinkBrush;
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}
