using Avalonia;
using Avalonia.Controls;

namespace PortedSplashScreen.Services;

/// <summary>
/// 把 <see cref="NativeVideoOverlay"/> 绑定到 Avalonia 控件的位置与 DPI 缩放。
/// 与核心实现分离，便于在 Windows 上用不依赖 Avalonia 的测试程序验证原生窗口行为。
/// </summary>
public static class NativeVideoOverlayHost
{
    /// <summary>
    /// 在 <paramref name="target"/> 所在位置创建原生播放窗口。
    /// 非 Windows、窗口句柄不可用或创建失败时返回 <see langword="null"/>。
    /// </summary>
    public static NativeVideoOverlay? TryCreate(Window owner, Control target, string path,
        string ffmpegPath, double cornerRadius)
    {
        if (target.Bounds.Width < 1 || target.Bounds.Height < 1)
        {
            return null;
        }

        var handle = owner.TryGetPlatformHandle();
        if (handle == null || handle.Handle == IntPtr.Zero)
        {
            return null;
        }

        var position = target.TranslatePoint(new Point(0, 0), owner);
        if (position == null)
        {
            return null;
        }

        // 弹出窗口使用屏幕坐标，需要把控件位置从窗口客户区换算到屏幕
        var screen = owner.PointToScreen(position.Value);
        var rect = NativeOverlayGeometry.ComputeChildRect(screen.X, screen.Y,
            target.Bounds.Width, target.Bounds.Height, owner.RenderScaling);
        var radius = NativeOverlayGeometry.ComputeCornerRadius(cornerRadius, owner.RenderScaling);

        return NativeVideoOverlay.TryCreate(handle.Handle, rect.X, rect.Y, rect.Width, rect.Height,
            radius, path, ffmpegPath);
    }

    /// <summary>
    /// 在 <paramref name="target"/> 所在位置创建播放 GIF / 动态 WebP 的原生窗口。
    /// 非 Windows、窗口句柄不可用或创建失败时返回 <see langword="null"/>。
    /// </summary>
    public static NativeVideoOverlay? TryCreateAnimated(Window owner, Control target, string path,
        double cornerRadius)
    {
        if (target.Bounds.Width < 1 || target.Bounds.Height < 1)
        {
            return null;
        }

        var handle = owner.TryGetPlatformHandle();
        if (handle == null || handle.Handle == IntPtr.Zero)
        {
            return null;
        }

        var position = target.TranslatePoint(new Point(0, 0), owner);
        if (position == null)
        {
            return null;
        }

        var screen = owner.PointToScreen(position.Value);
        var rect = NativeOverlayGeometry.ComputeChildRect(screen.X, screen.Y,
            target.Bounds.Width, target.Bounds.Height, owner.RenderScaling);
        var radius = NativeOverlayGeometry.ComputeCornerRadius(cornerRadius, owner.RenderScaling);

        return NativeVideoOverlay.TryCreateAnimated(handle.Handle, rect.X, rect.Y, rect.Width,
            rect.Height, radius, path);
    }
}
