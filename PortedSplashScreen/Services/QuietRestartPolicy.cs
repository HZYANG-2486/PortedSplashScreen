namespace PortedSplashScreen.Services;

/// <summary>
/// 判断本次启动是否应跳过启动画面。
/// ClassIsland 在异常崩溃恢复、内存看门狗等场景下会带 -q 静默重启；
/// 部分异常退出不会带 -q，因此再通过 ClassIsland 的 .startup-count 标记兜底。
/// </summary>
public static class QuietRestartPolicy
{
    private static readonly string[] QuietArguments = ["-q", "--quiet"];

    /// <summary>
    /// 仅在用户启用“静默重启时跳过启动画面”且命令行包含静默参数时返回 <see langword="true"/>。
    /// </summary>
    public static bool ShouldSkipSplash(bool skipEnabled, IEnumerable<string> arguments) =>
        ShouldSkipSplash(skipEnabled, arguments, isAbnormalStartup: false);

    /// <summary>
    /// 在静默参数之外，再考虑上一次会话是否未正常退出。
    /// </summary>
    public static bool ShouldSkipSplash(bool skipEnabled, IEnumerable<string> arguments,
        bool isAbnormalStartup) =>
        skipEnabled && (isAbnormalStartup || arguments.Any(IsQuietArgument));

    /// <summary>
    /// 判断单个命令行参数是否为静默启动参数（不区分大小写）。
    /// </summary>
    public static bool IsQuietArgument(string argument) =>
        QuietArguments.Any(quiet => argument.Equals(quiet, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 通过 ClassIsland 的 <c>.startup-count</c> 判断上一次会话是否未正常退出。
    /// 正常退出时 ClassIsland 会删除该文件；文件存在且计数大于 1 表示之前有异常退出。
    /// 读取失败时按正常启动处理，避免误跳过启动画面。
    /// </summary>
    public static bool IsAbnormalStartup(string? appRootFolderPath)
    {
        if (string.IsNullOrWhiteSpace(appRootFolderPath))
        {
            return false;
        }

        try
        {
            var path = Path.Combine(appRootFolderPath, ".startup-count");
            if (!File.Exists(path))
            {
                return false;
            }

            return int.TryParse(File.ReadAllText(path).Trim(), out var count) && count > 1;
        }
        catch
        {
            return false;
        }
    }
}
