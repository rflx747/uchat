using System;
using System.Diagnostics;
using System.IO;

namespace LumioWpf.Services;

public static class StorageService
{
    private static readonly string LumioBaseDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lumio");

    public static readonly string DownloadsDir = Path.Combine(LumioBaseDir, "Downloads");
    public static readonly string ImageCacheDir = Path.Combine(LumioBaseDir, "ImageCache");
    public static readonly string AvatarsDir = Path.Combine(LumioBaseDir, "Avatars");
    public static readonly string VoiceTempDir = Path.Combine(LumioBaseDir, "VoiceTemp");

    public static long GetDownloadsSizeBytes() =>
        GetDirectorySize(DownloadsDir);

    public static long GetCacheSizeBytes() =>
        GetDirectorySize(ImageCacheDir) + GetDirectorySize(AvatarsDir) + GetDirectorySize(VoiceTempDir);

    public static void OpenDownloadsFolder()
    {
        try
        {
            Directory.CreateDirectory(DownloadsDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = DownloadsDir,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    public static void ClearCache()
    {
        ClearDirectory(ImageCacheDir);
        ClearDirectory(AvatarsDir);
        ClearDirectory(VoiceTempDir);
    }

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "0 B";
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):0.##} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):0.##} GB";
    }

    private static long GetDirectorySize(string path)
    {
        if (!Directory.Exists(path))
            return 0;

        try
        {
            long size = 0;
            var dir = new DirectoryInfo(path);
            foreach (var fi in dir.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                try { size += fi.Length; } catch { }
            }
            return size;
        }
        catch
        {
            return 0;
        }
    }

    private static void ClearDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        try
        {
            var dir = new DirectoryInfo(path);
            foreach (var file in dir.EnumerateFiles())
            {
                try { file.Delete(); } catch { }
            }
            foreach (var sub in dir.EnumerateDirectories())
            {
                try { sub.Delete(true); } catch { }
            }
        }
        catch
        {
        }
    }
}