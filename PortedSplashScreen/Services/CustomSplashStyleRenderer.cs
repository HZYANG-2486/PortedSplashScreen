using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using PortedSplashScreen.Models;
using System.Runtime.InteropServices;

namespace PortedSplashScreen.Services;

/// <summary>样式渲染所需的运行时数据。</summary>
public sealed class CustomSplashRenderContext
{
    /// <summary>占位符取值，例如 SplashStatus、Version。</summary>
    public IReadOnlyDictionary<string, string?> Placeholders { get; init; } =
        new Dictionary<string, string?>();

    /// <summary>当前启动进度，0~1，用于进度条元素。</summary>
    public double Progress { get; init; }

    /// <summary>按 <see cref="CustomSplashElement.ImageKey"/> 提供静态图片；返回 null 视为缺图。</summary>
    public Func<string?, IImage?>? ImageResolver { get; init; }

    /// <summary>缺图时是否绘制占位块，设计器预览时建议开启。</summary>
    public bool ShowImagePlaceholders { get; init; } = true;

    /// <summary>
    /// 把图片控件绑定到动态媒体（GIF / 动态 WebP / 视频）。返回非 null 表示已接管绘制，
    /// 调用方负责随后释放该对象。元素为 null 时表示样式的背景图。
    /// </summary>
    public Func<Image, CustomSplashElement?, string?, IDisposable?>? MediaBinder { get; init; }

    /// <summary>收集渲染过程中创建的媒体播放器，便于统一释放。</summary>
    public IList<IDisposable>? MediaPlayers { get; init; }

    /// <summary>收集进度条填充控件，用于不重建界面地更新进度。</summary>
    public IList<ProgressBinding>? ProgressBindings { get; init; }

    /// <summary>收集文本控件，用于不重建界面地更新占位符。</summary>
    public IList<TextBinding>? TextBindings { get; init; }

    /// <summary>是否启用蒙版等元素的动画；设计器中关闭以避免反复重建时残留动画。</summary>
    public bool EnableAnimations { get; init; } = true;
}

/// <summary>进度条元素与它的填充控件。</summary>
public sealed class ProgressBinding
{
    public required CustomSplashElement Element { get; init; }

    public required Border Fill { get; init; }
}

/// <summary>文本元素与它的文本控件。</summary>
public sealed class TextBinding
{
    public required CustomSplashElement Element { get; init; }

    public required TextBlock Text { get; init; }
}

/// <summary>
/// 把 <see cref="CustomSplashStyle"/> 渲染为 Avalonia 控件树。预览与真正的启动画面共用这一实现，
/// 保证“设计器里看到的”和“启动时显示的”一致。
/// </summary>
public static class CustomSplashStyleRenderer
{
    /// <summary>渲染整张样式画布。</summary>
    public static Control Render(CustomSplashStyle style, CustomSplashRenderContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(style);
        context ??= new CustomSplashRenderContext();

        var canvas = new Canvas
        {
            Width = Math.Max(1, style.Width),
            Height = Math.Max(1, style.Height),
            ClipToBounds = true,
            Background = ParseBrush(style.BackgroundColor, Brushes.White)
        };

        var cornerRadius = Math.Max(0, style.CornerRadius);
        if (cornerRadius > 0.01)
        {
            canvas.Clip = new RectangleGeometry(new Rect(0, 0, canvas.Width, canvas.Height))
            {
                RadiusX = cornerRadius,
                RadiusY = cornerRadius
            };
        }

        if (!string.IsNullOrWhiteSpace(style.BackgroundImage))
        {
            var background = new Image
            {
                Width = canvas.Width,
                Height = canvas.Height,
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false
            };

            var player = context.MediaBinder?.Invoke(background, null, style.BackgroundImage);
            if (player != null)
            {
                context.MediaPlayers?.Add(player);
            }
            else
            {
                background.Source = context.ImageResolver?.Invoke(style.BackgroundImage);
            }

            Canvas.SetLeft(background, 0);
            Canvas.SetTop(background, 0);
            canvas.Children.Add(background);
        }

        foreach (var element in style.Elements.OrderBy(e => e.Layer))
        {
            var control = RenderElement(element, context);
            Canvas.SetLeft(control, element.X);
            Canvas.SetTop(control, element.Y);
            canvas.Children.Add(control);
        }

        return canvas;
    }

    /// <summary>渲染单个元素，设计器用它逐个摆放控件。</summary>
    public static Control RenderElement(CustomSplashElement element, CustomSplashRenderContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        context ??= new CustomSplashRenderContext();

        var baseControl = element.Kind switch
        {
            CustomSplashElement.KindImage => CreateImage(element, context),
            CustomSplashElement.KindShape => CreateShape(element),
            CustomSplashElement.KindProgress => CreateProgress(element, context),
            CustomSplashElement.KindMask => CreateMask(element, context),
            _ => CreateText(element, context)
        };

        var control = CustomSplashFeatureRenderer.Apply(baseControl, element);
        control.Width = Math.Max(0, element.Width);
        control.Height = Math.Max(0, element.Height);
        var opacity = CustomSplashFeatureRegistry.GetOpacity(element);
        control.Opacity = Math.Clamp(double.IsNaN(opacity) ? 1 : opacity, 0, 1);
        control.IsHitTestVisible = false;

        var rotation = CustomSplashFeatureRegistry.GetRotation(element);
        if (Math.Abs(rotation) > 0.01)
        {
            control.RenderTransform = new RotateTransform(rotation);
            control.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        }

        return control;
    }

    private static Control CreateText(CustomSplashElement element, CustomSplashRenderContext context)
    {
        var text = new TextBlock
        {
            Text = CustomSplashTextFormatter.ReplacePlaceholders(element.Text, context.Placeholders),
            FontSize = Math.Max(1, element.FontSize),
            FontWeight = ParseWeight(element.FontWeight),
            FontStyle = element.Italic ? FontStyle.Italic : FontStyle.Normal,
            Foreground = ParseBrush(element.Foreground, Brushes.Black),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (!string.IsNullOrWhiteSpace(element.FontFamily))
        {
            text.FontFamily = new FontFamily(element.FontFamily);
        }

        context.TextBindings?.Add(new TextBinding { Element = element, Text = text });
        return text;
    }

    private static Control CreateImage(CustomSplashElement element, CustomSplashRenderContext context)
    {
        // 平铺只对静态图片生效：动态媒体仍按普通填充播放，避免失去动画
        if (CustomSplashStyleValues.NormalizeStretch(element.Stretch) == "Tile")
        {
            var tiled = context.ImageResolver?.Invoke(element.ImageKey);
            if (tiled is IImageBrushSource brushSource)
            {
                return new Border
                {
                    Background = new ImageBrush(brushSource)
                    {
                        TileMode = TileMode.Tile,
                        Stretch = Stretch.None,
                        DestinationRect = new RelativeRect(0, 0, Math.Max(1, tiled.Size.Width),
                            Math.Max(1, tiled.Size.Height), RelativeUnit.Absolute)
                    }
                };
            }
        }

        var image = new Image { Stretch = ParseStretch(element.Stretch) };
        var player = context.MediaBinder?.Invoke(image, element, element.ImageKey);
        if (player != null)
        {
            context.MediaPlayers?.Add(player);
            return image;
        }

        var source = context.ImageResolver?.Invoke(element.ImageKey);
        if (source != null)
        {
            image.Source = source;
            return image;
        }

        if (!context.ShowImagePlaceholders)
        {
            return new Panel();
        }

        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(32, 128, 128, 128)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(96, 128, 128, 128)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(element.ImageKey) ? "图片" : element.ImageKey,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromArgb(160, 96, 96, 96)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private static Control CreateShape(CustomSplashElement element)
    {
        var brush = ParseBrush(element.Foreground, Brushes.Black);
        var shape = CustomSplashStyleValues.NormalizeShape(element.Shape);
        if (shape == "Ellipse")
        {
            return new Ellipse { Fill = brush };
        }

        var radius = Math.Max(0, CustomSplashFeatureRegistry.GetCornerRadius(element));
        return new Rectangle
        {
            Fill = brush,
            RadiusX = radius,
            RadiusY = radius
        };
    }

    private static Control CreateProgress(CustomSplashElement element, CustomSplashRenderContext context)
    {
        var fillWidth = CustomSplashStyleValues.ProgressFillWidth(
            Math.Max(0, element.Width),
            CustomSplashStyleValues.NormalizeProgress(context.Progress));

        var radius = Math.Max(0, CustomSplashFeatureRegistry.GetCornerRadius(element));
        var fill = new Border
        {
            Width = fillWidth,
            Height = Math.Max(0, element.Height),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = ParseBrush(element.Foreground, Brushes.DodgerBlue),
            CornerRadius = new CornerRadius(radius)
        };

        context.ProgressBindings?.Add(new ProgressBinding { Element = element, Fill = fill });

        return new Border
        {
            Background = ParseBrush(element.TrackColor, Brushes.LightGray),
            CornerRadius = new CornerRadius(radius),
            ClipToBounds = true,
            Child = fill
        };
    }

    /// <summary>渲染渐变蒙版，支持线性/径向与缓慢旋转的动态效果。</summary>
    private static Control CreateMask(CustomSplashElement element, CustomSplashRenderContext context)
    {
        // 图片蒙版：按亮度生成透明度，黑色区域显示蒙版颜色，白色区域透明
        if (!string.IsNullOrWhiteSpace(element.ImageKey))
        {
            var source = context.ImageResolver?.Invoke(element.ImageKey);
            var luminance = CreateLuminanceMask(source, element.MaskInvert);
            if (luminance != null)
            {
                var overlay = new Rectangle
                {
                    Fill = new SolidColorBrush(ParseColorBrush(element.Foreground,
                        Color.FromArgb(255, 0, 0, 0)))
                };
                overlay.OpacityMask = new ImageBrush(luminance) { Stretch = Stretch.UniformToFill };
                return overlay;
            }
        }

        var start = ParseColorBrush(element.Foreground, Color.FromArgb(255, 0, 0, 0));
        var end = ParseColorBrush(element.MaskEndColor, Color.FromArgb(0, 0, 0, 0));
        IBrush brush;
        if (CustomSplashStyleValues.NormalizeMask(element.MaskShape) == "Radial")
        {
            brush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(start, 0),
                    new GradientStop(end, 1)
                }
            };
        }
        else
        {
            var radians = element.MaskAngle * Math.PI / 180;
            var dx = Math.Cos(radians) / 2;
            var dy = Math.Sin(radians) / 2;
            brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5 - dx, 0.5 - dy, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5 + dx, 0.5 + dy, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(start, 0),
                    new GradientStop(end, 1)
                }
            };
        }

        var radius = Math.Max(0, CustomSplashFeatureRegistry.GetCornerRadius(element));
        var rectangle = new Rectangle
        {
            Fill = brush,
            RadiusX = radius,
            RadiusY = radius
        };

        if (!element.MaskAnimate || !context.EnableAnimations)
        {
            return rectangle;
        }

        // 旋转时让渐变层比元素更大，避免旋转过程中露出边角
        rectangle.Width = Math.Max(1, element.Width) * 1.6;
        rectangle.Height = Math.Max(1, element.Height) * 1.6;
        rectangle.HorizontalAlignment = HorizontalAlignment.Center;
        rectangle.VerticalAlignment = VerticalAlignment.Center;

        var host = new Border { ClipToBounds = true, Child = rectangle };
        var transform = new RotateTransform(0);
        rectangle.RenderTransform = transform;
        rectangle.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

        // 用 DispatcherTimer 推进角度：直接对 RotateTransform 运行动画会被
        // TransformAnimator 当作 Visual 强转而崩溃，这里改为逐帧更新变换。
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => transform.Angle = (transform.Angle + 1) % 360;
        timer.Start();
        context.MediaPlayers?.Add(new ActionDisposable(timer.Stop));

        return host;
    }

    /// <summary>把静态图片转换为亮度蒙版：黑色不透明、白色透明（可反转）。</summary>
    private static IImageBrushSource? CreateLuminanceMask(IImage? source, bool invert)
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

    private static Color ParseColorBrush(string? color, Color fallback) =>
        CustomSplashStyleValues.IsValidColor(color) ? Color.Parse(color!.Trim()) : fallback;

    private static IBrush ParseBrush(string? color, IBrush fallback)
    {
        if (!CustomSplashStyleValues.IsValidColor(color))
        {
            return fallback;
        }

        return new SolidColorBrush(Color.Parse(color!.Trim()));
    }

    private static FontWeight ParseWeight(string? weight) =>
        CustomSplashStyleValues.NormalizeWeight(weight) switch
        {
            "Light" => FontWeight.Light,
            "SemiBold" => FontWeight.SemiBold,
            "Bold" => FontWeight.Bold,
            "Black" => FontWeight.Black,
            _ => FontWeight.Normal
        };

    private static Stretch ParseStretch(string? stretch) =>
        CustomSplashStyleValues.NormalizeStretch(stretch) switch
        {
            "None" => Stretch.None,
            "Fill" => Stretch.Fill,
            "UniformToFill" => Stretch.UniformToFill,
            _ => Stretch.Uniform
        };
}

/// <summary>把委托包装成可释放对象，用于统一释放动画等资源。</summary>
internal sealed class ActionDisposable : IDisposable
{
    private readonly Action _action;
    private bool _disposed;

    public ActionDisposable(Action action) => _action = action;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _action();
    }
}
