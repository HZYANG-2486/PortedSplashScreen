using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>
/// 加载自定义样式引用的图片与媒体资源，并负责把 GIF / 动态 WebP / 视频绑定到渲染出的
/// <see cref="Image"/> 控件上。设置页预览与真实启动画面共用这一实现。
/// </summary>
public sealed class CustomSplashMediaSource : IDisposable
{
    private readonly Func<string?> _ffmpegPath;
    private readonly Func<bool> _useRenderThread;
    private readonly Dictionary<string, string?> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Bitmap?> _images = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public CustomSplashMediaSource(Func<string?> ffmpegPath, Func<bool> useRenderThread)
    {
        _ffmpegPath = ffmpegPath;
        _useRenderThread = useRenderThread;
    }

    /// <summary>收集样式引用的全部图片/媒体键。</summary>
    public static IEnumerable<string> CollectKeys(CustomSplashStyle style)
    {
        if (!string.IsNullOrWhiteSpace(style.BackgroundImage))
        {
            yield return style.BackgroundImage;
        }

        foreach (var element in style.Elements)
        {
            if (element.Kind is CustomSplashElement.KindImage or CustomSplashElement.KindMask &&
                !string.IsNullOrWhiteSpace(element.ImageKey))
            {
                yield return element.ImageKey;
            }

            foreach (var feature in element.Features)
            {
                if (feature != null &&
                    feature.Kind.Equals(CustomSplashFeatureKinds.Mask, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(feature.ImageKey))
                {
                    yield return feature.ImageKey;
                }
            }
        }
    }

    /// <summary>
    /// 同步预加载本地静态图片，保证启动窗口第一次绘制就能显示本地图片；
    /// 远程资源与视频/GIF 仍由 <see cref="PreloadAsync"/> 异步处理。
    /// </summary>
    public void PreloadLocal(CustomSplashStyle style)
    {
        if (_disposed)
        {
            return;
        }

        foreach (var key in CollectKeys(style).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (_paths.ContainsKey(key))
            {
                continue;
            }

            var path = StyleImageLoader.ResolveLocalPath(key);
            _paths[key] = path;
            if (path == null)
            {
                _images[key] = null;
                continue;
            }

            if (StyleMedia.IsAnimatedImageCandidate(path) || FfmpegProvider.IsVideoFile(path))
            {
                continue;
            }

            _images[key] = TryLoadBitmap(path);
        }
    }

    /// <summary>
    /// 预加载样式引用的资源。返回是否解析到了新内容，便于调用方在加载完成后重建一次场景。
    /// </summary>
    public async Task<bool> PreloadAsync(CustomSplashStyle style,
        CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        var changed = false;
        foreach (var key in CollectKeys(style).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (_paths.ContainsKey(key))
            {
                continue;
            }

            var path = await StyleImageLoader.ResolveLocalPathAsync(key, cancellationToken);
            if (_disposed)
            {
                return false;
            }

            _paths[key] = path;
            changed = true;

            if (path == null)
            {
                _images[key] = null;
                continue;
            }

            // 动画图片与视频交给播放器解码，不额外缓存静态位图
            if (StyleMedia.IsAnimatedImageCandidate(path) || FfmpegProvider.IsVideoFile(path))
            {
                continue;
            }

            _images[key] = TryLoadBitmap(path);
        }

        return changed;
    }

    /// <summary>提供静态图片；动态媒体返回 null，由 <see cref="BindMedia"/> 接管。</summary>
    public IImage? ResolveImage(string? key)
    {
        if (_disposed || string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return _images.TryGetValue(key, out var bitmap) ? bitmap : null;
    }

    /// <summary>
    /// 尝试把图片控件绑定到动态媒体。返回的播放器由调用方（场景）负责释放。
    /// </summary>
    /// <param name="target">要显示媒体的控件。</param>
    /// <param name="width">解码宽度（DIP，约等于像素）。</param>
    /// <param name="height">解码高度。</param>
    /// <param name="key">样式中的图片引用。</param>
    public IDisposable? BindMedia(Image target, double width, double height, string? key)
    {
        if (_disposed || string.IsNullOrWhiteSpace(key) ||
            !_paths.TryGetValue(key, out var path) || path == null)
        {
            return null;
        }

        if (FfmpegProvider.IsVideoFile(path))
        {
            var ffmpeg = FfmpegProvider.Resolve(_ffmpegPath());
            if (ffmpeg == null)
            {
                return null;
            }

            return VideoSplashPlayer.TryCreate(target, path, ffmpeg,
                Math.Max(1, (int)Math.Round(width)), Math.Max(1, (int)Math.Round(height)),
                _useRenderThread());
        }

        if (!StyleMedia.IsAnimatedImageCandidate(path))
        {
            return null;
        }

        var player = AnimatedImagePlayer.TryCreate(target, path, _useRenderThread());
        if (player != null)
        {
            return player;
        }

        // 单帧 WebP 等：动画解码失败时回退到静态图片
        if (!_images.ContainsKey(key))
        {
            _images[key] = TryLoadBitmap(path);
        }

        return null;
    }

    private static Bitmap? TryLoadBitmap(string path)
    {
        try
        {
            return new Bitmap(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 释放已加载的图片并清空缓存，但保留对象本身以便继续使用。
    /// </summary>
    public void Reset()
    {
        foreach (var bitmap in _images.Values)
        {
            bitmap?.Dispose();
        }

        _images.Clear();
        _paths.Clear();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Reset();
    }
}
