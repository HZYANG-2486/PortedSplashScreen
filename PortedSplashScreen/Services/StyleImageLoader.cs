using Avalonia.Media.Imaging;

namespace PortedSplashScreen.Services;

/// <summary>
/// 加载自定义样式中的图片：本地文件直接读取，http/https 交给
/// <see cref="RemoteImageProvider"/> 下载并缓存。
/// </summary>
public static class StyleImageLoader
{
    /// <summary>
    /// 解析图片引用为位图。失败或不可用时返回 <see langword="null"/>，由渲染器显示占位块。
    /// </summary>
    public static async Task<Bitmap?> LoadAsync(string? key,
        CancellationToken cancellationToken = default)
    {
        var path = await ResolveLocalPathAsync(key, cancellationToken);
        if (path == null)
        {
            return null;
        }

        try
        {
            return new Bitmap(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>同步解析本地资源路径；远程地址或不存在时返回 null。</summary>
    public static string? ResolveLocalPath(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || RemoteImageProvider.IsRemote(key))
        {
            return null;
        }

        try
        {
            var path = Path.IsPathRooted(key)
                ? key
                : Path.Combine(CustomSplashStyleStore.GetDirectory(), key);
            return File.Exists(path) ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 把图片引用解析为本地可读取的文件路径：本地文件直接使用，http/https 由
    /// <see cref="RemoteImageProvider"/> 下载并缓存。无法解析时返回 <see langword="null"/>。
    /// </summary>
    public static async Task<string?> ResolveLocalPathAsync(string? key,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        try
        {
            if (RemoteImageProvider.IsRemote(key))
            {
                return await RemoteImageProvider.ResolveAsync(key, cancellationToken);
            }

            var path = Path.IsPathRooted(key)
                ? key
                : Path.Combine(CustomSplashStyleStore.GetDirectory(), key);
            return File.Exists(path) ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
