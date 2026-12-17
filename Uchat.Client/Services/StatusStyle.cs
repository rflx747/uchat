using System.Windows;
using System.Windows.Media;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public static class StatusStyle
{
    private static readonly Brush AwayBrush = CreateFrozen(Color.FromRgb(0xE6, 0xA8, 0x3C));
    private static readonly Brush DndBrush = CreateFrozen(Color.FromRgb(0xED, 0x42, 0x45));

    public static string Label(bool online, UserStatus status) =>
        online ? ProfileLabel(status) : "Offline";

    public static string ProfileLabel(UserStatus status) => status switch
    {
        UserStatus.Away => "Away",
        UserStatus.DoNotDisturb => "Do not disturb",
        UserStatus.Invisible => "Invisible",
        _ => "Online"
    };

    public static UserStatus Parse(string? label) => label switch
    {
        "Away" => UserStatus.Away,
        "Do not disturb" => UserStatus.DoNotDisturb,
        "Invisible" => UserStatus.Invisible,
        _ => UserStatus.Online
    };

    public static Brush DotBrush(bool online, UserStatus status)
    {
        if (!online)
            return FromResource("Brush65303D", Brushes.Gray);

        return status switch
        {
            UserStatus.Away => AwayBrush,
            UserStatus.DoNotDisturb => DndBrush,
            UserStatus.Invisible => FromResource("Brush65303D", Brushes.Gray),
            _ => FromResource("Brush55BF76", Brushes.MediumSeaGreen)
        };
    }

    public static Brush TextBrush(bool online, UserStatus status) =>
        online ? DotBrush(true, status) : FromResource("BrushC6A4AD", Brushes.Gray);

    private static Brush FromResource(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? fallback;

    private static Brush CreateFrozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
