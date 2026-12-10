using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumioWpf.Services;

public sealed class AvatarService
{
    private const int AvatarSize = 256;
    private const int JpegQuality = 85;

    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lumio",
        "Avatars");

    public static AvatarService Instance { get; } = new();

    private readonly ConcurrentDictionary<(int UserId, int Version), ImageSource> _memoryCache = new();
    private readonly ConcurrentDictionary<(int UserId, int Version), Task<ImageSource?>> _inFlight = new();
    private readonly ConcurrentDictionary<int, int> _latestVersions = new();

    public event Action<int>? AvatarChanged;

    private AvatarService()
    {
        Directory.CreateDirectory(CacheDir);

        UchatClientService.Instance.UserAvatarUpdated += dto =>
        {
            _latestVersions[dto.UserId] = dto.AvatarVersion;
            RemoveOldVersionsFromMemory(dto.UserId, dto.AvatarVersion);
            AvatarChanged?.Invoke(dto.UserId);
        };
    }

    public int GetKnownVersion(int userId, int fallbackVersion = 0)
    {
        if (userId == UchatClientService.Instance.CurrentUserId)
            return UchatClientService.Instance.CurrentAvatarVersion;

        if (_latestVersions.TryGetValue(userId, out var known))
            return known;

        if (fallbackVersion > 0)
            _latestVersions[userId] = fallbackVersion;

        return fallbackVersion;
    }

    public void UpdateKnownVersion(int userId, int version)
    {
        _latestVersions[userId] = version;
        RemoveOldVersionsFromMemory(userId, version);
    }

    public async Task<ImageSource?> GetAvatarAsync(int userId, int versionHint = 0)
    {
        if (userId <= 0)
            return null;

        int version = GetKnownVersion(userId, versionHint);
        if (version <= 0)
            return null;

        var key = (userId, version);
        if (_memoryCache.TryGetValue(key, out var cached))
            return cached;

        var task = _inFlight.GetOrAdd(key, _ => LoadOrFetchAsync(userId, version));
        try
        {
            return await task;
        }
        finally
        {
            _inFlight.TryRemove(key, out _);
        }
    }

    private async Task<ImageSource?> LoadOrFetchAsync(int userId, int version)
    {
        var diskPath = GetCacheFilePath(userId, version);
        if (File.Exists(diskPath))
        {
            try
            {
                var bytes = await File.ReadAllBytesAsync(diskPath);
                var img = DecodeFrozenImage(bytes);
                if (img is not null)
                {
                    _memoryCache[(userId, version)] = img;
                    return img;
                }
            }
            catch
            {
            }
        }

        var res = await UchatClientService.Instance.GetAvatarAsync(userId);
        if (!res.Success || res.AvatarVersion <= 0 || string.IsNullOrEmpty(res.Base64Data))
        {
            if (res.Success && res.AvatarVersion == 0)
                _latestVersions[userId] = 0;
            return null;
        }

        byte[] rawBytes;
        try
        {
            rawBytes = Convert.FromBase64String(res.Base64Data);
        }
        catch
        {
            return null;
        }

        var image = DecodeFrozenImage(rawBytes);
        if (image is null)
            return null;

        _latestVersions[userId] = res.AvatarVersion;
        _memoryCache[(userId, res.AvatarVersion)] = image;

        try
        {
            CleanupOldCacheFiles(userId, res.AvatarVersion);
            await File.WriteAllBytesAsync(GetCacheFilePath(userId, res.AvatarVersion), rawBytes);
        }
        catch
        {
        }

        return image;
    }

    public static string EncodeAvatarToBase64(string filePath)
    {
        var decoder = BitmapDecoder.Create(
            new Uri(filePath, UriKind.Absolute),
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        BitmapSource frame = decoder.Frames[0];

        int side = Math.Min(frame.PixelWidth, frame.PixelHeight);
        int x = (frame.PixelWidth - side) / 2;
        int y = (frame.PixelHeight - side) / 2;

        return EncodeAvatarToBase64(frame, new Int32Rect(x, y, side, side));
    }

    public static string EncodeAvatarToBase64(BitmapSource frame, Int32Rect cropRect)
    {
        var cropped = new CroppedBitmap(frame, cropRect);
        double scaleX = (double)AvatarSize / cropRect.Width;
        double scaleY = (double)AvatarSize / cropRect.Height;
        var scaled = new TransformedBitmap(cropped, new ScaleTransform(scaleX, scaleY));
        scaled.Freeze();

        var encoder = new JpegBitmapEncoder { QualityLevel = JpegQuality };
        encoder.Frames.Add(BitmapFrame.Create(scaled));

        using var ms = new MemoryStream();
        encoder.Save(ms);
        return Convert.ToBase64String(ms.ToArray());
    }

    private static ImageSource? DecodeFrozenImage(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private void RemoveOldVersionsFromMemory(int userId, int keepVersion)
    {
        foreach (var key in _memoryCache.Keys)
        {
            if (key.UserId == userId && key.Version != keepVersion)
                _memoryCache.TryRemove(key, out _);
        }
    }

    private static string GetCacheFilePath(int userId, int version) =>
        Path.Combine(CacheDir, $"{userId}_v{version}.jpg");

    private static void CleanupOldCacheFiles(int userId, int keepVersion)
    {
        if (!Directory.Exists(CacheDir))
            return;

        foreach (var file in Directory.EnumerateFiles(CacheDir, $"{userId}_v*.jpg"))
        {
            if (!file.EndsWith($"_v{keepVersion}.jpg", StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(file); } catch { }
            }
        }
    }
}
