using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>把蒙版特性转换为可应用到任意控件的画刷。</summary>
internal static class CustomSplashMaskRenderer
{
    /// <summary>创建蒙版画刷；返回 null 表示当前配置无法渲染（例如缺少图片）。</summary>
    public static IBrush? CreateFeatureBrush(ElementFeature feature, CustomSplashRenderContext context)
    {
        var mode = CustomSplashStyleValues.NormalizeFeatureMask(feature.Mode);

        if (mode == "Image")
        {
            var source = context.ImageResolver?.Invoke(feature.ImageKey);
            var luminance = CreateLuminanceMask(source, feature.Invert);
            return luminance == null
                ? null
                : new ImageBrush(luminance) { Stretch = Stretch.UniformToFill };
        }

        var start = ParseColor(feature.Color, Colors.White);
        var end = ParseColor(feature.EndColor, Colors.Transparent);
        if (mode == "Radial")
        {
            return new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(start, 0),
                    new GradientStop(end, 1)
                }
            };
        }

        var brush = new LinearGradientBrush
        {
            GradientStops =
            {
                new GradientStop(start, 0),
                new GradientStop(end, 1)
            }
        };

        var angle = feature.Angle;
        UpdateLinearPoints(brush, angle);

        if (feature.Animate && context.EnableAnimations && context.MediaPlayers != null)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            timer.Tick += (_, _) =>
            {
                angle = (angle + 1) % 360;
                UpdateLinearPoints(brush, angle);
            };
            timer.Start();
            context.MediaPlayers.Add(new ActionDisposable(timer.Stop));
        }

        return brush;
    }

    /// <summary>把静态图片转换为亮度蒙版：黑色不透明、白色透明（可反转）。</summary>
    public static IImageBrushSource? CreateLuminanceMask(IImage? source, bool invert)
    {
        if (source is not Bitmap bitmap)
        {
            return null;
        }

        var size = bitmap.PixelSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return null;
        }

        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, size.Width, size.Height),
                handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        for (var index = 0; index + 3 < buffer.Length; index += 4)
        {
            // 像素格式为 BGRA；保留原图透明度
            buffer[index + 3] = CustomSplashStyleValues.MaskAlphaFromBgra(
                buffer[index], buffer[index + 1], buffer[index + 2], buffer[index + 3], invert);
        }

        var writeable = new WriteableBitmap(size, new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using (var frame = writeable.Lock())
        {
            for (var y = 0; y < size.Height; y++)
            {
                Marshal.Copy(buffer, y * stride, IntPtr.Add(frame.Address, y * frame.RowBytes), stride);
            }
        }

        return writeable;
    }

    private static void UpdateLinearPoints(LinearGradientBrush brush, double angle)
    {
        var radians = angle * Math.PI / 180;
        var dx = Math.Cos(radians) / 2;
        var dy = Math.Sin(radians) / 2;
        brush.StartPoint = new RelativePoint(0.5 - dx, 0.5 - dy, RelativeUnit.Relative);
        brush.EndPoint = new RelativePoint(0.5 + dx, 0.5 + dy, RelativeUnit.Relative);
    }

    private static Color ParseColor(string? value, Color fallback) =>
        CustomSplashStyleValues.IsValidColor(value)
            ? Color.Parse(value!.Trim())
            : fallback;
}
