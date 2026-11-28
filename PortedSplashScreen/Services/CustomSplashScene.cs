using Avalonia.Controls;
using Avalonia.Media;
using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>
/// 一次渲染完成的样式场景。除了根控件，还保留了进度条与文本控件以及媒体播放器，
/// 因此启动过程中只需要原地更新进度和状态文字，不必重复重建控件树。
/// 这对 GIF / 动态 WebP / 视频尤其重要：重建会让动画从头开始甚至停止。
/// </summary>
public sealed class CustomSplashScene : IDisposable
{
    private readonly List<IDisposable> _players;
    private readonly List<ProgressBinding> _progress;
    private readonly List<TextBinding> _texts;
    private bool _disposed;

    private CustomSplashScene(Control root, List<IDisposable> players,
        List<ProgressBinding> progress, List<TextBinding> texts)
    {
        Root = root;
        _players = players;
        _progress = progress;
        _texts = texts;
    }

    /// <summary>场景根控件，可直接放进预览或启动画面容器。</summary>
    public Control Root { get; }

    /// <summary>
    /// 渲染一个场景。
    /// </summary>
    /// <param name="style">要渲染的样式。</param>
    /// <param name="progress">初始进度，0~1。</param>
    /// <param name="placeholders">占位符取值。</param>
    /// <param name="imageResolver">静态图片解析器。</param>
    /// <param name="mediaBinder">动态媒体绑定器，返回的播放器会在场景释放时一并释放。</param>
    public static CustomSplashScene Create(CustomSplashStyle style, double progress,
        IReadOnlyDictionary<string, string?> placeholders,
        Func<string?, IImage?>? imageResolver = null,
        Func<Image, CustomSplashElement?, string?, IDisposable?>? mediaBinder = null)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(placeholders);

        var players = new List<IDisposable>();
        var progressBindings = new List<ProgressBinding>();
        var textBindings = new List<TextBinding>();

        var root = CustomSplashStyleRenderer.Render(style, new CustomSplashRenderContext
        {
            Progress = progress,
            Placeholders = placeholders,
            ImageResolver = imageResolver,
            ShowImagePlaceholders = true,
            MediaBinder = mediaBinder,
            MediaPlayers = players,
            ProgressBindings = progressBindings,
            TextBindings = textBindings
        });

        return new CustomSplashScene(root, players, progressBindings, textBindings);
    }

    /// <summary>原地更新进度与占位符文本，不重建控件树。</summary>
    public void Update(double progress, IReadOnlyDictionary<string, string?> placeholders)
    {
        if (_disposed)
        {
            return;
        }

        var normalized = CustomSplashStyleValues.NormalizeProgress(progress);
        foreach (var binding in _progress)
        {
            binding.Fill.Width = CustomSplashStyleValues.ProgressFillWidth(
                Math.Max(0, binding.Element.Width), normalized);
        }

        foreach (var binding in _texts)
        {
            binding.Text.Text =
                CustomSplashTextFormatter.ReplacePlaceholders(binding.Element.Text, placeholders);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var player in _players)
        {
            try
            {
                player.Dispose();
            }
            catch (Exception)
            {
                // 单个播放器释放失败不影响其余资源
            }
        }

        _players.Clear();
    }
}
