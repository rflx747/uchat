using System;
using System.Collections.Generic;

namespace LumioWpf.Services;

public enum NotificationKind
{
    Message,
    Study
}

public sealed record NotificationEntry(DateTime Time, NotificationKind Kind, string Text);

public static class NotificationLog
{
    private const int Capacity = 100;

    private static readonly List<NotificationEntry> entries = new();

    public static event Action? Changed;

    public static IReadOnlyList<NotificationEntry> Entries => entries;

    public static void Add(NotificationKind kind, string text)
    {
        entries.Insert(0, new NotificationEntry(DateTime.Now, kind, text));

        if (entries.Count > Capacity)
            entries.RemoveRange(Capacity, entries.Count - Capacity);

        Changed?.Invoke();
    }
}
