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

        int actualVersion = res.AvatarVersion;
        _latestVersions[userId] = actualVersion;
        _memoryCache[(userId, actualVersion)] = image;
        if (actualVersion != version)
            _memoryCache[(userId, version)] = image;

        try
        {
            CleanupOldCacheFiles(userId, actualVersion);
            await File.WriteAllBytesAsync(GetCacheFilePath(userId, actualVersion), rawBytes);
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

        BitmapSource frame = ApplyExifOrientation(decoder.Frames[0]);

        int side = Math.Max(1, Math.Min(frame.PixelWidth, frame.PixelHeight));
        int x = Math.Max(0, (frame.PixelWidth - side) / 2);
        int y = Math.Max(0, (frame.PixelHeight - side) / 2);

        return EncodeAvatarToBase64(frame, new Int32Rect(x, y, side, side));
    }

    public static string EncodeAvatarToBase64(BitmapSource frame, Int32Rect cropRect)
    {
        int maxW = frame.PixelWidth;
        int maxH = frame.PixelHeight;

        int x = Math.Clamp(cropRect.X, 0, Math.Max(0, maxW - 1));
        int y = Math.Clamp(cropRect.Y, 0, Math.Max(0, maxH - 1));
        int w = Math.Clamp(cropRect.Width, 1, Math.Max(1, maxW - x));
        int h = Math.Clamp(cropRect.Height, 1, Math.Max(1, maxH - y));

        var safeRect = new Int32Rect(x, y, w, h);
        var cropped = new CroppedBitmap(frame, safeRect);

        double scaleX = (double)AvatarSize / safeRect.Width;
        double scaleY = (double)AvatarSize / safeRect.Height;
        var scaled = new TransformedBitmap(cropped, new ScaleTransform(scaleX, scaleY));
        scaled.Freeze();

        var encoder = new JpegBitmapEncoder { QualityLevel = JpegQuality };
        encoder.Frames.Add(BitmapFrame.Create(scaled));

        using var ms = new MemoryStream();
        encoder.Save(ms);
        return Convert.ToBase64String(ms.ToArray());
    }

    private static BitmapSource ApplyExifOrientation(BitmapFrame frame)
    {
        if (frame.Metadata is not BitmapMetadata metadata)
            return frame;

        const string orientationQuery = "System.Photo.Orientation";
        if (!metadata.ContainsQuery(orientationQuery))
            return frame;

        if (metadata.GetQuery(orientationQuery) is not ushort orientation)
            return frame;

        Transform? transform = orientation switch
        {
            3 => new RotateTransform(180),
            6 => new RotateTransform(90),
            8 => new RotateTransform(270),
            2 => new ScaleTransform(-1, 1),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup
            {
                Children = new TransformCollection { new RotateTransform(90), new ScaleTransform(-1, 1) }
            },
            7 => new TransformGroup
            {
                Children = new TransformCollection { new RotateTransform(270), new ScaleTransform(-1, 1) }
            },
            _ => null
        };

        if (transform == null)
            return frame;

        var transformed = new TransformedBitmap(frame, transform);
        transformed.Freeze();
        return transformed;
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
