using System.Threading.Tasks;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace LumioWpf;

public partial class ChatWindow
{
    private readonly Dictionary<int, System.Windows.Media.Imaging.BitmapSource> _videoThumbCache = new();

    private static bool IsVideoFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        string ext = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
        return ext is ".mp4" or ".mov" or ".mkv" or ".avi" or ".webm" or ".wmv" or ".m4v";
    }

    private static string GetCachedDownloadPath(int messageId, string fileName)
    {
        string downloadsDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lumio",
            "Downloads");
        System.IO.Directory.CreateDirectory(downloadsDir);

        string safeName = System.IO.Path.GetFileName(fileName);
        return System.IO.Path.Combine(downloadsDir, $"{messageId}_{safeName}");
    }

    private async Task<System.Windows.Media.Imaging.BitmapSource?> LoadOrDownloadVideoThumbnailAsync(
        int chatId,
        int messageId,
        string fileName)
    {
        if (_videoThumbCache.TryGetValue(messageId, out var cached))
            return cached;

        string targetPath = GetCachedDownloadPath(messageId, fileName);

        if (!System.IO.File.Exists(targetPath))
        {
            var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
            if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
                return null;

            try
            {
                targetPath = GetCachedDownloadPath(messageId, res.FileName ?? fileName);
                string base64 = res.Base64Data;
                await Task.Run(() =>
                {
                    byte[] bytes = Convert.FromBase64String(base64);
                    System.IO.File.WriteAllBytes(targetPath, bytes);
                });
            }
            catch
            {
                return null;
            }
        }

        var thumb = await ExtractVideoThumbnailAsync(targetPath);
        if (thumb != null)
            _videoThumbCache[messageId] = thumb;

        return thumb;
    }

    private static Task<System.Windows.Media.Imaging.BitmapSource?> ExtractVideoThumbnailAsync(string filePath)
    {
        var tcs = new TaskCompletionSource<System.Windows.Media.Imaging.BitmapSource?>();
        var thread = new System.Threading.Thread(() =>
        {
            IShellItemImageFactory? factory = null;
            try
            {
                Guid iid = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                int hr = SHCreateItemFromParsingName(filePath, IntPtr.Zero, ref iid, out factory);
                if (hr != 0 || factory == null)
                {
                    tcs.TrySetResult(null);
                    return;
                }

                hr = factory.GetImage(new NativeSize { Width = 320, Height = 320 }, 0x09, out IntPtr hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    tcs.TrySetResult(null);
                    return;
                }

                try
                {
                    var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    tcs.TrySetResult(source);
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
            catch
            {
                tcs.TrySetResult(null);
            }
            finally
            {
                if (factory != null)
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(factory);
            }
        })
        {
            IsBackground = true
        };

        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [System.Runtime.InteropServices.PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr phbm);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        ref Guid riid,
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"
    };

    private const int MaxCachedImages = 20;
    private readonly Dictionary<int, System.Windows.Media.Imaging.BitmapImage> _imageCache = new();
    private readonly Queue<int> _imageCacheOrder = new();

    private void CacheImage(int messageId, System.Windows.Media.Imaging.BitmapImage bitmap)
    {
        if (_imageCache.ContainsKey(messageId))
            return;

        while (_imageCacheOrder.Count >= MaxCachedImages)
        {
            int oldestId = _imageCacheOrder.Dequeue();
            _imageCache.Remove(oldestId);
        }

        _imageCache[messageId] = bitmap;
        _imageCacheOrder.Enqueue(messageId);
    }

    private void RemoveCachedImage(int messageId)
    {
        if (messageId > 0)
            _imageCache.Remove(messageId);
    }

    private void ClearImageCache()
    {
        _imageCache.Clear();
        _imageCacheOrder.Clear();
    }

    private static bool IsImageFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        var ext = System.IO.Path.GetExtension(fileName);
        return !string.IsNullOrEmpty(ext) && ImageExtensions.Contains(ext);
    }

    private readonly System.Threading.SemaphoreSlim _inlineMediaGate = new(3);
    private readonly Dictionary<int, Task<System.Windows.Media.Imaging.BitmapImage?>> _loadingInlineImageTasks = new();

    private static string GetImageDiskCachePath(int messageId)
    {
        string dir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lumio",
            "ImageCache");
        System.IO.Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, $"{messageId}.cache");
    }

    private static System.Windows.Media.Imaging.BitmapImage DecodeFrozenBitmap(byte[] bytes, int? decodePixelWidth = null)
    {
        using var ms = new System.IO.MemoryStream(bytes);
        var bitmap = new System.Windows.Media.Imaging.BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        if (decodePixelWidth.HasValue)
            bitmap.DecodePixelWidth = decodePixelWidth.Value;
        bitmap.StreamSource = ms;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private async Task<System.Windows.Media.Imaging.BitmapImage?> LoadOrDownloadImageAsync(
        int chatId,
        int messageId,
        int? decodePixelWidth = 800)
    {
        string cachePath = GetImageDiskCachePath(messageId);
        System.Windows.Media.Imaging.BitmapImage? bitmap = null;

        if (System.IO.File.Exists(cachePath))
        {
            bitmap = await Task.Run(() =>
            {
                try
                {
                    byte[] diskBytes = System.IO.File.ReadAllBytes(cachePath);
                    return DecodeFrozenBitmap(diskBytes, decodePixelWidth);
                }
                catch
                {
                    return null;
                }
            });
        }

        if (bitmap == null)
        {
            var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
            if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
                return null;

            bitmap = await Task.Run(() =>
            {
                byte[] bytes = Convert.FromBase64String(res.Base64Data);
                try
                {
                    System.IO.File.WriteAllBytes(cachePath, bytes);
                }
                catch
                {
                }

                return DecodeFrozenBitmap(bytes, decodePixelWidth);
            });
        }

        if (bitmap != null && decodePixelWidth.HasValue)
            CacheImage(messageId, bitmap);

        return bitmap;
    }

    private readonly Dictionary<int, Task<System.Windows.Media.Imaging.BitmapSource?>> _loadingVideoThumbTasks = new();

    private async Task EnsureInlineImageLoadedAsync(ChatMessageItem message)
    {
        if (message.IsVideoAttachment)
        {
            await EnsureInlineVideoThumbnailLoadedAsync(message);
            return;
        }

        if (!message.IsImageAttachment || message.MessageId <= 0 || message.HasInlineImage)
            return;

        if (_imageCache.TryGetValue(message.MessageId, out var cached))
        {
            message.InlineImage = cached;
            message.InlineImageFailed = false;
            return;
        }

        if (selectedChat?.ChatId is not int chatId)
            return;

        message.IsImageLoading = true;
        message.InlineImageFailed = false;

        Task<System.Windows.Media.Imaging.BitmapImage?>? loadTask = null;

        await _inlineMediaGate.WaitAsync();
        try
        {
            if (selectedChat?.ChatId != chatId || message.HasInlineImage)
                return;

            if (!_loadingInlineImageTasks.TryGetValue(message.MessageId, out loadTask))
            {
                loadTask = LoadOrDownloadImageAsync(chatId, message.MessageId);
                _loadingInlineImageTasks[message.MessageId] = loadTask;
            }

            var bitmap = await loadTask;
            if (bitmap == null)
            {
                message.InlineImageFailed = true;
                return;
            }

            message.InlineImage = bitmap;
            message.InlineImageFailed = false;

            if (_isUserNearBottom && selectedChat?.ChatId == chatId)
                ScrollMessagesToEnd();
        }
        catch
        {
            message.InlineImageFailed = true;
        }
        finally
        {
            _inlineMediaGate.Release();
            message.IsImageLoading = false;
            if (loadTask != null && _loadingInlineImageTasks.TryGetValue(message.MessageId, out var current) && ReferenceEquals(current, loadTask))
                _loadingInlineImageTasks.Remove(message.MessageId);
        }
    }

    private async Task EnsureInlineVideoThumbnailLoadedAsync(ChatMessageItem message)
    {
        if (!message.IsVideoAttachment || message.MessageId <= 0 || message.HasInlineImage)
            return;

        if (_videoThumbCache.TryGetValue(message.MessageId, out var cached))
        {
            message.InlineImage = cached;
            message.InlineImageFailed = false;
            return;
        }

        if (selectedChat?.ChatId is not int chatId)
            return;

        message.IsImageLoading = true;
        message.InlineImageFailed = false;

        Task<System.Windows.Media.Imaging.BitmapSource?>? loadTask = null;

        await _inlineMediaGate.WaitAsync();
        try
        {
            if (selectedChat?.ChatId != chatId || message.HasInlineImage)
                return;

            if (!_loadingVideoThumbTasks.TryGetValue(message.MessageId, out loadTask))
            {
                loadTask = LoadOrDownloadVideoThumbnailAsync(chatId, message.MessageId, message.AttachmentName ?? "video.mp4");
                _loadingVideoThumbTasks[message.MessageId] = loadTask;
            }

            var thumb = await loadTask;
            if (thumb == null)
            {
                message.InlineImageFailed = true;
                return;
            }

            message.InlineImage = thumb;
            message.InlineImageFailed = false;

            if (_isUserNearBottom && selectedChat?.ChatId == chatId)
                ScrollMessagesToEnd();
        }
        catch
        {
            message.InlineImageFailed = true;
        }
        finally
        {
            _inlineMediaGate.Release();
            message.IsImageLoading = false;
            if (loadTask != null && _loadingVideoThumbTasks.TryGetValue(message.MessageId, out var current) && ReferenceEquals(current, loadTask))
                _loadingVideoThumbTasks.Remove(message.MessageId);
        }
    }

}
