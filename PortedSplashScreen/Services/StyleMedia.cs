namespace PortedSplashScreen.Services;

/// <summary>
/// 启动画面媒体文件的类型判断。
/// </summary>
public static class StyleMedia
{
    /// <summary>可能包含动画的图片扩展名。静态 WebP 会在解码时被判为单帧并回退为静态图片。</summary>
    public static readonly string[] AnimatedImageExtensions = [".gif", ".webp"];

    /// <summary>该文件是否可能是 GIF / 动态 WebP 等动画图片。</summary>
    public static bool IsAnimatedImageCandidate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return AnimatedImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }
}
