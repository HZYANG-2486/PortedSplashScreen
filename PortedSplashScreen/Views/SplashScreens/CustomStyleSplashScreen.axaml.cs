using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Abstractions.Views;
using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Views.SplashScreens;

/// <summary>
/// 由样式文件（JSON）驱动的启动画面，使用 <see cref="CustomSplashStyleRenderer"/> 渲染，
/// 与设置页预览共用同一实现。
/// </summary>
public partial class CustomStyleSplashScreen : SplashWindowBase
{
    public ISplashService SplashService { get; }

    private readonly CustomSplashStyle _style;
    private readonly CustomSplashMediaSource _media;
    private readonly CustomSplashRemotePlaceholderResolver _remotePlaceholders = new();
    private CustomSplashScene? _scene;
    private DispatcherTimer? _timer;
    private string? _lastStatus;
    private int _lastPercent = -1;
    private DateTime _lastPlaceholderTick = DateTime.MinValue;

    public CustomStyleSplashScreen(ISplashService splashService)
    {
        SplashService = splashService;
        _style = CustomSplashStyleStore.Load(Plugin.Instance?.Settings.CustomStyleFileName)
                 ?? CustomSplashStyleStore.CreateSample();
        _media = new CustomSplashMediaSource(
            () => Plugin.Instance?.Settings.FfmpegPath,
            () => Plugin.Instance?.Settings.UseRenderThreadPlayback == true);

        InitializeComponent();

        Width = Math.Clamp(_style.Width, 200, 1920);
        Height = Math.Clamp(_style.Height, 80, 1080);
        RootHost.Width = _style.Width;
        RootHost.Height = _style.Height;
        RootHost.CornerRadius = new CornerRadius(Math.Max(0, _style.CornerRadius));

        // 先同步加载本地静态图片，避免启动窗口第一帧只有占位块
        _media.PreloadLocal(_style);
        RenderScene(attachMedia: false);
    }

    public override async Task StartSplash()
    {
        await base.StartSplash();
        SplashTiming.MarkStarted();

        await _media.PreloadAsync(_style);
        RenderScene(attachMedia: true);
        // 网络占位符不阻塞启动，获取完成后刷新一次文本
        _ = RefreshRemotePlaceholdersAsync();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _timer.Tick += (_, _) => RefreshProgress();
        _timer.Start();
    }

    public override async Task EndSplash()
    {
        StopTimer();
        await SplashTiming.WaitForFixedDurationAsync();
        await base.EndSplash();
    }

    /// <summary>预览关闭时释放图片缓存与媒体播放器。</summary>
    public void ReleaseSplashAssets()
    {
        StopTimer();
        _scene?.Dispose();
        _scene = null;
        _media.Dispose();
        RootHost.Child = null;
    }

    private void RefreshProgress()
    {
        var status = SplashService.SplashStatus;
        var percent = Math.Clamp((int)Math.Round(SplashService.CurrentProgress), 0, 100);
        var now = DateTime.Now;
        var timeChanged = (now - _lastPlaceholderTick).TotalSeconds >= 1;
        if (timeChanged)
        {
            _lastPlaceholderTick = now;
        }

        if (status == _lastStatus && percent == _lastPercent && !timeChanged)
        {
            return;
        }

        _lastStatus = status;
        _lastPercent = percent;
        _scene?.Update(percent / 100.0, BuildPlaceholders(status, percent));
    }

    private void RenderScene(bool attachMedia)
    {
        var status = SplashService.SplashStatus;
        var percent = Math.Clamp((int)Math.Round(SplashService.CurrentProgress), 0, 100);
        _lastStatus = status;
        _lastPercent = percent;

        var previous = _scene;
        _scene = CustomSplashScene.Create(_style, percent / 100.0,
            BuildPlaceholders(status, percent),
            _media.ResolveImage,
            attachMedia
                ? (image, element, key) => _media.BindMedia(image,
                    element?.Width ?? _style.Width, element?.Height ?? _style.Height, key)
                : null);

        RootHost.Child = _scene.Root;
        previous?.Dispose();
    }

    private async Task RefreshRemotePlaceholdersAsync()
    {
        await _remotePlaceholders.RefreshAsync(_style);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_scene == null)
            {
                return;
            }

            var status = SplashService.SplashStatus;
            var percent = Math.Clamp((int)Math.Round(SplashService.CurrentProgress), 0, 100);
            _scene.Update(percent / 100.0, BuildPlaceholders(status, percent));
        });
    }

    private IReadOnlyDictionary<string, string?> BuildPlaceholders(string? status, int percent)
    {
        var values = new Dictionary<string, string?>
        {
            ["SplashStatus"] = status,
            ["Progress"] = percent.ToString(),
            ["Version"] = AppBase.AppVersion?.ToString() ?? "",
            ["CodeName"] = AppBase.AppCodeName
        };
        CustomSplashTextFormatter.AddRuntimePlaceholders(values, DateTime.Now);
        foreach (var pair in _remotePlaceholders.Values)
        {
            values[pair.Key] = pair.Value;
        }

        return values;
    }

    private void StopTimer()
    {
        _timer?.Stop();
        _timer = null;
    }

    protected override void OnClosed(EventArgs e)
    {
        ReleaseSplashAssets();
        base.OnClosed(e);
    }
}
