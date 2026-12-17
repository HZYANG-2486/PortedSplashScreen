using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public class QuietRestartPolicyTests
{
    private static string[] Args(params string[] extra) => ["/opt/ClassIsland/ClassIsland.Desktop", .. extra];

    [Theory]
    [InlineData("-q")]
    [InlineData("--quiet")]
    [InlineData("-Q")]
    [InlineData("--QUIET")]
    public void 启用时_静默参数应跳过启动画面(string argument) =>
        Assert.True(QuietRestartPolicy.ShouldSkipSplash(true, Args(argument)));

    [Fact]
    public void 启用时_普通启动参数不应跳过() =>
        Assert.False(QuietRestartPolicy.ShouldSkipSplash(true, Args("-m", "profile")));

    [Fact]
    public void 未启用设置时_静默参数也不跳过() =>
        Assert.False(QuietRestartPolicy.ShouldSkipSplash(false, Args("-q")));

    [Fact]
    public void 只有可执行文件路径时不应跳过() =>
        Assert.False(QuietRestartPolicy.ShouldSkipSplash(true, Args()));

    [Fact]
    public void 参数仅包含静默前缀但不完全匹配时不应跳过() =>
        Assert.False(QuietRestartPolicy.ShouldSkipSplash(true, Args("--quiet-mode")));

    [Theory]
    [InlineData("-q", true)]
    [InlineData("--quiet", true)]
    [InlineData("-quiet", false)]
    [InlineData("q", false)]
    [InlineData("", false)]
    [InlineData("/q", false)]
    public void IsQuietArgument_仅识别完整的静默参数(string argument, bool expected) =>
        Assert.Equal(expected, QuietRestartPolicy.IsQuietArgument(argument));

    [Fact]
    public void 启用时_异常启动且无静默参数也应跳过() =>
        Assert.True(QuietRestartPolicy.ShouldSkipSplash(true, Args(), isAbnormalStartup: true));

    [Fact]
    public void 未启用时_异常启动也不跳过() =>
        Assert.False(QuietRestartPolicy.ShouldSkipSplash(false, Args(), isAbnormalStartup: true));

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("1", false)]
    [InlineData("2", true)]
    [InlineData("5", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("abc", false)]
    [InlineData(" 3 ", true)]
    public void IsAbnormalStartup_按启动计数判断(string? content, bool expected)
    {
        var directory = Path.Combine(
            Path.GetTempPath(), "ported-splash-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            if (content != null)
            {
                File.WriteAllText(Path.Combine(directory, ".startup-count"), content);
            }

            Assert.Equal(expected, QuietRestartPolicy.IsAbnormalStartup(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void IsAbnormalStartup_目录不存在时返回false()
    {
        var directory = Path.Combine(
            Path.GetTempPath(), "ported-splash-tests", Guid.NewGuid().ToString("N"));
        Assert.False(QuietRestartPolicy.IsAbnormalStartup(directory));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void IsAbnormalStartup_路径为空时返回false(string? path) =>
        Assert.False(QuietRestartPolicy.IsAbnormalStartup(path));
}
