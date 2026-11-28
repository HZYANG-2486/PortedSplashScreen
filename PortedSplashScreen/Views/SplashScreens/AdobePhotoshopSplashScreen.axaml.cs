using System;
using System.Windows;
using Avalonia;
using Avalonia.Media.Imaging;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Abstractions.Views;
using PortedSplashScreen.Services;
using ReactiveUI;

namespace PortedSplashScreen.Views.SplashScreens;

/// <summary>
/// AdobePhotoshopSplashScreen.xaml 的交互逻辑
/// </summary>
public partial class AdobePhotoshopSplashScreen : SplashWindowBase
{
    private IDisposable? _splashStatusObserver;
    private AnimatedImagePlayer? _imagePlayer;
    private VideoSplashPlayer? _videoPlayer;
    private NativeVideoOverlay? _nativeOverlay;
    private string? _pendingNativeVideoPath;
    private string? _pendingNativeAnimatedPath;
    private double _imageCornerRadius;
    private bool _opened;
    private bool _assetsReleased;
    public ISplashService SplashService { get; }

    public AdobePhotoshopSplashScreen(ISplashService splashService, Plugin plugin)
    {
        SplashService = splashService;
        InitializeComponent();
        var cornerRadius = plugin.ResolveCornerRadius();
        SplashRootBorder.CornerRadius = new CornerRadius(cornerRadius);
        SplashCornerClip.Attach(SplashRootBorder, cornerRadius);
        // 图片区比外框略小，保持默认 20 → 16 的视觉比例
        var imageRadius = Math.Max(0, cornerRadius - 4);
        _imageCornerRadius = imageRadius;
        SplashImageBorder.CornerRadius = new CornerRadius(imageRadius);
        SplashCornerClip.Attach(SplashImageBorder, imageRadius);
        Opened += (_, _) => OnOpened();
        Closed += (_, _) => ReleaseSplashAssets();
        _ = LoadSplashImageAsync(plugin);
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
    /// 让视频/GIF 直接回退到内嵌播放器，避免预览里只有静态首帧或空白。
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

    private async Task LoadSplashImageAsync(Plugin plugin)
    {
        // 文件夹图片优先于单张自定义背景
        if (plugin.ResolveFolderSplashImage() is { } folderImage && TryApplySplashImage(folderImage))
        {
            return;
        }

        if (plugin.IsCustomPhotoshopImageAvailable)
        {
            var customPath = await RemoteImageProvider.ResolveAsync(
                plugin.Settings.CustomPhotoshopSplashImagePath);
            if (customPath != null && TryApplySplashImage(customPath))
            {
                return;
            }
        }

        var asset = SplashAssetProvider.PhotoshopAsset;
        var path = SplashAssetProvider.GetCachedPath(asset) ??
                   await SplashAssetProvider.EnsureAsync(asset, plugin.Settings.AllowRemoteAssetDownload);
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
            // 动图同样可以交给原生窗口播放，避免启动阶段 UI 线程繁忙导致动画停住
            if (!_opened && UseNativePlayback)
            {
                _pendingNativeAnimatedPath = path;
                return true;
            }

            return StartAnimated(path);
        }

        var player = AnimatedImagePlayer.TryCreate(SplashImageControl, path,
            Plugin.Instance?.Settings.UseRenderThreadPlayback == true);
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
    /// 播放 GIF / 动态 WebP：优先尝试原生窗口，失败时回退到 Avalonia 内嵌播放。
    /// </summary>
    private bool StartAnimated(string path)
    {
        if (UseNativePlayback)
        {
            _nativeOverlay = NativeVideoOverlayHost.TryCreateAnimated(this, SplashImageControl,
                path, _imageCornerRadius);
            if (_nativeOverlay != null)
            {
                return true;
            }
        }

        var player = AnimatedImagePlayer.TryCreate(SplashImageControl, path,
            Plugin.Instance?.Settings.UseRenderThreadPlayback == true);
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

    private bool UseNativePlayback =>
        OperatingSystem.IsWindows() && Plugin.Instance?.Settings.UseNativeWindowPlayback == true;

    /// <summary>
    /// 播放视频：优先尝试原生子窗口（不依赖 UI 线程），失败时回退到 Avalonia 内嵌播放。
    /// </summary>
    private bool StartVideo(string path)
    {
        var settings = Plugin.Instance?.Settings;
        var ffmpeg = FfmpegProvider.Resolve(settings?.FfmpegPath);
        if (ffmpeg == null)
        {
            return false;
        }

        if (UseNativePlayback)
        {
            _nativeOverlay = NativeVideoOverlayHost.TryCreate(this, SplashImageControl, path, ffmpeg,
                _imageCornerRadius);
            if (_nativeOverlay != null)
            {
                return true;
            }
        }

        // Photoshop 的右侧插图区约为 480×560
        _videoPlayer = VideoSplashPlayer.TryCreate(SplashImageControl, path, ffmpeg, 480, 560,
            settings?.UseRenderThreadPlayback == true);
        return _videoPlayer != null;
    }

    public override async Task StartSplash()
    {
        _splashStatusObserver ??= SplashService.ObservableForProperty(x => x.SplashStatus)
            .Subscribe(_ => TryRunJobs());
        await base.StartSplash();
        SplashTiming.MarkStarted();
    }

    public override async Task EndSplash()
    {
        _splashStatusObserver?.Dispose();
        _splashStatusObserver = null;
        await SplashTiming.WaitForFixedDurationAsync();
        await base.EndSplash();
    }
}
