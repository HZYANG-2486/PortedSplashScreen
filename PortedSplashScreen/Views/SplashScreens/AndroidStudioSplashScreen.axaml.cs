using Avalonia.Animation.Easings;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Abstractions.Views;
using PortedSplashScreen.Services;
using ReactiveUI;

namespace PortedSplashScreen.Views.SplashScreens;

/// <summary>
/// AndroidStudioSplashScreen.xaml 的交互逻辑
/// </summary>
public partial class AndroidStudioSplashScreen : SplashWindowBase
{
    public ISplashService SplashService { get; }
    public Plugin Plugin { get; }
    
    private double _lastProgress = 0.0;
    private IDisposable? _splashStatusObserver;
    private AnimatedImagePlayer? _imagePlayer;
    private VideoSplashPlayer? _videoPlayer;
    private NativeVideoOverlay? _nativeOverlay;
    private string? _pendingNativeVideoPath;
    private string? _pendingNativeAnimatedPath;
    private bool _opened;

    private bool _canClose = false;
    private bool _assetsReleased;

    public AndroidStudioSplashScreen(ISplashService splashService, Plugin plugin)
    {
        SplashService = splashService;
        Plugin = plugin;
        InitializeComponent();
        SplashBackgroundBorder.Background = new SolidColorBrush(Plugin.Settings.AndroidStudioBackgroundColor);
        var cornerRadius = Plugin.ResolveCornerRadius();
        SplashBackgroundBorder.CornerRadius = new CornerRadius(cornerRadius);
        SplashCornerClip.Attach(SplashBackgroundBorder, cornerRadius);
        Loaded += OnLoaded;
        Opened += (_, _) => OnOpened();
        Closed += (_, _) => ReleaseSplashAssets();
        _ = LoadSplashImageAsync();
    }

    /// <summary>
    /// 原生播放窗口需要等启动画面定位完成后再创建，否则子窗口会落在错误的位置。
    /// </summary>
    private void OnOpened()
    {
        _opened = true;
        if (_pendingNativeAnimatedPath is { } animatedPath)
        {
            _pendingNativeAnimatedPath = null;
            StartAnimated(animatedPath);
            return;
        }

        if (_pendingNativeVideoPath is not { } path)
        {
            return;
        }

        _pendingNativeVideoPath = null;
        StartVideo(path);
    }

    /// <summary>
    /// 设置页预览时启动画面本身不会显示，需要手动跳过“等待窗口打开”的阶段，
    /// 让媒体直接回退到内嵌播放，避免预览里只有静态首帧或空白。
    /// </summary>
    internal void PreparePreview()
    {
        if (_opened)
        {
            return;
        }

        _opened = true;
        if (_pendingNativeAnimatedPath is { } animatedPath)
        {
            _pendingNativeAnimatedPath = null;
            StartAnimated(animatedPath);
        }

        if (_pendingNativeVideoPath is { } path)
        {
            _pendingNativeVideoPath = null;
            StartVideo(path);
        }
    }

    /// <summary>
    /// 释放动图/视频播放器。真实启动画面关闭时和设置页预览关闭时都会调用。
    /// </summary>
    internal void ReleaseSplashAssets()
    {
        _assetsReleased = true;
        _pendingNativeVideoPath = null;
        _pendingNativeAnimatedPath = null;
        _nativeOverlay?.Dispose();
        _nativeOverlay = null;
        _imagePlayer?.Dispose();
        _imagePlayer = null;
        _videoPlayer?.Dispose();
        _videoPlayer = null;
    }

    /// <summary>
    /// 预览文件夹轮播时切换到指定背景。
    /// </summary>
    internal bool ApplyPreviewImage(string path) => TryApplySplashImage(path);

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        var visualProgressBarFill = ElementComposition.GetElementVisual(ProgressBarFill);
        if (visualProgressBarFill != null)
        {
            visualProgressBarFill.Offset = visualProgressBarFill.Offset with { X = -640 };
            visualProgressBarFill.Opacity = 1.0f;
        }
    }

    private Bitmap GetBitmapFromUri(Uri uri)
    {
        using var stream = AssetLoader.Open(uri);
        var bitmap = new Bitmap(stream);
        return bitmap;
    }

    private async Task LoadSplashImageAsync()
    {
        // 文件夹图片优先于单张自定义背景
        if (Plugin.ResolveFolderSplashImage() is { } folderImage && TryApplySplashImage(folderImage))
        {
            return;
        }

        if (Plugin.Settings.AndroidStudioBackgroundSource == 1)
        {
            var customPath = Plugin.Settings.CustomAndroidStudioSplashImagePath;
            var resolvedPath = await RemoteImageProvider.ResolveAsync(customPath);
            try
            {
                if (resolvedPath != null)
                {
                    if (TryApplySplashImage(resolvedPath))
                    {
                        return;
                    }
                }
                else
                {
                    SplashImageControl.Source = GetBitmapFromUri(new Uri(customPath, UriKind.RelativeOrAbsolute));
                    return;
                }
            }
            catch (Exception)
            {
                // 自定义图片不可用时继续尝试内置素材
            }
        }

        var asset = Plugin.ResolveAndroidStudioAsset();
        if (asset == null)
        {
            return;
        }

        var path = SplashAssetProvider.GetCachedPath(asset) ??
                   await SplashAssetProvider.EnsureAsync(asset, Plugin.Settings.AllowRemoteAssetDownload);
        if (path != null)
        {
            TryApplySplashImage(path);
        }
    }

    /// <summary>
    /// 加载静态图片；GIF/动态 WebP 播放动画；视频文件通过 FFmpeg 解码播放。
    /// </summary>
    private bool TryApplySplashImage(string path)
    {
        if (_assetsReleased)
        {
            return false;
        }

        _imagePlayer?.Dispose();
        _imagePlayer = null;
        _videoPlayer?.Dispose();
        _videoPlayer = null;
        _nativeOverlay?.Dispose();
        _nativeOverlay = null;
        _pendingNativeVideoPath = null;
        _pendingNativeAnimatedPath = null;

        if (!File.Exists(path))
        {
            return false;
        }

        if (FfmpegProvider.IsVideoFile(path))
        {
            // 原生窗口要等启动画面打开、完成定位后才能创建
            if (!_opened && UseNativePlayback)
            {
                _pendingNativeVideoPath = path;
                return true;
            }

            return StartVideo(path);
        }

        if (StyleMedia.IsAnimatedImageCandidate(path))
        {
            if (!_opened && UseNativePlayback)
            {
                _pendingNativeAnimatedPath = path;
                return true;
            }

            return StartAnimated(path);
        }

        var player = AnimatedImagePlayer.TryCreate(SplashImageControl, path);
        if (player != null)
        {
            _imagePlayer = player;
            return true;
        }

        try
        {
            using var stream = File.OpenRead(path);
            SplashImageControl.Source = new Bitmap(stream);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 当前设置是否使用原生窗口播放媒体（仅 Windows 有效）。
    /// </summary>
    private bool UseNativePlayback => Plugin.Settings.UseNativeWindowPlayback;

    /// <summary>
    /// 播放 GIF / 动态 WebP：原生窗口优先，失败时回退到 Avalonia 内嵌播放。
    /// </summary>
    private bool StartAnimated(string path)
    {
        if (UseNativePlayback)
        {
            _nativeOverlay = NativeVideoOverlayHost.TryCreateAnimated(this, SplashImageControl,
                path, SplashBackgroundBorder.CornerRadius.TopLeft);
            if (_nativeOverlay != null)
            {
                return true;
            }
        }

        var player = AnimatedImagePlayer.TryCreate(SplashImageControl, path);
        if (player != null)
        {
            _imagePlayer = player;
            return true;
        }

        try
        {
            using var stream = File.OpenRead(path);
            SplashImageControl.Source = new Bitmap(stream);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 播放视频：原生窗口优先，失败时回退到 Avalonia 内嵌播放。
    /// </summary>
    private bool StartVideo(string path)
    {
        var ffmpeg = FfmpegProvider.Resolve(Plugin.Settings.FfmpegPath);
        if (ffmpeg == null)
        {
            return false;
        }

        if (UseNativePlayback)
        {
            _nativeOverlay = NativeVideoOverlayHost.TryCreate(this, SplashImageControl, path, ffmpeg,
                SplashBackgroundBorder.CornerRadius.TopLeft);
            if (_nativeOverlay != null)
            {
                return true;
            }
        }

        // 窗口为 640×400，解码尺寸与显示区域一致
        _videoPlayer = VideoSplashPlayer.TryCreate(SplashImageControl, path, ffmpeg, 640, 400);
        return _videoPlayer != null;
    }


    private void SplashServiceOnProgressChanged(object? sender, double e)
    {
        _ = UpdateAnimationAsync(e);

    }

    private async Task UpdateAnimationAsync(double value, bool isFinal = false)
    {
        var visualProgressBarFill = ElementComposition.GetElementVisual(ProgressBarFill);
        if (visualProgressBarFill == null)
        {
            return;
        }
        
        var currentOffset = visualProgressBarFill.Offset;
        var compositor = visualProgressBarFill.Compositor;
        var progressAnimation = compositor.CreateVector3DKeyFrameAnimation();
        progressAnimation.InsertKeyFrame(1.0f, currentOffset with { X = -640 * (1 - value / 100) }, new CubicEaseOut());
        var duration = isFinal ? TimeSpan.FromSeconds(0.15) : TimeSpan.FromSeconds(Math.Max((value - _lastProgress ) / 8, 0.5));
        progressAnimation.Duration = duration;
        visualProgressBarFill.StartAnimation(nameof(visualProgressBarFill.Offset), progressAnimation);
        _lastProgress = value;

        await Task.Delay(duration);
    }
    

    private void AndroidStudioSplashScreen_OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_canClose)
        {
            e.Cancel = true;
        }
    }
    
    public override async Task StartSplash()
    {
        SplashService.ProgressChanged += SplashServiceOnProgressChanged;
        _splashStatusObserver ??= SplashService.ObservableForProperty(x => x.SplashStatus)
            .Subscribe(_ => TryRunJobs());
        await base.StartSplash();
        SplashTiming.MarkStarted();
    }

    public override async Task EndSplash()
    {
        SplashService.ProgressChanged -= SplashServiceOnProgressChanged;
        _splashStatusObserver?.Dispose();
        _splashStatusObserver = null;
        await UpdateAnimationAsync(100, true);
        await SplashTiming.WaitForFixedDurationAsync();
        _canClose = true;
        await base.EndSplash();
    }
}