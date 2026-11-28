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
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        try
        {
            string? path;
            if (RemoteImageProvider.IsRemote(key))
            {
                path = await RemoteImageProvider.ResolveAsync(key, cancellationToken);
            }
            else
            {
                path = Path.IsPathRooted(key)
                    ? key
                    : Path.Combine(CustomSplashStyleStore.GetDirectory(), key);
                if (!File.Exists(path))
                {
                    path = null;
                }
            }

            return path == null ? null : new Bitmap(path);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
