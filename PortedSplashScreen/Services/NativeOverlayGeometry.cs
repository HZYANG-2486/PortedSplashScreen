namespace PortedSplashScreen.Services;

/// <summary>
/// 原生视频子窗口的纯几何计算，便于单元测试。
/// </summary>
public static class NativeOverlayGeometry
{
    /// <summary>
    /// 原生子窗口在父窗口客户区内的物理像素矩形。
    /// </summary>
    public readonly record struct OverlayRect(int X, int Y, int Width, int Height);

    /// <summary>
    /// 把 Avalonia 的 DIP 坐标换算成父窗口客户区内的物理像素矩形。
    /// </summary>
    public static OverlayRect ComputeChildRect(double x, double y, double width, double height,
        double renderScaling)
    {
        var scaling = double.IsFinite(renderScaling) && renderScaling > 0 ? renderScaling : 1;
        return new OverlayRect(
            (int)Math.Round(x * scaling),
            (int)Math.Round(y * scaling),
            Math.Max(1, (int)Math.Round(width * scaling)),
            Math.Max(1, (int)Math.Round(height * scaling)));
    }

    /// <summary>
    /// 圆角半径同样按缩放换算成物理像素，非法值按 0 处理。
    /// </summary>
    public static int ComputeCornerRadius(double cornerRadiusDip, double renderScaling)
    {
        var scaling = double.IsFinite(renderScaling) && renderScaling > 0 ? renderScaling : 1;
        var radius = double.IsFinite(cornerRadiusDip) && cornerRadiusDip > 0 ? cornerRadiusDip : 0;
        return (int)Math.Round(radius * scaling);
    }
}
