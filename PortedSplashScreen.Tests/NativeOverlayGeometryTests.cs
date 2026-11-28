using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public class NativeOverlayGeometryTests
{
    [Fact]
    public void ComputeChildRect_按缩放换算为物理像素()
    {
        var rect = NativeOverlayGeometry.ComputeChildRect(24, 32, 480, 560, 1.5);

        Assert.Equal(36, rect.X);
        Assert.Equal(48, rect.Y);
        Assert.Equal(720, rect.Width);
        Assert.Equal(840, rect.Height);
    }

    [Fact]
    public void ComputeChildRect_缩放为1时保持原值并四舍五入()
    {
        var rect = NativeOverlayGeometry.ComputeChildRect(24.4, 31.6, 480.2, 559.7, 1);

        Assert.Equal(24, rect.X);
        Assert.Equal(32, rect.Y);
        Assert.Equal(480, rect.Width);
        Assert.Equal(560, rect.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void ComputeChildRect_非法缩放按1处理(double scaling)
    {
        var rect = NativeOverlayGeometry.ComputeChildRect(10, 20, 100, 200, scaling);

        Assert.Equal(10, rect.X);
        Assert.Equal(20, rect.Y);
        Assert.Equal(100, rect.Width);
        Assert.Equal(200, rect.Height);
    }

    [Fact]
    public void ComputeChildRect_尺寸至少为1像素()
    {
        var rect = NativeOverlayGeometry.ComputeChildRect(0, 0, 0, -5, 1);

        Assert.Equal(1, rect.Width);
        Assert.Equal(1, rect.Height);
    }

    [Theory]
    [InlineData(16, 1, 16)]
    [InlineData(16, 1.25, 20)]
    [InlineData(-4, 1, 0)]
    [InlineData(double.NaN, 1, 0)]
    public void ComputeCornerRadius_按缩放换算并忽略非法值(double radiusDip, double scaling, int expected)
    {
        Assert.Equal(expected, NativeOverlayGeometry.ComputeCornerRadius(radiusDip, scaling));
    }
}
