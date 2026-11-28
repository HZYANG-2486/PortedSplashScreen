using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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
    private readonly Dictionary<string, Bitmap?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherTimer? _timer;
    private string? _lastStatus;
    private int _lastPercent = -1;

    public CustomStyleSplashScreen(ISplashService splashService)
    {
        SplashService = splashService;
        _style = CustomSplashStyleStore.Load(Plugin.Instance?.Settings.CustomStyleFileName)
                 ?? CustomSplashStyleStore.CreateSample();

        InitializeComponent();

        Width = Math.Clamp(_style.Width, 200, 1920);
        Height = Math.Clamp(_style.Height, 80, 1080);
        RootHost.Width = _style.Width;
        RootHost.Height = _style.Height;

        Render();
    }

    public override async Task StartSplash()
    {
        await base.StartSplash();
        SplashTiming.MarkStarted();

        await PreloadImagesAsync();
        Render();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _timer.Tick += (_, _) => RefreshProgress();
        _timer.Start();
    }

    /// <summary>下载/读取样式中引用的图片，网络图片会缓存到插件目录。</summary>
    private async Task PreloadImagesAsync()
    {
        foreach (var key in CollectImageKeys(_style).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (_imageCache.ContainsKey(key))
            {
                continue;
            }

            _imageCache[key] = await StyleImageLoader.LoadAsync(key);
        }
    }

    private static IEnumerable<string> CollectImageKeys(CustomSplashStyle style)
    {
        if (!string.IsNullOrWhiteSpace(style.BackgroundImage))
        {
            yield return style.BackgroundImage;
        }

        foreach (var element in style.Elements)
        {
            if (element.Kind == CustomSplashElement.KindImage &&
                !string.IsNullOrWhiteSpace(element.ImageKey))
            {
                yield return element.ImageKey;
            }
        }
    }

    public override async Task EndSplash()
    {
        StopTimer();
        await SplashTiming.WaitForFixedDurationAsync();
        await base.EndSplash();
    }

    /// <summary>预览关闭时释放图片缓存。</summary>
    public void ReleaseSplashAssets()
    {
        StopTimer();
        foreach (var image in _imageCache.Values)
        {
            image?.Dispose();
        }

        _imageCache.Clear();
        RootHost.Child = null;
    }

    private void RefreshProgress()
    {
        var status = SplashService.SplashStatus;
        var percent = (int)Math.Round(SplashService.CurrentProgress);
        if (status == _lastStatus && percent == _lastPercent)
        {
            return;
        }

        Render();
    }

    private void Render()
    {
        var status = SplashService.SplashStatus;
        var percent = Math.Clamp((int)Math.Round(SplashService.CurrentProgress), 0, 100);
        _lastStatus = status;
        _lastPercent = percent;

        RootHost.Child = CustomSplashStyleRenderer.Render(_style, new CustomSplashRenderContext
        {
            Progress = percent / 100.0,
            ImageResolver = ResolveImage,
            ShowImagePlaceholders = true,
            Placeholders = new Dictionary<string, string?>
            {
                ["SplashStatus"] = status,
                ["Progress"] = percent.ToString(),
                ["Version"] = AppBase.AppVersion?.ToString() ?? "",
                ["CodeName"] = AppBase.AppCodeName
            }
        });
    }

    private IImage? ResolveImage(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return _imageCache.TryGetValue(key, out var cached) ? cached : null;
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
