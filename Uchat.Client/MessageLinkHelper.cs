using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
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
        if (d is not Emoji.Wpf.TextBlock emojiTb)
            return;

        string text = e.NewValue as string ?? string.Empty;
        emojiTb.Text = text;

        if (string.IsNullOrEmpty(text) || !UrlRegex.IsMatch(text))
            return;

        if (emojiTb.Inlines.Count > 0)
        {
            LinkifyInlines(emojiTb);
        }
        else
        {
            emojiTb.Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(() => LinkifyInlines(emojiTb)));
        }
    }

    private static void LinkifyInlines(Emoji.Wpf.TextBlock emojiTb)
    {
        var runsWithUrls = emojiTb.Inlines
            .OfType<Run>()
            .Where(r => !string.IsNullOrEmpty(r.Text) && UrlRegex.IsMatch(r.Text))
            .ToList();

        if (runsWithUrls.Count == 0)
            return;

        var linkBrush = ResolveLinkBrush(emojiTb.Foreground);

        foreach (var run in runsWithUrls)
        {
            string source = run.Text;
            int lastIndex = 0;

            foreach (Match match in UrlRegex.Matches(source))
            {
                if (match.Index > lastIndex)
                    emojiTb.Inlines.InsertBefore(run, new Run(source[lastIndex..match.Index]));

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

                    emojiTb.Inlines.InsertBefore(run, link);
                }
                else
                {
                    emojiTb.Inlines.InsertBefore(run, new Run(raw));
                }

                if (!string.IsNullOrEmpty(trailing))
                    emojiTb.Inlines.InsertBefore(run, new Run(trailing));

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < source.Length)
                emojiTb.Inlines.InsertBefore(run, new Run(source[lastIndex..]));

            emojiTb.Inlines.Remove(run);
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
