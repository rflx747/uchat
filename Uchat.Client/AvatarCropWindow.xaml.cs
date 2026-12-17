using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using LumioWpf.Services;

namespace LumioWpf;

public partial class AvatarCropWindow : Window
{
    private const double ViewportSize = 260.0;

    private readonly BitmapSource _originalFrame;
    private readonly double _baseScale;

    private bool _isDragging;
    private Point _dragStartMouse;
    private double _dragStartLeft;
    private double _dragStartTop;

    public string EncodedBase64 { get; private set; } = string.Empty;
    public BitmapSource? PreviewImage { get; private set; }

    public AvatarCropWindow(string imagePath)
    {
        InitializeComponent();

        var decoder = BitmapDecoder.Create(
            new Uri(imagePath, UriKind.Absolute),
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        _originalFrame = decoder.Frames[0];
        SourceImage.Source = _originalFrame;

        int minSide = Math.Min(_originalFrame.PixelWidth, _originalFrame.PixelHeight);
        _baseScale = ViewportSize / minSide;

        ApplyLayout(zoom: 1.0, centerImage: true);
    }

    private double CurrentTotalScale => _baseScale * (ZoomSlider?.Value ?? 1.0);

    private void ApplyLayout(double zoom, bool centerImage = false)
    {
        if (SourceImage == null)
            return;

        double totalScale = _baseScale * zoom;
        double dispW = _originalFrame.PixelWidth * totalScale;
        double dispH = _originalFrame.PixelHeight * totalScale;

        SourceImage.Width = dispW;
        SourceImage.Height = dispH;

        if (centerImage)
        {
            Canvas.SetLeft(SourceImage, (ViewportSize - dispW) / 2.0);
            Canvas.SetTop(SourceImage, (ViewportSize - dispH) / 2.0);
        }
        else
        {
            ClampPosition(dispW, dispH);
        }
    }

    private void ClampPosition(double dispW, double dispH)
    {
        double left = Canvas.GetLeft(SourceImage);
        double top = Canvas.GetTop(SourceImage);

        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        double minLeft = Math.Min(0.0, ViewportSize - dispW);
        double minTop = Math.Min(0.0, ViewportSize - dispH);

        Canvas.SetLeft(SourceImage, Math.Clamp(left, minLeft, 0.0));
        Canvas.SetTop(SourceImage, Math.Clamp(top, minTop, 0.0));
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_originalFrame == null || SourceImage == null)
            return;

        double oldScale = _baseScale * e.OldValue;
        double newScale = _baseScale * e.NewValue;

        double oldLeft = Canvas.GetLeft(SourceImage);
        double oldTop = Canvas.GetTop(SourceImage);
        if (double.IsNaN(oldLeft)) oldLeft = 0;
        if (double.IsNaN(oldTop)) oldTop = 0;

        double center = ViewportSize / 2.0;
        double imgCenterX = (center - oldLeft) / oldScale;
        double imgCenterY = (center - oldTop) / oldScale;

        double dispW = _originalFrame.PixelWidth * newScale;
        double dispH = _originalFrame.PixelHeight * newScale;

        SourceImage.Width = dispW;
        SourceImage.Height = dispH;

        Canvas.SetLeft(SourceImage, center - imgCenterX * newScale);
        Canvas.SetTop(SourceImage, center - imgCenterY * newScale);

        ClampPosition(dispW, dispH);
    }

    private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        double step = e.Delta > 0 ? 0.15 : -0.15;
        ZoomSlider.Value = Math.Clamp(ZoomSlider.Value + step, ZoomSlider.Minimum, ZoomSlider.Maximum);
        e.Handled = true;
    }

    private void Viewport_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _dragStartMouse = e.GetPosition(ViewportGrid);
        _dragStartLeft = Canvas.GetLeft(SourceImage);
        _dragStartTop = Canvas.GetTop(SourceImage);
        if (double.IsNaN(_dragStartLeft)) _dragStartLeft = 0;
        if (double.IsNaN(_dragStartTop)) _dragStartTop = 0;
        ViewportGrid.CaptureMouse();
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging)
            return;

        Point current = e.GetPosition(ViewportGrid);
        Canvas.SetLeft(SourceImage, _dragStartLeft + (current.X - _dragStartMouse.X));
        Canvas.SetTop(SourceImage, _dragStartTop + (current.Y - _dragStartMouse.Y));

        double s = CurrentTotalScale;
        ClampPosition(_originalFrame.PixelWidth * s, _originalFrame.PixelHeight * s);
    }

    private void Viewport_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        ViewportGrid.ReleaseMouseCapture();
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        double s = CurrentTotalScale;
        double left = Canvas.GetLeft(SourceImage);
        double top = Canvas.GetTop(SourceImage);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        int cropX = (int)Math.Round(-left / s);
        int cropY = (int)Math.Round(-top / s);
        int cropSize = (int)Math.Round(ViewportSize / s);

        cropX = Math.Clamp(cropX, 0, Math.Max(0, _originalFrame.PixelWidth - 1));
        cropY = Math.Clamp(cropY, 0, Math.Max(0, _originalFrame.PixelHeight - 1));

        int cropW = Math.Clamp(cropSize, 1, _originalFrame.PixelWidth - cropX);
        int cropH = Math.Clamp(cropSize, 1, _originalFrame.PixelHeight - cropY);

        var rect = new Int32Rect(cropX, cropY, cropW, cropH);

        EncodedBase64 = AvatarService.EncodeAvatarToBase64(_originalFrame, rect);

        byte[] previewBytes = Convert.FromBase64String(EncodedBase64);
        using var ms = new MemoryStream(previewBytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        PreviewImage = bmp;

        DialogResult = true;
    }
}
