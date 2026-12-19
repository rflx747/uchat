using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace LumioWpf.Services;

public sealed class LocalSettings
{
    private static readonly string RootPath = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "Lumio",
        "Users");

    private static LocalSettings? current;
    private static string? currentPath;

    private string? filePath;

    public static LocalSettings Current
    {
        get
        {
            var client = UchatClientService.Instance;

            if (client.CurrentUserId is not int userId)
            {
                current = null;
                currentPath = null;
                return new LocalSettings();
            }

            string host = string.IsNullOrWhiteSpace(client.Host)
                ? "default"
                : client.Host.Trim().ToLowerInvariant();

            string server = Convert.ToHexString(
                System.Text.Encoding.UTF8.GetBytes(host));

            string userIdStr = userId.ToString(
                System.Globalization.CultureInfo.InvariantCulture);

            string path = Path.Combine(
                RootPath,
                server,
                userIdStr,
                "settings.json");

            if (current == null || currentPath != path)
            {
                current = Load(path, server, userIdStr);
                currentPath = path;
            }

            return current;
        }
    }

    public bool IsLight { get; set; }
    public bool UseCustomTheme { get; set; }
    public string? CustomDarkColor { get; set; }
    public string? CustomLightColor { get; set; }

    public static event Action? WallpaperChanged;
    public static void NotifyWallpaperChanged() => WallpaperChanged?.Invoke();

    [JsonIgnore]
    public string? UserDirectory =>
        string.IsNullOrEmpty(filePath) ? null : Path.GetDirectoryName(filePath);

    public string? ChatWallpaperPath { get; set; }
    public double ChatWallpaperDimming { get; set; } = 0.35;

    public bool Messages { get; set; } = true;
    public bool Groups { get; set; } = true;
    public bool Sounds { get; set; } = true;
    public bool Events { get; set; } = true;
    public bool Tasks { get; set; } = true;
    public bool Preview { get; set; } = true;
    public bool Study { get; set; }
    public bool MutePersonal { get; set; } = true;
    public bool KeepCalendar { get; set; } = true;
    public bool KeepTasks { get; set; } = true;
    public bool AutoDownloadMedia { get; set; } = true;

    private static LocalSettings Load(string path, string server, string userIdStr)
    {
        LocalSettings settings = new();
        bool migrated = false;

        try
        {
            string sourcePath = path;

            if (!File.Exists(sourcePath) && Directory.Exists(RootPath))
            {
                var legacy = Directory
                    .EnumerateDirectories(RootPath, $"{server}_*")
                    .Select(dir => Path.Combine(dir, userIdStr, "settings.json"))
                    .Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();

                if (legacy != null)
                {
                    sourcePath = legacy;
                    migrated = true;
                }
            }

            if (File.Exists(sourcePath))
            {
                settings = JsonSerializer.Deserialize<LocalSettings>(
                    File.ReadAllText(sourcePath)) ?? new LocalSettings();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
        }

        settings.filePath = path;

        if (migrated)
            settings.Save();

        return settings;
    }

    public void Save()
    {
        if (string.IsNullOrEmpty(filePath))
            return;

        try
        {
            Directory.CreateDirectory(
                Path.GetDirectoryName(filePath)!);

            string tempPath = filePath + ".tmp";

            File.WriteAllText(
                tempPath,
                JsonSerializer.Serialize(
                    this,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }));

            File.Move(tempPath, filePath, true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
        }
    }
}
